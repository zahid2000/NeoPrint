using System.Security.Cryptography;
using System.Text;

using MediatR;

using Microsoft.Extensions.Logging;

using NeoPrint.Application.Abstractions;
using NeoPrint.Application.Features;
using NeoPrint.Application.Files;
using NeoPrint.Application.PrintJobs;
using NeoPrint.Documents;
using NeoPrint.Domain.Common;
using NeoPrint.Domain.Files;
using NeoPrint.Domain.Kiosks;
using NeoPrint.Domain.Settings;

namespace NeoPrint.Application.Kiosks;

/// <summary>Where phone uploads are kept (T-504).</summary>
public interface IPhoneUploadRepository
{
    Task AddAsync(PhoneUpload upload, CancellationToken cancellationToken = default);

    Task<PhoneUpload?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task<PhoneUpload?> FindAsync(Guid kioskId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>The kiosk's sessions not yet closed: a new QR closes them.</summary>
    Task<IReadOnlyList<PhoneUpload>> ListUnclosedAsync(Guid kioskId, CancellationToken cancellationToken = default);

    /// <summary>Sessions not closed whose time ran out, oldest first.</summary>
    Task<IReadOnlyList<PhoneUpload>> ListExpiredAsync(DateTime now, int limit, CancellationToken cancellationToken = default);

    Task UpdateAsync(PhoneUpload upload, CancellationToken cancellationToken = default);

    /// <summary>Closed sessions older than this: their record goes too.</summary>
    Task<int> DeleteClosedBeforeAsync(DateTime before, CancellationToken cancellationToken = default);
}

/// <summary>The limits of phone uploads (<c>PhoneUpload.MaxFiles</c>).</summary>
public static class PhoneUploadSettings
{
    public const int DefaultMaxFiles = 5;

    public const int MinMaxFiles = 1;

    public const int MaxMaxFiles = 20;

