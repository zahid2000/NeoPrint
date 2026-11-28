using MediatR;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

using NeoPrint.Api.Infrastructure;
using NeoPrint.Application.Abstractions;
using NeoPrint.Application.Kiosks;

namespace NeoPrint.Api.Controllers;

/// <summary>
/// The kiosk's side of a phone upload (T-504, docs/PHONE_UPLOAD.md): it opens
/// one for its QR, reads the files once they are sent, and closes it.
/// </summary>
[ApiController]
[Route("api/kiosks/me/phone-uploads")]
[Authorize(Policy = AuthorizationPolicies.Kiosk)]
public sealed class KioskPhoneUploadsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICurrentUser _currentUser;

    public KioskPhoneUploadsController(ISender sender, ICurrentUser currentUser)
    {
        _sender = sender;
        _currentUser = currentUser;
    }

    /// <summary>A new QR; earlier sessions of this kiosk close.</summary>
    [HttpPost]
    public async Task<ActionResult<PhoneUploadStarted>> Start(CancellationToken cancellationToken)
        => _currentUser.DeviceId is { } deviceId
            ? Ok(await _sender.Send(new StartPhoneUploadCommand(deviceId), cancellationToken))
            : Forbid();

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PhoneUploadView>> Get(Guid id, CancellationToken cancellationToken)
        => _currentUser.DeviceId is { } deviceId
            ? Ok(await _sender.Send(new GetKioskPhoneUploadQuery(deviceId, id), cancellationToken))
            : Forbid();

    /// <summary>One sent file, decrypted for the kiosk.</summary>
    [HttpGet("{id:guid}/files/{fileId:guid}")]
    public async Task<IActionResult> File(Guid id, Guid fileId, CancellationToken cancellationToken)
    {
        if (_currentUser.DeviceId is not { } deviceId)
        {
            return Forbid();
        }

        var content = await _sender.Send(new OpenKioskPhoneUploadFileQuery(deviceId, id, fileId), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return File(content.Content, content.MediaType);
    }

    /// <summary>Taken, cancelled or left: the link dies and the files are deleted.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.DeviceId is not { } deviceId)
        {
            return Forbid();
        }

        await _sender.Send(new CloseKioskPhoneUploadCommand(deviceId, id), cancellationToken);
        return NoContent();
    }
}

/// <summary>
/// The phone's side (T-504): nobody signs in; the link's key is the only way
/// in, and only to the files of its own session. Rate-limited per address.
/// </summary>
[ApiController]
[Route("api/phone-uploads/{token}")]
[AllowAnonymous]
[EnableRateLimiting("phone-upload")]
public sealed class PublicPhoneUploadsController : ControllerBase
{
    /// <summary>A request is at most the largest file a kiosk may take, plus the form around it.</summary>
    private const long MaxRequestBytes = 200L * 1024 * 1024;

    private readonly ISender _sender;

    public PublicPhoneUploadsController(ISender sender) => _sender = sender;

    [HttpGet]
    public async Task<ActionResult<PhoneUploadView>> Get(string token, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await _sender.Send(new GetPublicPhoneUploadQuery(token), cancellationToken));
    }

    /// <summary>One file, as multipart form data (<c>file</c>).</summary>
    [HttpPost("files")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<ActionResult<PhoneUploadFileView>> Add(string token, IFormFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        await using var content = file.OpenReadStream();
        return Ok(await _sender.Send(new AddPhoneUploadFileCommand(token, file.FileName, content, file.Length), cancellationToken));
    }

    [HttpDelete("files/{fileId:guid}")]
    public async Task<IActionResult> Remove(string token, Guid fileId, CancellationToken cancellationToken)
    {
        await _sender.Send(new RemovePhoneUploadFileCommand(token, fileId), cancellationToken);
        return NoContent();
    }

    /// <summary>"Çapa göndər": the files go to the kiosk's screen and the link stops working.</summary>
    [HttpPost("send")]
    public async Task<IActionResult> Send(string token, CancellationToken cancellationToken)
    {
        await _sender.Send(new SendPhoneUploadCommand(token), cancellationToken);
        return NoContent();
    }
}
