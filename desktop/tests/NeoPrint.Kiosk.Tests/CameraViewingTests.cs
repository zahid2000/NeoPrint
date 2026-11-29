using System.Net;
using System.Security.Cryptography;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using NeoPrint.Kiosk.Core;
using NeoPrint.Kiosk.Core.Camera;

using Xunit;

namespace NeoPrint.Kiosk.Tests;

/// <summary>
/// Watching the camera from the panel (T-483): FFmpeg gives the live view as
/// H.264 fragments beside the recording (T-507); they leave the kiosk only
/// while somebody watches;
/// the recorded minutes the panel asks for are sent, only those of the span.
/// </summary>
public sealed class CameraViewingTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
    private static readonly string PublicKey = Convert.ToBase64String(RSA.Create(2048).ExportSubjectPublicKeyInfo());

    private readonly string _root = Path.Combine(Path.GetTempPath(), "neoprint-viewing-" + Guid.NewGuid().ToString("N"));
    private readonly TestClock _clock = new(Start);

    [Fact]
    public void Ffmpeg_also_gives_the_live_view_as_h264_fragments_on_its_output()
    {
        var settings = new KioskCameraSettings(KioskCameraSettings.Activity, 2, 20, "1280x720", 10, "cam-test", PublicKey);
        var args = FfmpegCommand.Record(new CameraDevice("Cam", "dshow", "Logitech C270"), "libopenh264", settings, "out/seg-%Y%m%dT%H%M%S.mp4");

        var graph = args[args.ToList().IndexOf("-filter_complex") + 1];
        graph.Should().Contain("split=2").And.Contain("[small]scale='min(1280,iw)':-2,format=yuv420p[live]").And.Contain("mpdecimate=max=50");

        // The recording first, as before; then the live video at the camera's
        // rate, a key frame and a fragment every second, on standard output (T-507).
        args.Should().ContainInOrder("-map", "[rec]", "-c:v", "libopenh264", "out/seg-%Y%m%dT%H%M%S.mp4", "-map", "[live]", "-c:v", "libopenh264", "-b:v", "1020k", "-g", "10");
        args.Should().EndWith(["-f", "mp4", "-movflags", "+frag_keyframe+empty_moov+default_base_moof", "-flush_packets", "1", "pipe:1"]);
        args.Should().NotContain("mjpeg");
    }

    [Fact]
    public void Without_mpdecimate_the_lgpl_build_drops_still_pictures_with_select()
    {
        const string Filters = """
             .. select            V->N       Select video frames to pass in output.
             .. decimate          N->V       Decimate frames (post field matching filter).
            """;

        FfmpegOutput.HasFilter(Filters, "mpdecimate").Should().BeFalse("the Windows LGPL build has no mpdecimate (T-496)");
        FfmpegOutput.HasFilter(Filters + "\n .. mpdecimate        V->V       Remove near-duplicate frames.\n", "mpdecimate").Should().BeTrue();

        var settings = new KioskCameraSettings(KioskCameraSettings.Activity, 2, 20, "1280x720", 10, "cam-test", PublicKey);
        var args = FfmpegCommand.Record(new CameraDevice("Cam", "dshow", "C270"), "libopenh264", settings, "x.mp4", mpdecimate: false);
        var graph = args[args.ToList().IndexOf("-filter_complex") + 1];

        graph.Should().NotContain("mpdecimate").And.Contain("select='gt(scene,0.003)+isnan(prev_selected_t)+gte(t-prev_selected_t,5)'");
    }

    private static byte[] Box(string type, int size)
    {
        var box = new byte[size];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box, (uint)size);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        box[^1] = (byte)size;
        return box;
    }

    [Fact]
    public void Ffmpegs_mp4_is_cut_into_its_header_and_fragments_however_the_bytes_arrive()
    {
        byte[] header = [.. Box("ftyp", 20), .. Box("moov", 30)];
        byte[] first = [.. Box("moof", 24), .. Box("mdat", 40)];
        byte[] second = [.. Box("moof", 25), .. Box("mdat", 41)];
        byte[] stream = [.. header, .. first, .. Box("free", 9), .. second, .. Box("moof", 26)];

        var splitter = new Mp4FragmentSplitter();
        var pieces = new List<Mp4Piece>();
        foreach (var chunk in stream.Chunk(7))
        {
            pieces.AddRange(splitter.Push(chunk));
        }

        pieces.Select(piece => piece.IsHeader).Should().Equal(true, false, false);
        pieces[0].Bytes.Should().Equal(header);
        pieces[1].Bytes.Should().Equal(first);
        pieces[2].Bytes.Should().Equal(second);

        // The unfinished fragment comes with the next bytes.
        splitter.Push(Box("mdat", 16)).Should().ContainSingle().Which.Bytes.Should().Equal([.. Box("moof", 26), .. Box("mdat", 16)]);

        // Bytes that are not a box drop what was gathered; the next header starts again.
        splitter.Push([0, 0, 0, 2, 1, 2, 3, 4]).Should().BeEmpty();
        splitter.Push(header).Should().ContainSingle().Which.IsHeader.Should().BeTrue();
    }

    [Fact]
    public void The_feed_keeps_the_header_and_the_newest_seconds_and_a_new_header_starts_over()
    {
        var feed = new CameraLiveFeed();
        feed.Add(new Mp4Piece(false, [1]), Start);
        feed.Newest.Should().BeNull("a fragment is nothing without its header");

        feed.Add(new Mp4Piece(true, [9]), Start);
        for (var i = 1; i <= 5; i++)
        {
            feed.Add(new Mp4Piece(false, [(byte)i]), Start.AddSeconds(i));
        }

        feed.After(null).Should().ContainSingle().Which.Sequence.Should().Be(5, "a panel starting gets the newest only");
        feed.After(3).Select(fragment => fragment.Sequence).Should().Equal(4, 5);
        feed.After(1).Should().HaveCount(CameraLiveFeed.Kept);

        feed.Add(new Mp4Piece(true, [8]), Start.AddSeconds(6));
        feed.Header.Should().Equal(8);
        feed.Newest.Should().BeNull();
    }

    private sealed class LiveBackend
    {
        public List<(Guid Stream, long? Sequence)> Sent { get; } = [];

        public int StopAfter { get; set; } = int.MaxValue;

        public bool LoseHeaderOnce { get; set; }

        public Task<LiveVideoAnswer> SendAsync(Guid stream, long? sequence, byte[] bytes, CancellationToken cancellationToken)
        {
            Sent.Add((stream, sequence));
            if (Sent.Count >= StopAfter)
            {
                return Task.FromResult(new LiveVideoAnswer(false));
            }

            if (sequence is not null && LoseHeaderOnce)
            {
                LoseHeaderOnce = false;
                return Task.FromResult(new LiveVideoAnswer(true, NeedHeader: true));
            }

            return Task.FromResult(new LiveVideoAnswer(true));
        }
    }

    [Fact]
    public async Task The_live_video_goes_header_first_each_fragment_once_while_somebody_watches()
    {
        var feed = new CameraLiveFeed();
        feed.Add(new Mp4Piece(true, [9]), Start);
        feed.Add(new Mp4Piece(false, [1]), Start);
        var backend = new LiveBackend { StopAfter = 6, LoseHeaderOnce = false };
        var ticks = 0;
        var sender = new CameraLiveSender(
            () => feed,
            backend.SendAsync,
            _clock,
            NullLogger.Instance,
            (wait, _) =>
            {
                // A new fragment every other look.
                _clock.Now += wait;
                if (++ticks % 2 == 0)
                {
                    feed.Add(new Mp4Piece(false, [(byte)ticks]), _clock.Now);
                }

                return Task.CompletedTask;
            });

        await sender.RunAsync(TestContext.Current.CancellationToken);

        backend.Sent.Select(sent => sent.Sequence).Should().Equal(null, 1, 2, 3, 4, 5);
        backend.Sent.Should().OnlyContain(sent => sent.Stream == feed.Stream);
        sender.IsRunning.Should().BeFalse("the sixth answer said nobody watches any more");
    }

    [Fact]
    public async Task The_header_goes_again_when_the_backend_lost_it_or_ffmpeg_started_over()
    {
        var feed = new CameraLiveFeed();
        feed.Add(new Mp4Piece(true, [9]), Start);
        feed.Add(new Mp4Piece(false, [1]), Start);
        var backend = new LiveBackend { StopAfter = 7, LoseHeaderOnce = true };
        var looks = 0;
        var sender = new CameraLiveSender(
            () => feed,
            backend.SendAsync,
            _clock,
            NullLogger.Instance,
            (wait, _) =>
            {
                _clock.Now += wait;
                if (++looks == 3)
                {
                    // FFmpeg restarted: a new stream.
                    feed = new CameraLiveFeed();
                    feed.Add(new Mp4Piece(true, [7]), _clock.Now);
                }

                feed.Add(new Mp4Piece(false, [(byte)looks]), _clock.Now);
                return Task.CompletedTask;
            });

        await sender.RunAsync(TestContext.Current.CancellationToken);

        // Header, fragment (lost header), header again, fragments, then the new stream's header.
        backend.Sent.Select(sent => sent.Sequence).Should().StartWith([null, 1, null, 2]);
        backend.Sent.Select(sent => sent.Stream).Distinct().Should().HaveCount(2);
        backend.Sent.Last(sent => sent.Sequence is null).Stream.Should().Be(feed.Stream);
    }

    [Fact]
    public async Task A_slow_line_skips_to_the_newest_fragment_rather_than_falling_behind()
    {
        var feed = new CameraLiveFeed();
        feed.Add(new Mp4Piece(true, [9]), Start);
        feed.Add(new Mp4Piece(false, [1]), Start);
        var backend = new LiveBackend { StopAfter = 4 };
        var sender = new CameraLiveSender(
            () => feed,
            backend.SendAsync,
            _clock,
            NullLogger.Instance,
            (wait, _) =>
            {
                // Three fragments came while one was sent.
                _clock.Now += wait;
                for (var i = 0; i < 3; i++)
                {
                    feed.Add(new Mp4Piece(false, [2]), _clock.Now);
                }

                return Task.CompletedTask;
            });

        await sender.RunAsync(TestContext.Current.CancellationToken);

        backend.Sent.Select(sent => sent.Sequence).Should().Equal(null, 1, 4, 7);
    }

    [Fact]
    public async Task Without_video_the_live_view_stops_on_its_own_and_sends_nothing_old()
    {
        var feed = new CameraLiveFeed();
        feed.Add(new Mp4Piece(true, [9]), Start.AddMinutes(-1));
        feed.Add(new Mp4Piece(false, [1]), Start.AddMinutes(-1));
        var backend = new LiveBackend();
        var sender = new CameraLiveSender(
            () => feed,
            backend.SendAsync,
            _clock,
            NullLogger.Instance,
            (wait, _) =>
            {
                _clock.Now += wait;
                return Task.CompletedTask;
            });

        await sender.RunAsync(TestContext.Current.CancellationToken);

        backend.Sent.Should().BeEmpty();
        _clock.Now.Should().BeAfter(Start + CameraLiveSender.GiveUpWithoutFrames);
    }

    [Fact]
    public async Task The_minutes_asked_for_are_sent_only_those_of_the_span_and_the_request_answered()
    {
        var vault = Vault();
        Sealed(vault, Start.AddMinutes(-10));
        Sealed(vault, Start);
        Sealed(vault, Start.AddMinutes(1));
        Sealed(vault, Start.AddMinutes(30));

        var request = new CameraFootageRequest(Guid.NewGuid(), Start, Start.AddMinutes(5));
        var sent = new List<DateTime>();
        var answered = new Dictionary<Guid, int>();
        var footage = new CameraFootageSender(
            vault,
            _ => Task.FromResult<IReadOnlyList<CameraFootageRequest>>(answered.ContainsKey(request.Id) ? [] : [request]),
            (id, minute, _) =>
            {
                id.Should().Be(request.Id);
                sent.Add(minute.Start);
                return Task.CompletedTask;
            },
            (id, minutes, _) =>
            {
                answered[id] = minutes;
                return Task.CompletedTask;
            },
            NullLogger.Instance);

        (await footage.StepAsync(TestContext.Current.CancellationToken)).Should().Be(2);
        sent.Should().Equal(Start, Start.AddMinutes(1));
        answered[request.Id].Should().Be(2);

        // Answered: not sent again.
        (await footage.StepAsync(TestContext.Current.CancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_backend_out_of_reach_leaves_the_request_open_for_the_next_round()
    {
        var vault = Vault();
        Sealed(vault, Start);
        var request = new CameraFootageRequest(Guid.NewGuid(), Start, Start.AddMinutes(5));
        var completed = false;
        var reachable = false;
        var footage = new CameraFootageSender(
            vault,
            _ => Task.FromResult<IReadOnlyList<CameraFootageRequest>>(completed ? [] : [request]),
            (_, _, _) => reachable ? Task.CompletedTask : throw new HttpRequestException("offline"),
            (_, _, _) =>
            {
                completed = true;
                return Task.CompletedTask;
            },
            NullLogger.Instance);

        (await footage.StepAsync(TestContext.Current.CancellationToken)).Should().Be(0);
        completed.Should().BeFalse();

        reachable = true;
        (await footage.StepAsync(TestContext.Current.CancellationToken)).Should().Be(1);
        completed.Should().BeTrue();
    }

    [Fact]
    public async Task A_minute_the_backend_refuses_does_not_stop_the_others()
    {
        var vault = Vault();
        Sealed(vault, Start);
        Sealed(vault, Start.AddMinutes(1));
        var request = new CameraFootageRequest(Guid.NewGuid(), Start, Start.AddMinutes(5));
        var answered = -1;
        var footage = new CameraFootageSender(
            vault,
            _ => Task.FromResult<IReadOnlyList<CameraFootageRequest>>(answered >= 0 ? [] : [request]),
            (_, minute, _) => minute.Start == Start
                ? throw new KioskApiException(HttpStatusCode.Conflict, "camera.segmentInvalid", "refused")
                : Task.CompletedTask,
            (_, minutes, _) =>
            {
                answered = minutes;
                return Task.CompletedTask;
            },
            NullLogger.Instance);

        await footage.StepAsync(TestContext.Current.CancellationToken);

        answered.Should().Be(1);
    }

    private CameraVault Vault() => new(_root, _clock, NullLogger.Instance, _ => 100L * 1024 * 1024 * 1024, TimeZoneInfo.Utc);

    private static void Sealed(CameraVault vault, DateTime start)
    {
        vault.Prepare();
        File.WriteAllBytes(Path.Combine(vault.SealedDirectory, CameraVault.SealedName(start, TimeSpan.FromSeconds(60))), [1, 2, 3]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class TestClock(DateTime now) : IClock
    {
        public DateTime Now { get; set; } = now;

        public DateTime UtcNow => Now;
    }
}