    /// <summary>The flag that turns it on, globally and per kiosk.</summary>
    public const string Flag = "kiosk_phone_upload";
}

/// <summary>What the kiosk needs to show the QR.</summary>
/// <param name="Token">The link's key: shown in the QR, never stored here.</param>
public sealed record PhoneUploadStarted(Guid Id, string Token, string Url, DateTime ExpiresAt, int MaxFiles, long MaxBytes);

public sealed record PhoneUploadFileView(Guid Id, string Name, string Extension, long Size);

/// <summary>A session, for the kiosk and for the phone: nothing about the kiosk itself.</summary>
public sealed record PhoneUploadView(
    Guid Id, string Status, DateTime ExpiresAt, int MaxFiles, long MaxBytes, IReadOnlyList<string> Extensions, IReadOnlyList<PhoneUploadFileView> Files);

/// <summary>A stored file, opened for the kiosk.</summary>
public sealed record PhoneUploadContent(Stream Content, string Name, string MediaType, long Size);

/// <summary>The kiosk shows a QR (T-504): earlier sessions of the kiosk close.</summary>
public sealed record StartPhoneUploadCommand(Guid DeviceId) : IRequest<PhoneUploadStarted>;

public sealed record GetKioskPhoneUploadQuery(Guid DeviceId, Guid Id) : IRequest<PhoneUploadView>;

public sealed record OpenKioskPhoneUploadFileQuery(Guid DeviceId, Guid Id, Guid FileId) : IRequest<PhoneUploadContent>;

/// <summary>The kiosk took the files, left the QR screen, or cancelled: the link dies, the files go.</summary>
public sealed record CloseKioskPhoneUploadCommand(Guid DeviceId, Guid Id) : IRequest;

public sealed record GetPublicPhoneUploadQuery(string Token) : IRequest<PhoneUploadView>;

public sealed record AddPhoneUploadFileCommand(string Token, string FileName, Stream Content, long? Length) : IRequest<PhoneUploadFileView>;

public sealed record RemovePhoneUploadFileCommand(string Token, Guid FileId) : IRequest;

public sealed record SendPhoneUploadCommand(string Token) : IRequest;

/// <summary>Hangfire: sessions past their time close and their files go.</summary>
public sealed record PurgePhoneUploadsCommand : IRequest<int>;

public sealed class PhoneUploadHandlers :
    IRequestHandler<StartPhoneUploadCommand, PhoneUploadStarted>,
    IRequestHandler<GetKioskPhoneUploadQuery, PhoneUploadView>,
    IRequestHandler<OpenKioskPhoneUploadFileQuery, PhoneUploadContent>,
    IRequestHandler<CloseKioskPhoneUploadCommand>,
    IRequestHandler<GetPublicPhoneUploadQuery, PhoneUploadView>,
    IRequestHandler<AddPhoneUploadFileCommand, PhoneUploadFileView>,
    IRequestHandler<RemovePhoneUploadFileCommand>,
    IRequestHandler<SendPhoneUploadCommand>,
    IRequestHandler<PurgePhoneUploadsCommand, int>
{
    private readonly IPhoneUploadRepository _uploads;
    private readonly IKioskDeviceRepository _devices;
    private readonly IFileStorage _storage;
    private readonly IFeatureFlagEvaluator _features;
    private readonly ISettingsReader _settings;
    private readonly FileIntake _intake;
    private readonly IKioskNotifier _notifier;
    private readonly IPhoneUploadLinks _links;
    private readonly IClock _clock;
    private readonly ILogger<PhoneUploadHandlers> _logger;

    public PhoneUploadHandlers(
        IPhoneUploadRepository uploads,
        IKioskDeviceRepository devices,
        IFileStorage storage,
        IFeatureFlagEvaluator features,
        ISettingsReader settings,
        FileIntake intake,
        IKioskNotifier notifier,
        IPhoneUploadLinks links,
        IClock clock,
        ILogger<PhoneUploadHandlers> logger)
    {
        _uploads = uploads;
        _devices = devices;
        _storage = storage;
        _features = features;
        _settings = settings;
        _intake = intake;
        _notifier = notifier;
        _links = links;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PhoneUploadStarted> Handle(StartPhoneUploadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var kioskId = await KioskOfAsync(request.DeviceId, cancellationToken).ConfigureAwait(false);
        await _features.RequireAsync(PhoneUploadSettings.Flag, kioskId, null, cancellationToken).ConfigureAwait(false);

        // One QR at a time: what an earlier customer left is closed.
        foreach (var earlier in await _uploads.ListUnclosedAsync(kioskId, cancellationToken).ConfigureAwait(false))
        {
            await CloseAsync(earlier, cancellationToken).ConfigureAwait(false);
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = _clock.UtcNow;
        var maxFiles = Math.Clamp(
            await _settings.GetIntAsync(SettingKeys.PhoneUploadMaxFiles, PhoneUploadSettings.DefaultMaxFiles, cancellationToken).ConfigureAwait(false),
            PhoneUploadSettings.MinMaxFiles,
            PhoneUploadSettings.MaxMaxFiles);

        var upload = new PhoneUpload
        {
            KioskId = kioskId,
            TokenHash = Hash(token),
            MaxFiles = maxFiles,
            MaxBytes = await _intake.MaxBytesAsync(kioskId, cancellationToken).ConfigureAwait(false),
            ExpiresAt = now + PhoneUpload.Lifetime,
        };
        await _uploads.AddAsync(upload, cancellationToken).ConfigureAwait(false);

        return new PhoneUploadStarted(upload.Id, token, _links.PageUrl(token), upload.ExpiresAt, upload.MaxFiles, upload.MaxBytes);
    }

    public async Task<PhoneUploadView> Handle(GetKioskPhoneUploadQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return View(await KiosksAsync(request.DeviceId, request.Id, cancellationToken).ConfigureAwait(false));
    }

    public async Task<PhoneUploadContent> Handle(OpenKioskPhoneUploadFileQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var upload = await KiosksAsync(request.DeviceId, request.Id, cancellationToken).ConfigureAwait(false);
        if (!upload.IsSent(_clock.UtcNow))
        {
            throw new DomainException("phoneUpload.gone");
        }

        var file = upload.Files.FirstOrDefault(candidate => candidate.Id == request.FileId)
                   ?? throw new NotFoundException("phoneUploadFile");

        var stream = await _storage.OpenReadAsync(ToStored(file.Object), StorageBucket.Temp, cancellationToken).ConfigureAwait(false);
        return new PhoneUploadContent(stream, file.Name, file.MediaType, file.Size);
    }

    public async Task Handle(CloseKioskPhoneUploadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await CloseAsync(await KiosksAsync(request.DeviceId, request.Id, cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PhoneUploadView> Handle(GetPublicPhoneUploadQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return View(await OpenByTokenAsync(request.Token, cancellationToken).ConfigureAwait(false));
    }

    public async Task<PhoneUploadFileView> Handle(AddPhoneUploadFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var upload = await OpenByTokenAsync(request.Token, cancellationToken).ConfigureAwait(false);
        if (upload.Files.Count >= upload.MaxFiles)
        {
            throw new DomainException(UserMessage.Of("phoneUpload.tooMany", ("max", upload.MaxFiles)));
        }

        var name = SafeName(request.FileName);
        var extension = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        var format = FileFormats.Find(extension);
        if (format is null || !(await AllowedAsync(cancellationToken).ConfigureAwait(false)).Contains(extension))
        {
            throw new DomainException("phoneUpload.type");
        }

        if (request.Length is { } announced)
        {
            FileIntake.EnsureWithin(announced, upload.MaxBytes);
        }

        // Counted as it is read: a body larger than it said is not kept.
        await using var limited = new CappedStream(request.Content, upload.MaxBytes);
        var id = Guid.NewGuid();
        var stored = await _storage.WriteAsync(
                StorageBucket.Temp, $"phone-uploads/{upload.Id:N}/{id:N}", limited, format.MediaType, cancellationToken)
            .ConfigureAwait(false);

        if (stored.PlaintextLength == 0)
        {
            await DeleteQuietlyAsync(stored, cancellationToken).ConfigureAwait(false);
            throw new DomainException("phoneUpload.emptyFile");
        }

        var file = new PhoneUploadFile(
            id, name, extension, format.MediaType, stored.PlaintextLength,
            new FileObject(stored.ProviderId, stored.Key, stored.Sha256, stored.EncryptedLength, stored.PlaintextLength, stored.KekId),
            _clock.UtcNow);

        try
        {
            upload.Add(file, _clock.UtcNow);
            await _uploads.UpdateAsync(upload, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await DeleteQuietlyAsync(stored, cancellationToken).ConfigureAwait(false);
            throw;
        }

        await _notifier.PhoneUploadChangedAsync(upload.KioskId, upload.Id, upload.Files.Count, cancellationToken).ConfigureAwait(false);
        return new PhoneUploadFileView(file.Id, file.Name, file.Extension, file.Size);
    }

    public async Task Handle(RemovePhoneUploadFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var upload = await OpenByTokenAsync(request.Token, cancellationToken).ConfigureAwait(false);
        var removed = upload.Remove(request.FileId, _clock.UtcNow);
        if (removed is null)
        {
            return;
        }

        await _uploads.UpdateAsync(upload, cancellationToken).ConfigureAwait(false);
        await DeleteQuietlyAsync(ToStored(removed.Object), cancellationToken).ConfigureAwait(false);
        await _notifier.PhoneUploadChangedAsync(upload.KioskId, upload.Id, upload.Files.Count, cancellationToken).ConfigureAwait(false);
    }

    public async Task Handle(SendPhoneUploadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var upload = await OpenByTokenAsync(request.Token, cancellationToken).ConfigureAwait(false);
        upload.Send(_clock.UtcNow);
        await _uploads.UpdateAsync(upload, cancellationToken).ConfigureAwait(false);
        await _notifier.PhoneUploadSentAsync(upload.KioskId, upload.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> Handle(PurgePhoneUploadsCommand request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var closed = 0;
        foreach (var upload in await _uploads.ListExpiredAsync(now, 200, cancellationToken).ConfigureAwait(false))
        {
            await CloseAsync(upload, cancellationToken).ConfigureAwait(false);
            closed++;
        }

        // The record of a closed session holds nothing but its times: a day is enough.
        await _uploads.DeleteClosedBeforeAsync(now.AddDays(-1), cancellationToken).ConfigureAwait(false);
        return closed;
    }

    /// <summary>The SHA-256 of a link's key, hex: all that is kept of it.</summary>
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private async Task CloseAsync(PhoneUpload upload, CancellationToken cancellationToken)
    {
        var files = upload.Close(_clock.UtcNow);
        await _uploads.UpdateAsync(upload, cancellationToken).ConfigureAwait(false);
        foreach (var file in files)
        {
            await DeleteQuietlyAsync(ToStored(file.Object), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<PhoneUpload> OpenByTokenAsync(string token, CancellationToken cancellationToken)
    {
        // A key of another length is no key of ours: not looked up.
        if (string.IsNullOrWhiteSpace(token) || token.Length is < 20 or > 40)
        {
            throw new NotFoundException("phoneUpload");
        }

        var upload = await _uploads.FindByTokenHashAsync(Hash(token), cancellationToken).ConfigureAwait(false);
        if (upload is null || !upload.IsOpen(_clock.UtcNow))
        {
            throw new DomainException("phoneUpload.gone");
        }

        return upload;
    }

    private async Task<PhoneUpload> KiosksAsync(Guid deviceId, Guid id, CancellationToken cancellationToken)
    {
        var kioskId = await KioskOfAsync(deviceId, cancellationToken).ConfigureAwait(false);
        return await _uploads.FindAsync(kioskId, id, cancellationToken).ConfigureAwait(false)
               ?? throw new NotFoundException("phoneUpload");
    }

    private async Task<Guid> KioskOfAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        var device = await _devices.FindByIdAsync(deviceId, cancellationToken).ConfigureAwait(false);
        return device?.KioskId ?? throw new DomainException("devices.notBound");
    }

    private async Task<HashSet<string>> AllowedAsync(CancellationToken cancellationToken)
    {
        var allowed = await _settings.GetAsync(SettingKeys.FilesAllowedFormats, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(allowed)
            ? FileFormats.Extensions.ToHashSet(StringComparer.OrdinalIgnoreCase)
            : allowed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private PhoneUploadView View(PhoneUpload upload) => new(
        upload.Id,
        upload.Status.ToString(),
        upload.ExpiresAt,
        upload.MaxFiles,
        upload.MaxBytes,
        FileFormats.Extensions,
        [.. upload.Files.Select(file => new PhoneUploadFileView(file.Id, file.Name, file.Extension, file.Size))]);

    /// <summary>The name as the phone gave it, without a path and without what a file system refuses.</summary>
    private static string SafeName(string name)
    {
        var plain = Path.GetFileName((name ?? string.Empty).Replace('\\', '/'));
        var cleaned = new string([.. plain.Where(ch => !char.IsControl(ch) && ch is not ('/' or ':' or '*' or '?' or '"' or '<' or '>' or '|'))]).Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "fayl";
        }

        return cleaned.Length <= 120 ? cleaned : cleaned[..80] + cleaned[^40..];
    }

    private async Task DeleteQuietlyAsync(StoredObject stored, CancellationToken cancellationToken)
    {
        try
        {
            await _storage.DeleteAsync(stored, StorageBucket.Temp, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The temporary bucket is emptied after a day anyway (plan section 2.10).
            _logger.LogWarning(exception, "A phone upload's file could not be deleted ({StorageKey}).", stored.Key);
        }
    }

    private static StoredObject ToStored(FileObject stored) => new(
        stored.ProviderId, stored.Key, stored.Sha256, stored.EncryptedLength, stored.PlaintextLength, stored.KekId);

    /// <summary>Reads at most the limit; one byte more and the file is refused.</summary>
    private sealed class CappedStream(Stream inner, long limit) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => _read; set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            _read += read;
            if (_read > limit)
            {
                FileIntake.EnsureWithin(_read, limit);
            }

            return read;
        }
    }
}

/// <summary>Where the phone's page is: <c>https://upload.{host}/u/{key}</c> (configuration <c>PhoneUpload:PageBaseUrl</c>).</summary>
public interface IPhoneUploadLinks
{
    string PageUrl(string token);
}
