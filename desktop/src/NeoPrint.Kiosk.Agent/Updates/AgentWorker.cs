using System.Diagnostics;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NeoPrint.Kiosk.Agent.Updates;

/// <summary>
/// The agent's update loop (T-321): at start, whatever a power cut left half
/// done is finished or undone; then the UI's requests are taken one at a time.
/// </summary>
public sealed class AgentWorker(UpdateApplier applier, ILogger<AgentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await applier.StartAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The agent could not finish what was left of an update.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await applier.ProcessPendingAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(applier.PollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The agent's update loop failed; trying again.");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// Asks the root-owned helper to install or run the provisioning scripts
/// (<see cref="RootProvisioning"/>): on a provisioned Linux kiosk through its
/// one sudo rule, <c>sudo -n /usr/local/lib/neoprint/neoprint-reprovision</c>.
/// With <c>Agent:ProvisioningHelper</c> empty the agent is the helper itself -
/// the container kiosk, where it runs as root and the scripts only dry-run.
/// </summary>
public sealed class ProvisioningRunner(
    IOptions<AgentOptions> options, NeoPrint.Kiosk.Core.Updates.UpdatePaths paths, ILogger<ProvisioningRunner> logger) : IProvisioningRunner
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(25);

    /// <summary>The names the helper's "staged" takes the package from (desktop/provisioning/linux/neoprint-reprovision).</summary>
    public static readonly string[] StagedNames = ["provisioning-package", "provisioning-manifest.json", "provisioning-manifest.json.sig"];

    public Task<int> InstallAsync(string package, string manifestPath, string signaturePath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ProvisioningHelper))
        {
            return RunAsync(["install", package, manifestPath, signaturePath], cancellationToken);
        }

        // The sudo rule is an exact command (T-500): the package goes where the
        // helper's "staged" looks - the agent's own folder, root reads it and
        // checks the signature itself.
        Directory.CreateDirectory(paths.Incoming);
        string[] sources = [package, manifestPath, signaturePath];
        for (var i = 0; i < sources.Length; i++)
        {
            File.Copy(sources[i], Path.Combine(paths.Incoming, StagedNames[i]), overwrite: true);
        }

        return RunAsync(["staged"], cancellationToken);
    }

    public Task<int> ReapplyAsync(CancellationToken cancellationToken) => RunAsync(["reapply"], cancellationToken);

    private async Task<int> RunAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var scriptArgs = options.Value.ProvisioningScriptArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (string.IsNullOrWhiteSpace(options.Value.ProvisioningHelper))
        {
            var code = await RootProvisioning.RunAsync(["provisioning", .. arguments, .. scriptArgs], paths,
                NeoPrint.Kiosk.Core.Updates.BuildVersion.Of(typeof(ProvisioningRunner).Assembly), cancellationToken).ConfigureAwait(false);
            if (code != 0)
            {
                logger.LogError("The provisioning scripts ended with {Code}; what they said is on the agent's standard error.", code);
            }

            return code;
        }

        var helper = options.Value.ProvisioningHelper.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Limit);

        using var process = Process.Start(new ProcessStartInfo(helper[0], [.. helper[1..], .. arguments])
        {
            UseShellExecute = false,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("The provisioning helper could not be started.");

        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            logger.LogError("The provisioning helper ran longer than {Minutes} minutes and was stopped.", Limit.TotalMinutes);
            return 3;
        }

        if (process.ExitCode != 0)
        {
            var said = (await errors.ConfigureAwait(false)).Trim();
            logger.LogError("The provisioning helper ended with {Code}: {Errors}", process.ExitCode, said);

            // sudo itself said no (T-500): this machine's sudo rules predate the
            // one for systemd-run - only a technician's provision.sh brings it.
            if (said.StartsWith("sudo:", StringComparison.Ordinal))
            {
                return RootProvisioning.NotAllowed;
            }
        }

        return process.ExitCode;
    }
}
