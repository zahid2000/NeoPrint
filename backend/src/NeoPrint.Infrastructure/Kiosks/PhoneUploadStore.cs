using MediatR;

using Microsoft.Extensions.Configuration;

using MongoDB.Driver;

using NeoPrint.Application.Kiosks;
using NeoPrint.Domain.Kiosks;
using NeoPrint.Infrastructure.Persistence;

namespace NeoPrint.Infrastructure.Kiosks;

/// <summary>Phone uploads in Mongo (T-504).</summary>
public sealed class PhoneUploadRepository : IPhoneUploadRepository
{
    private readonly MongoContext _context;

    public PhoneUploadRepository(MongoContext context) => _context = context;

    public Task AddAsync(PhoneUpload upload, CancellationToken cancellationToken = default)
        => _context.PhoneUploads.InsertOneAsync(upload, cancellationToken);

    public Task<PhoneUpload?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        => _context.PhoneUploads.Find(upload => upload.TokenHash == tokenHash).FirstOrDefaultAsync(cancellationToken)!;

    public Task<PhoneUpload?> FindAsync(Guid kioskId, Guid id, CancellationToken cancellationToken = default)
        => _context.PhoneUploads.Find(upload => upload.KioskId == kioskId && upload.Id == id).FirstOrDefaultAsync(cancellationToken)!;

    public async Task<IReadOnlyList<PhoneUpload>> ListUnclosedAsync(Guid kioskId, CancellationToken cancellationToken = default)
        => await _context.PhoneUploads
            .Find(upload => upload.KioskId == kioskId && upload.Status != PhoneUploadStatus.Closed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<PhoneUpload>> ListExpiredAsync(DateTime now, int limit, CancellationToken cancellationToken = default)
        => await _context.PhoneUploads
            .Find(upload => upload.Status != PhoneUploadStatus.Closed && upload.ExpiresAt < now)
            .SortBy(upload => upload.ExpiresAt)
            .Limit(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task UpdateAsync(PhoneUpload upload, CancellationToken cancellationToken = default)
        => _context.PhoneUploads.ReplaceOneAsync(stored => stored.Id == upload.Id, upload, cancellationToken: cancellationToken);

    public async Task<int> DeleteClosedBeforeAsync(DateTime before, CancellationToken cancellationToken = default)
        => (int)(await _context.PhoneUploads
                .DeleteManyAsync(upload => upload.Status == PhoneUploadStatus.Closed && upload.ExpiresAt < before, cancellationToken)
                .ConfigureAwait(false))
            .DeletedCount;
}

/// <summary>
/// The phone's page address (T-504): <c>PhoneUpload:PageBaseUrl</c>, e.g.
/// <c>https://upload.neoprint.az</c>; the page is <c>{base}/u/{key}</c>.
/// </summary>
public sealed class PhoneUploadLinks : IPhoneUploadLinks
{
    private readonly string _base;

    public PhoneUploadLinks(IConfiguration configuration)
        => _base = (configuration["PhoneUpload:PageBaseUrl"] ?? "http://localhost:5080").TrimEnd('/');

    public string PageUrl(string token) => $"{_base}/u/{token}";
}

/// <summary>Phone uploads past their time, as a Hangfire job.</summary>
public sealed class PhoneUploadJobs
{
    public const string PurgeJobId = "phone-upload-purge";

    /// <summary>A sent file waits half an hour; a QR lives a quarter: every five minutes is close enough.</summary>
    public const string EveryFiveMinutes = "*/5 * * * *";

    private readonly ISender _sender;

    public PhoneUploadJobs(ISender sender) => _sender = sender;

    public Task<int> PurgeAsync(CancellationToken cancellationToken)
        => _sender.Send(new PurgePhoneUploadsCommand(), cancellationToken);
}
