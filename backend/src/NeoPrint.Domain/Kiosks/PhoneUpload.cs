using NeoPrint.Domain.Common;
using NeoPrint.Domain.Files;

namespace NeoPrint.Domain.Kiosks;

/// <summary>Where a phone upload stands (T-504).</summary>
public enum PhoneUploadStatus
{
    /// <summary>The kiosk shows the QR; the phone may add and remove files.</summary>
    Open = 0,

    /// <summary>"Çapa göndər": the files wait for the kiosk; the link no longer works.</summary>
    Sent = 1,

    /// <summary>The kiosk took the files, cancelled, or the time ran out: nothing is kept.</summary>
    Closed = 2,
}

/// <summary>One file a phone sent, encrypted in the temporary bucket.</summary>
public sealed record PhoneUploadFile(Guid Id, string Name, string Extension, string MediaType, long Size, FileObject Object, DateTime AddedAt);

/// <summary>
/// A customer at a kiosk sends files from their phone (T-504, docs/PHONE_UPLOAD.md):
/// the kiosk shows a QR with a one-off link, the phone's page adds files and
/// sends them, and the kiosk shows them as a list, each paid and printed on
/// its own (T-503). Nobody signs in.
/// </summary>
/// <remarks>
/// Only the SHA-256 of the link's key is kept: the key is on the kiosk's
/// screen and in the phone's address bar, nowhere else. The link works while
/// the session is <see cref="PhoneUploadStatus.Open"/> and not past
/// <see cref="ExpiresAt"/>.
/// </remarks>
public sealed class PhoneUpload : Entity
{
    /// <summary>How long a QR stays usable.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    /// <summary>How long sent files wait for the kiosk to take them.</summary>
    public static readonly TimeSpan SentLifetime = TimeSpan.FromMinutes(30);

    public Guid KioskId { get; set; }

    /// <summary>SHA-256 of the link's key, hex.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public PhoneUploadStatus Status { get; private set; } = PhoneUploadStatus.Open;

    /// <summary>The most files this session takes (<c>PhoneUpload.MaxFiles</c> when it opened).</summary>
    public int MaxFiles { get; set; }

    /// <summary>The largest file it takes (the kiosk's limit when it opened).</summary>
    public long MaxBytes { get; set; }

    public List<PhoneUploadFile> Files { get; set; } = [];

    public DateTime ExpiresAt { get; set; }

    public DateTime? SentAt { get; private set; }

    public DateTime? ClosedAt { get; private set; }

    /// <summary>Whether the phone's link still works.</summary>
    public bool IsOpen(DateTime now) => Status == PhoneUploadStatus.Open && now < ExpiresAt;

    /// <summary>Whether the kiosk may still take the files.</summary>
    public bool IsSent(DateTime now) => Status == PhoneUploadStatus.Sent && now < ExpiresAt;

    /// <summary>Adds a file the phone sent; the caller stored it already.</summary>
    public void Add(PhoneUploadFile file, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!IsOpen(now))
        {
            throw new DomainException("phoneUpload.gone");
        }

        if (Files.Count >= MaxFiles)
        {
            throw new DomainException(UserMessage.Of("phoneUpload.tooMany", ("max", MaxFiles)));
        }

        Files.Add(file);
    }

    /// <summary>Takes a file off the list; the caller deletes what is stored.</summary>
    public PhoneUploadFile? Remove(Guid fileId, DateTime now)
    {
        if (!IsOpen(now))
        {
            throw new DomainException("phoneUpload.gone");
        }

        var file = Files.FirstOrDefault(candidate => candidate.Id == fileId);
        if (file is not null)
        {
            Files.Remove(file);
        }

        return file;
    }

    /// <summary>"Çapa göndər": the link stops working, the kiosk takes the files.</summary>
    public void Send(DateTime now)
    {
        if (!IsOpen(now))
        {
            throw new DomainException("phoneUpload.gone");
        }

        if (Files.Count == 0)
        {
            throw new DomainException("phoneUpload.empty");
        }

        Status = PhoneUploadStatus.Sent;
        SentAt = now;
        ExpiresAt = now + SentLifetime;
    }

    /// <summary>Nothing more: taken by the kiosk, cancelled, or expired. Said twice, nothing changes.</summary>
    /// <returns>The files whose stored objects the caller deletes.</returns>
    public IReadOnlyList<PhoneUploadFile> Close(DateTime now)
    {
        if (Status == PhoneUploadStatus.Closed)
        {
            return [];
        }

        Status = PhoneUploadStatus.Closed;
        ClosedAt = now;
        var files = Files.ToList();
        Files.Clear();
        return files;
    }
}
