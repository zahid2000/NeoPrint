namespace NeoPrint.Kiosk.Core;

/// <summary>A QR for the phone (T-504): the link, its time and limits.</summary>
public sealed record PhoneUploadSession(Guid Id, string Url, DateTime ExpiresAt, int MaxFiles, long MaxBytes);

public sealed record PhoneUploadFileInfo(Guid Id, string Name, string Extension, long Size);

/// <summary>Where the phone is: <c>Open</c> (adding), <c>Sent</c> (the files wait), <c>Closed</c>.</summary>
public sealed record PhoneUploadState(Guid Id, string Status, DateTime ExpiresAt, IReadOnlyList<PhoneUploadFileInfo> Files)
{
    public bool IsSent => Status == "Sent";

    public bool IsClosed => Status == "Closed";
}

public sealed partial class KioskApiClient
{
    /// <summary>Opens a phone upload for the QR (T-504); earlier ones of this kiosk close.</summary>
    public async Task<PhoneUploadSession> StartPhoneUploadAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(HttpMethod.Post, "api/kiosks/me/phone-uploads", cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync<PhoneUploadSession>(request, cancellationToken).ConfigureAwait(false);
    }

    public Task<PhoneUploadState> PhoneUploadAsync(Guid id, CancellationToken cancellationToken = default)
        => GetAsync<PhoneUploadState>($"api/kiosks/me/phone-uploads/{id}", cancellationToken);

    /// <summary>Writes one sent file to <paramref name="path"/>.</summary>
    public async Task DownloadPhoneUploadFileAsync(Guid id, Guid fileId, string path, CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(HttpMethod.Get, $"api/kiosks/me/phone-uploads/{id}/files/{fileId}", cancellationToken)
            .ConfigureAwait(false);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await ThrowIfProblemAsync(response, cancellationToken).ConfigureAwait(false);

        await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The link dies and the backend deletes the files: taken, cancelled or left.</summary>
    public async Task ClosePhoneUploadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(HttpMethod.Delete, $"api/kiosks/me/phone-uploads/{id}", cancellationToken)
            .ConfigureAwait(false);

        await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
