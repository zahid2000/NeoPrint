using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NeoPrint.Api.PublicPages;

/// <summary>
/// The page the kiosk's QR opens (T-504, docs/DESIGN_SYSTEM.md §5.7):
/// <c>upload.{host}/u/{key}</c>. A shell and its script; everything it shows
/// comes from <c>/api/phone-uploads/{key}</c>, so the key is not looked up
/// here and an unknown one learns nothing more than from the API.
/// The document scan (T-505) is its own script with OpenCV.js, both loaded
/// only when the scan is opened; the scan is offered only when OpenCV.js is
/// on this server (the image puts it in <c>vendor/</c>).
/// </summary>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class PublicPhoneUploadPageController : ControllerBase
{
    /// <summary>The OpenCV.js build the image carries (backend/Dockerfile, <c>OPENCV_JS_VERSION</c>).</summary>
    public const string OpenCvFileName = "opencv-4.10.0.js";

    private static readonly Lazy<string> Script = new(() => Resource("phone-upload.js"));

    private static readonly Lazy<string> ScanScript = new(() => Resource("phone-scan.js"));

    private static readonly Lazy<string?> OpenCvPath = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "vendor", OpenCvFileName);
        return System.IO.File.Exists(path) ? path : null;
    });

    private static string Resource(string name)
    {
        using var stream = typeof(PublicPhoneUploadPageController).Assembly.GetManifestResourceStream("NeoPrint.Api.PublicPages." + name)
                           ?? throw new InvalidOperationException($"{name} is not in the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [HttpGet("/u/{token}")]
    public ContentResult Page(string token)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Frame-Options"] = "DENY";
        // The camera for this page itself only, nothing else of the phone's.
        Response.Headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
        var shell = OpenCvPath.Value is null
            ? Shell
            : Shell.Replace("<body>", $"<body data-scan=\"/u/assets/{OpenCvFileName}\">", StringComparison.Ordinal);
        return new ContentResult { ContentType = "text/html; charset=utf-8", Content = shell };
    }

    [HttpGet("/u/assets/phone-upload.js")]
    public ContentResult ScriptFile()
    {
        Response.Headers.CacheControl = "no-cache";
        return new ContentResult { ContentType = "text/javascript; charset=utf-8", Content = Script.Value };
    }

    [HttpGet("/u/assets/phone-scan.js")]
    public ContentResult ScanScriptFile()
    {
        Response.Headers.CacheControl = "no-cache";
        return new ContentResult { ContentType = "text/javascript; charset=utf-8", Content = ScanScript.Value };
    }

    /// <summary>OpenCV.js, 10 MB: its name carries its version, so the phone keeps it.</summary>
    [HttpGet("/u/assets/" + OpenCvFileName)]
    public IActionResult OpenCv()
    {
        if (OpenCvPath.Value is not { } path)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return PhysicalFile(path, "text/javascript; charset=utf-8");
    }

    private static readonly string Shell = $$"""
        <!doctype html>
        <html lang="az">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex">
        <title>NeoPrint</title>
        <style>
        {{PublicPageTokens.Css}}
        * { box-sizing: border-box; }
        body { margin: 0; background: var(--neutral-50); color: var(--neutral-900); font: var(--font-body)/1.5 system-ui, "Segoe UI", Roboto, sans-serif; }
        main { max-width: var(--page-width); margin: 0 auto; padding: var(--space-16) var(--space-16) calc(var(--touch) * 3); }
        .brand { color: var(--brand-600); font-weight: 600; font-size: var(--font-h2); margin: var(--space-8) 0; }
        h1 { font-size: var(--font-display); line-height: 1.2; margin: 0 0 var(--space-8); }
        .muted { color: var(--neutral-600); font-size: var(--font-small); margin: 0 0 var(--space-16); }
        .card { background: var(--neutral-0); border: var(--border) solid var(--neutral-200); border-radius: var(--radius-md); padding: var(--space-16); }
        .status { border-left: var(--accent-line) solid var(--success-500); }
        .status--danger { border-left-color: var(--danger-500); }
        .status h2 { font-size: var(--font-h2); margin: 0 0 var(--space-8); }
        button { font: inherit; font-weight: 600; min-height: var(--touch); border-radius: var(--radius-sm); cursor: pointer; }
        button:focus-visible { outline: var(--focus-width) solid var(--focus-ring); outline-offset: var(--focus-width); }
        .secondary { width: 100%; background: var(--neutral-0); color: var(--brand-600); border: var(--focus-width) solid var(--brand-500); }
        .secondary:disabled { color: var(--neutral-600); border-color: var(--neutral-200); }
        .limits { color: var(--neutral-600); font-size: var(--font-caption); margin: var(--space-8) 0 var(--space-16); text-align: center; }
        ul { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--space-8); }
        .empty { color: var(--neutral-600); text-align: center; padding: var(--space-24) 0; }
        .file { display: flex; align-items: center; gap: var(--space-12); background: var(--neutral-0); border: var(--border) solid var(--neutral-200); border-radius: var(--radius-md); padding: var(--space-12); }
        .file__icon { flex: none; width: var(--space-32); height: var(--space-32); border-radius: var(--radius-sm); display: grid; place-items: center; background: var(--info-bg); color: var(--info-500); font-weight: 600; }
        .file--done .file__icon { background: var(--success-bg); color: var(--success-500); }
        .file--error .file__icon { background: var(--danger-bg); color: var(--danger-500); }
        .file__text { flex: 1; min-width: 0; }
        .file__name { margin: 0; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .file__detail { margin: 0; font-size: var(--font-small); color: var(--neutral-600); }
        .file--error .file__detail { color: var(--danger-500); }
        progress { width: 100%; height: var(--space-8); accent-color: var(--brand-500); }
        .file__remove { flex: none; width: var(--touch); background: transparent; border: 0; color: var(--neutral-600); }
        .bar { position: fixed; left: 0; right: 0; bottom: 0; background: var(--neutral-0); border-top: var(--border) solid var(--neutral-200); padding: var(--space-12) var(--space-16); }
        .bar__inner { max-width: var(--page-width); margin: 0 auto; }
        .primary { width: 100%; border: 0; background: var(--brand-500); color: var(--neutral-0); }
        .primary:disabled { background: var(--neutral-200); color: var(--neutral-600); }
        .why { min-height: var(--font-small); margin: var(--space-4) 0 0; font-size: var(--font-small); color: var(--neutral-600); text-align: center; }
        input[type=file] { display: none; }
        .adds { display: grid; gap: var(--space-8); }
        .adds button[hidden] { display: none; }
        /* The scan (T-505, §5.7): over the whole page, the camera on a dark ground. */
        body.scanning { overflow: hidden; }
        body.scanning main { visibility: hidden; }
        .scan { position: fixed; inset: 0; z-index: 10; display: flex; flex-direction: column; background: var(--neutral-900); color: var(--neutral-0); }
        .scan__top { display: flex; align-items: center; gap: var(--space-12); padding: var(--space-8) var(--space-16); }
        .scan__status { flex: 1; margin: 0; font-size: var(--font-small); font-weight: 600; }
        .scan__status--success { color: var(--success-bg); }
        .scan__status--warning { color: var(--warning-bg); }
        .scan__status--danger { color: var(--danger-bg); }
        .scan__close { flex: none; width: var(--touch); background: transparent; border: 0; color: var(--neutral-0); font-size: var(--font-h2); }
        .scan__stage, .scan__edit-stage { position: relative; flex: 1; min-height: 0; overflow: hidden; }
        .scan__video, .scan__outline, .scan__shot { position: absolute; inset: 0; width: 100%; height: 100%; }
        .scan__video { object-fit: contain; }
        .scan__bottom { padding: var(--space-8) var(--space-16) var(--space-16); }
        .scan__thumbs { display: flex; gap: var(--space-8); overflow-x: auto; list-style: none; margin: 0 0 var(--space-8); padding: var(--space-8) 0 0; min-height: var(--touch); }
        .scan__thumb { position: relative; flex: none; }
        .scan__thumb img { display: block; height: var(--touch); border-radius: var(--radius-sm); border: var(--border) solid var(--neutral-600); }
        .scan__thumb-remove { position: absolute; top: calc(var(--space-8) * -1); right: calc(var(--space-8) * -1); min-height: var(--space-24); width: var(--space-24); padding: 0; border: 0; border-radius: 50%; background: var(--neutral-800); color: var(--neutral-0); font-size: var(--font-caption); }
        .scan__actions { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: var(--space-12); }
        .scan .secondary { width: auto; background: transparent; color: var(--neutral-0); border-color: var(--neutral-0); }
        .scan__finish { grid-column: 1; }
        .scan__finish:disabled { visibility: hidden; }
        .scan__shoot { grid-column: 2; width: calc(var(--touch) * 1.5); height: calc(var(--touch) * 1.5); border-radius: 50%; border: var(--accent-line) solid var(--neutral-0); background: var(--brand-500); padding: 0; }
        .scan__shoot:disabled { background: var(--neutral-600); }
        .scan__edit { position: absolute; left: 0; right: 0; bottom: 0; top: calc(var(--touch) + var(--space-16)); display: flex; flex-direction: column; background: var(--neutral-900); }
        .scan__edit[hidden] { display: none; }
        .scan__edit-bar { display: grid; grid-template-columns: 1fr 1fr; gap: var(--space-12); padding: var(--space-12) var(--space-16) var(--space-16); }
        .scan__handle { position: absolute; width: var(--touch); height: var(--touch); min-height: 0; margin: calc(var(--touch) / -2) 0 0 calc(var(--touch) / -2); padding: 0; border-radius: 50%; border: var(--accent-line) solid var(--brand-500); background: transparent; touch-action: none; }
        .scan__handle::after { content: ""; position: absolute; inset: calc(var(--touch) / 2 - var(--space-8)); border-radius: 50%; background: var(--neutral-0); }
        </style>
        </head>
        <body><main>
        <p class="brand">NeoPrint</p>
        <h1 id="title"></h1>
        <p id="loading" class="muted"></p>
        <section id="open" hidden>
          <p id="left" class="muted" aria-live="polite"></p>
          <div class="adds">
            <button id="add" type="button" class="secondary"><span aria-hidden="true">📄</span> <span id="add-label"></span></button>
            <button id="scan" type="button" class="secondary" hidden><span aria-hidden="true">📷</span> <span id="scan-label"></span></button>
          </div>
          <input id="file" type="file" multiple>
          <p id="limits" class="limits"></p>
          <ul id="files" aria-live="polite"></ul>
          <div class="bar"><div class="bar__inner">
            <button id="send" type="button" class="primary" disabled></button>
            <p id="send-why" class="why" aria-live="polite"></p>
          </div></div>
        </section>
        <section id="done" class="card status" hidden>
          <h2><span aria-hidden="true">✓</span> <span id="done-title"></span></h2>
          <p id="done-text"></p>
        </section>
        <section id="gone" class="card status status--danger" hidden>
          <h2><span aria-hidden="true">!</span> <span id="gone-title"></span></h2>
          <p id="gone-text"></p>
        </section>
        </main>
        <script src="/u/assets/phone-upload.js"></script>
        </body>
        </html>
        """;
}
