using System.Buffers.Binary;
using System.Net;

using Microsoft.Extensions.Logging;

namespace NeoPrint.Kiosk.Core.Camera;

/// <summary>A piece of FFmpeg's fragmented MP4: the header (<c>ftyp</c> + <c>moov</c>) or one fragment (<c>moof</c> + <c>mdat</c>).</summary>
public sealed record Mp4Piece(bool IsHeader, byte[] Bytes);

/// <summary>One fragment of the live video, numbered within its FFmpeg run.</summary>
public sealed record CameraLiveFragment(long Sequence, byte[] Data, DateTime At);

/// <summary>What the backend says to a piece of the live video.</summary>
/// <param name="Live">Somebody still watches.</param>
/// <param name="NeedHeader">The backend has not got this stream's header (any more): it is sent again.</param>
public sealed record LiveVideoAnswer(bool Live, bool NeedHeader = false);

/// <summary>
/// Cuts FFmpeg's fragmented MP4 on standard output into its header and its
/// fragments (T-507), however the bytes arrive. Each box says its own size;
/// one that cannot be right drops what was gathered, and the next header
/// starts again.
/// </summary>
public sealed class Mp4FragmentSplitter
{
    /// <summary>A box larger than this is not one of a live picture's.</summary>
    public const int MaxBoxBytes = 8 * 1024 * 1024;

    private byte[] _buffer = new byte[256 * 1024];
    private int _length;
    private byte[]? _ftyp;
    private byte[]? _moof;

    /// <summary>The pieces these bytes finish.</summary>
    public IReadOnlyList<Mp4Piece> Push(ReadOnlySpan<byte> bytes)
    {
        if (_length + bytes.Length > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + bytes.Length));
        }

        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;

        List<Mp4Piece>? pieces = null;
        var at = 0;

        while (_length - at >= 8)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(_buffer.AsSpan(at));
            var header = 8;
            if (size == 1)
            {
                if (_length - at < 16)
                {
                    break;
                }

                size = (long)BinaryPrimitives.ReadUInt64BigEndian(_buffer.AsSpan(at + 8));
                header = 16;
            }

            if (size < header || size > MaxBoxBytes)
            {
                // Not a box: whatever was gathered is no use.
                _length = 0;
                at = 0;
                _ftyp = null;
                _moof = null;
                break;
            }

            if (_length - at < size)
            {
                break;
            }

            var type = System.Text.Encoding.ASCII.GetString(_buffer, at + 4, 4);
            var box = _buffer.AsSpan(at, (int)size).ToArray();
            at += (int)size;

            switch (type)
            {
                case "ftyp":
                    _ftyp = box;
                    _moof = null;
                    break;

                case "moov" when _ftyp is not null:
                    (pieces ??= []).Add(new Mp4Piece(true, [.. _ftyp, .. box]));
                    _ftyp = null;
                    break;

                case "moof":
                    _moof = box;
                    break;

                case "mdat" when _moof is not null:
                    (pieces ??= []).Add(new Mp4Piece(false, [.. _moof, .. box]));
                    _moof = null;
                    break;

                default:
                    // styp, sidx, free, mfra: nothing the panel needs.
                    break;
            }
        }

        if (at > 0)
        {
            Buffer.BlockCopy(_buffer, at, _buffer, 0, _length - at);
            _length -= at;
        }

        return pieces ?? (IReadOnlyList<Mp4Piece>)[];
    }
}

/// <summary>
/// The live video of one FFmpeg run (T-507): its header and its newest few
/// fragments, kept in memory whoever watches - FFmpeg's output has to be
/// read anyway - and sent only while somebody does.
/// </summary>
public sealed class CameraLiveFeed
{
    /// <summary>Fragments kept: a fragment is a second, so a few seconds.</summary>
    public const int Kept = 3;

    private readonly object _gate = new();
    private readonly Queue<CameraLiveFragment> _fragments = new();
    private byte[]? _header;
    private long _sequence;

    /// <summary>This run: a new FFmpeg is a new stream, with its own header.</summary>
    public Guid Stream { get; } = Guid.NewGuid();

    public byte[]? Header
    {
        get
        {
            lock (_gate)
            {
                return _header;
            }
        }
    }

    public CameraLiveFragment? Newest
    {
        get
        {
            lock (_gate)
            {
                return _fragments.Count == 0 ? null : _fragments.Last();
            }
        }
    }

