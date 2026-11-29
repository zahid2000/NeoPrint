using System.Net;

using Microsoft.Extensions.Logging;

namespace NeoPrint.Kiosk.Core.Camera;

/// <summary>A span of recorded minutes the panel asked for (<c>GET kiosks/me/camera/requests</c>).</summary>
public sealed record CameraFootageRequest(Guid Id, DateTime From, DateTime To);

/// <summary>
/// Sends the recorded minutes the panel asks for (T-483): asked over the
/// hub, and looked for now and then - a kiosk offline when asked answers
/// when it is back. Only minutes of the span asked for, sealed as they are.
/// </summary>
public sealed class CameraFootageSender
{
    public static readonly TimeSpan Poll = TimeSpan.FromMinutes(2);

    private readonly CameraVault _vault;
    private readonly Func<CancellationToken, Task<IReadOnlyList<CameraFootageRequest>>> _requests;
    private readonly Func<Guid, SealedSegment, CancellationToken, Task> _send;
    private readonly Func<Guid, int, CancellationToken, Task> _complete;
    private readonly ILogger _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CameraFootageSender(
        CameraVault vault,
        Func<CancellationToken, Task<IReadOnlyList<CameraFootageRequest>>> requests,
        Func<Guid, SealedSegment, CancellationToken, Task> send,
        Func<Guid, int, CancellationToken, Task> complete,
        ILogger logger,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _vault = vault;
        _requests = requests;
        _send = send;
        _complete = complete;
        _logger = logger;
        _delay = delay ?? Task.Delay;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await StepAsync(cancellationToken).ConfigureAwait(false);
            await _delay(Poll, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Answers every open request; one round at a time.</summary>
    /// <returns>How many minutes were sent.</returns>
    public async Task<int> StepAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IReadOnlyList<CameraFootageRequest> open;
            try
            {
                open = await _requests(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or KioskApiException
                or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                return 0;
            }

            var total = 0;
            foreach (var request in open)
            {
                var sent = 0;
                var reached = true;

                foreach (var minute in _vault.Between(request.From, request.To))
                {
                    try
                    {
                        await _send(request.Id, minute, cancellationToken).ConfigureAwait(false);
                        sent++;
                    }
                    catch (KioskApiException exception) when (exception.Status == HttpStatusCode.Conflict)
                    {
                        // The backend will not take this one (its time, its form): the others go on.
                        _logger.LogWarning("The backend refused a requested camera minute ({Code}).", exception.Code);
                    }
                    catch (FileNotFoundException)
                    {
                        // Pruned in the meantime.
                    }
                    catch (Exception exception) when (exception is HttpRequestException or KioskApiException
                        or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                    {
                        // Unreachable: the request stays open, and the next round sends it again.
                        reached = false;
                        break;
                    }
                }

                if (!reached)
                {
                    break;
                }

                try
                {
                    await _complete(request.Id, sent, cancellationToken).ConfigureAwait(false);
                    total += sent;
                }
                catch (Exception exception) when (exception is HttpRequestException or KioskApiException
                    or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }

            return total;
        }
        finally
        {
            _gate.Release();
        }
    }
}
