using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using NeoPrint.Kiosk.Core;
using NeoPrint.Kiosk.Core.Camera;
using NeoPrint.Kiosk.Core.Updates;

namespace NeoPrint.Kiosk.Agent;

/// <summary>
/// Installs the camera's FFmpeg on a kiosk set up without it (T-496, T-499):
/// the kiosk application asks (<see cref="FfmpegSetup.WantedFile"/>), the
/// agent downloads the pinned build, checks it and unpacks it. Nobody has to
/// go to the kiosk. Windows: as LocalSystem into Program Files. Linux: the
/// static build into the agent's own data folder - no root, no apt; a kiosk
/// whose provisioning has apt's FFmpeg never asks.
/// </summary>
/// <remarks>
/// The one thing the agent fetches from outside the backend: a public file
/// whose address, size and SHA-256 are compiled into this signed build.
/// </remarks>
public sealed class FfmpegInstallerService : BackgroundService
{
    public static readonly TimeSpan Poll = TimeSpan.FromMinutes(1);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    private readonly FfmpegInstaller _installer;
    private readonly ILogger<FfmpegInstallerService> _logger;

    public FfmpegInstallerService(UpdatePaths paths, IClock clock, ILogger<FfmpegInstallerService> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);

        // Windows: ProgramData\NeoPrint\camera, the kiosk application's camera
        // directory. Linux: the updates folder both accounts write.
        var data = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(paths.UpdatesRoot)) ?? paths.UpdatesRoot;
        _installer = OperatingSystem.IsWindows()
            ? new FfmpegInstaller(paths.InstallRoot, Path.Combine(data, "camera"), FfmpegPin.Windows, DownloadAsync, clock, logger)
            : new FfmpegInstaller(paths.AgentRoot, paths.UpdatesRoot, FfmpegPin.Linux, DownloadAsync, clock, logger);
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _installer.StepAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The FFmpeg installer stumbled; it looks again shortly.");
            }

            try
            {
                await Task.Delay(Poll, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static async Task DownloadAsync(Uri address, Stream target, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await body.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
    }
}