    public void Add(Mp4Piece piece, DateTime at)
    {
        ArgumentNullException.ThrowIfNull(piece);

        lock (_gate)
        {
            if (piece.IsHeader)
            {
                _header = piece.Bytes;
                _fragments.Clear();
                return;
            }

            if (_header is null)
            {
                return;
            }

            _fragments.Enqueue(new CameraLiveFragment(++_sequence, piece.Bytes, at));
            while (_fragments.Count > Kept)
            {
                _fragments.Dequeue();
            }
        }
    }

    /// <summary>The fragments after <paramref name="sequence"/>, oldest first; with none sent yet, only the newest.</summary>
    public IReadOnlyList<CameraLiveFragment> After(long? sequence)
    {
        lock (_gate)
        {
            if (_fragments.Count == 0)
            {
                return [];
            }

            return sequence is { } last
                ? [.. _fragments.Where(fragment => fragment.Sequence > last)]
                : [_fragments.Last()];
        }
    }
}

/// <summary>
/// The live view (T-483, T-507): when the panel starts watching, the kiosk
/// sends its live video - the header once, then each fragment as FFmpeg
/// finishes it - until the backend says nobody watches any more. Nobody
/// watching, nothing leaves the kiosk.
/// </summary>
public sealed class CameraLiveSender
{
    /// <summary>How often it looks for a new fragment: one goes out as soon as FFmpeg finishes it.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    /// <summary>A fragment older than this is not sent: FFmpeg is not giving any.</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(3);

    /// <summary>With no fragment for this long - the camera is not recording - the kiosk stops trying.</summary>
    public static readonly TimeSpan GiveUpWithoutFrames = TimeSpan.FromSeconds(30);

    /// <summary>Failures in a row before the kiosk stops; the panel asks again if it still watches.</summary>
    public const int MaxFailures = 5;

    /// <summary>
    /// More fragments than this waiting - the line is slower than the video -
    /// and only the newest goes: the picture jumps rather than falls behind.
    /// </summary>
    public const int MaxBehind = 2;

    private readonly Func<CameraLiveFeed?> _feed;
    private readonly Func<Guid, long?, byte[], CancellationToken, Task<LiveVideoAnswer>> _send;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private int _running;

    /// <param name="send">Sends the header (no sequence) or one fragment of a stream.</param>
    public CameraLiveSender(
        Func<CameraLiveFeed?> feed,
        Func<Guid, long?, byte[], CancellationToken, Task<LiveVideoAnswer>> send,
        IClock clock,
        ILogger logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _feed = feed;
        _send = send;
        _clock = clock;
        _logger = logger;
        _delay = delay ?? Task.Delay;
    }

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    /// <summary>Somebody started watching: sends until told to stop. Asked while sending, nothing more happens.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var started = _clock.UtcNow;
            DateTime? lastSent = null;
            Guid? headerSentFor = null;
            long? last = null;
            var failures = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                var now = _clock.UtcNow;
                var feed = _feed();
                var header = feed?.Header;
                var newest = feed?.Newest;

                if (feed is not null && header is not null && newest is not null && now - newest.At <= Stale)
                {
                    try
                    {
                        if (headerSentFor != feed.Stream)
                        {
                            if (!(await _send(feed.Stream, null, header, cancellationToken).ConfigureAwait(false)).Live)
                            {
                                return;
                            }

                            headerSentFor = feed.Stream;
                            last = null;
                        }

                        var waiting = feed.After(last);
                        if (waiting.Count > MaxBehind)
                        {
                            waiting = [waiting[^1]];
                        }

                        foreach (var fragment in waiting)
                        {
                            var answer = await _send(feed.Stream, fragment.Sequence, fragment.Data, cancellationToken).ConfigureAwait(false);
                            if (!answer.Live)
                            {
                                return;
                            }

                            if (answer.NeedHeader)
                            {
                                headerSentFor = null;
                                break;
                            }

                            last = fragment.Sequence;
                            lastSent = now;
                        }

                        failures = 0;
                    }
                    catch (Exception exception) when (exception is HttpRequestException or KioskApiException
                        or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                    {
                        if (++failures >= MaxFailures)
                        {
                            _logger.LogInformation("The live camera view could not reach the backend; it stops until asked again.");
                            return;
                        }
                    }
                }
                else if (now - (lastSent ?? started) > GiveUpWithoutFrames)
                {
                    _logger.LogInformation("The live camera view has no video (the camera is not recording); it stops.");
                    return;
                }

                await _delay(Interval, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }
}
