namespace NeoPrint.Kiosk.Core;

/// <summary>
/// The backend's time as the kiosk best knows it (T-511).
/// </summary>
/// <remarks>
/// A countdown to a moment the backend set (a QR link's end, a payment's) is
/// worked out against the backend's clock: a kiosk whose own clock is a second
/// behind showed "15:01" for a fifteen-minute link. Every heartbeat carries
/// the backend's time, and the kiosk keeps how far its own clock is from it.
/// </remarks>
public sealed class ServerClock
{
    /// <summary>A reply slower than this says too little about when it was written.</summary>
    public static readonly TimeSpan MaxRoundTrip = TimeSpan.FromSeconds(5);

    private long _offsetTicks;

    /// <summary>How far the backend's clock is ahead of the kiosk's.</summary>
    public TimeSpan Offset => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    /// <summary>The backend's time now.</summary>
    public DateTime UtcNow => DateTime.UtcNow + Offset;

    /// <summary>
    /// A reply asked for at <paramref name="sentAt"/> and read at
    /// <paramref name="receivedAt"/> (the kiosk's clock) said
    /// <paramref name="serverTime"/>: written, as best known, half-way between.
    /// </summary>
    public void Observe(DateTime serverTime, DateTime sentAt, DateTime receivedAt)
    {
        var roundTrip = receivedAt - sentAt;
        if (serverTime == default || roundTrip < TimeSpan.Zero || roundTrip > MaxRoundTrip)
        {
            return;
        }

        var offset = serverTime.ToUniversalTime() - (sentAt + (roundTrip / 2));
        Interlocked.Exchange(ref _offsetTicks, offset.Ticks);
    }
}
