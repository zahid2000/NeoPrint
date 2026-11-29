using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Logging;

using NeoPrint.Kiosk.Platform.Abstractions;
using NeoPrint.Pricing;

namespace NeoPrint.Kiosk.Core;

// ---------------------------------------------------------------------------
// Wire contracts
// ---------------------------------------------------------------------------

/// <param name="DeviceId">Identifier the backend assigned.</param>
/// <param name="Activated">True when an enrollment token activated it at once.</param>
/// <param name="PairingCode">The code to show, when there is one.</param>
/// <param name="PairingCodeExpiresAt">When that code stops working.</param>
/// <param name="KioskId">Set once activated.</param>
/// <param name="KioskCode">Set once activated.</param>
public sealed record DeviceRegistrationResponse(
    Guid DeviceId,
    bool Activated,
    string? PairingCode,
    DateTime? PairingCodeExpiresAt,
    Guid? KioskId,
    string? KioskCode);

public sealed record DeviceChallengeResponse(string Nonce, DateTime ExpiresAt);

/// <param name="TokenType"><c>kiosk</c> once activated, <c>provisioning</c> before that.</param>
public sealed record DeviceTokenResponse(
    string AccessToken, DateTime ExpiresAt, string TokenType, Guid? KioskId, string? KioskCode);

public sealed record PairingCodeResponse(string PairingCode, DateTime ExpiresAt);

/// <summary>
/// What <c>GET api/devices/me</c> answers: where this device stands.
/// </summary>
/// <param name="HasValidPairingCode">
/// Whether the code the screen is showing is still the one the backend accepts.
/// The code itself is not returned - only its hash is stored - so the screen
/// keeps the one it was given and asks for a new one when this goes false.
/// </param>
public sealed record DeviceStateResponse(
    Guid DeviceId,
    string Status,
    Guid? KioskId,
    string? KioskCode,
    bool HasValidPairingCode,
    DateTime? PairingCodeExpiresAt);

/// <summary>
/// The kiosk's own configuration, as the backend sends it
/// (plan sections 7.11, 2.2).
/// </summary>
/// <remarks>
/// Cached locally so the kiosk can keep working while the backend is
/// unreachable, for as long as <see cref="CacheTtlHours"/> allows
/// (plan section 7.3). No backend secret is in it - the admin PIN arrives as a
/// PBKDF2 hash the kiosk compares against.
/// </remarks>
public sealed record KioskConfiguration(
    Guid KioskId,
    string Code,
    string Name,
    string Status,
    string DefaultLanguage,
    string? SelectedPrinter,
    PrinterCapabilityFlags EffectiveCapabilities,
    IReadOnlyCollection<ConfiguredPrinter> AvailablePrinters,
    string? AdminPinHash,
    int QueueDisplayLimit,
    int MaxFileSizeMb,
    int MaxPages,
    Guid? PricingProfileId,
    IReadOnlyDictionary<string, PaperStockLevel> PaperStock,
    IReadOnlyDictionary<string, bool> Features,
    int HeartbeatSeconds,
    int CacheTtlHours,
    DateTime ServerTime,
    KioskPrices? Prices = null,
    IReadOnlyList<string>? AllowedFormats = null,
    bool PaperBlockWhenInsufficient = true,
    int IdleResetSeconds = 90,
    int TelemetrySeconds = 30,
    KioskUpdateSettings? Update = null,
    KioskBranding? Branding = null,
    KioskSleepSettings? Sleep = null,
    Camera.KioskCameraSettings? Camera = null)
{
    /// <summary>
    /// Whether a feature flag is on for this kiosk (plan section 2.16, T-160). A key
    /// the backend did not send is on, as the backend treats it: a flag leaves the
    /// catalogue once its feature is permanent.
    /// </summary>
    public bool IsOn(string feature) => Features is null || !Features.TryGetValue(feature, out var on) || on;
}

/// <summary>The feature flags the kiosk acts on (backend <c>MvpFlags</c>).</summary>
public static class KioskFeatures
{
    /// <summary>"Tətbiqlə ödə" on the payment screen.</summary>
    public const string MobilePaymentAtKiosk = "mobile_payment_at_kiosk";

    /// <summary>Typing a promo code on the options screen.</summary>
    public const string PromoCodes = "promo_codes";

    /// <summary>The personal QR: the home screen's "Telefon / QR" card and the scanner reading it (T-502).</summary>
    public const string UserQrPrint = "user_qr_print";

    /// <summary>"Telefondan yüklə": the kiosk's QR for sending files from a phone (T-504).</summary>
    public const string PhoneUpload = "kiosk_phone_upload";
}

/// <summary>The rates of the kiosk's profile: the live quote on the options screen (plan section 7.3, screen 5).</summary>
public sealed record KioskPrices(
    string ProfileName,
    decimal BwPerSide,
    decimal ColorPerSide,
    IReadOnlyDictionary<string, decimal> PaperMultipliers,
    decimal MinOrder,
    IReadOnlyList<KioskPriceTier> Tiers,
    string Currency,
    TierMode TierMode = TierMode.WholeOrder,
    decimal CampaignPercent = 0m,
    string? CampaignName = null)
{
    /// <summary>The rates the shared calculator prices with - the backend's own formula (T-436).</summary>
    public PriceTable ToPriceTable() => new(
        BwPerSide,
        ColorPerSide,
        PaperMultipliers,
        MinOrder,
        [.. Tiers.Select(tier => new PriceTier(tier.MinSides, tier.DiscountPercent, tier.BwPerSide, tier.ColorPerSide))],
        Currency,
        TierMode,
        CampaignPercent,
        CampaignName);
}

/// <param name="BwPerSide">Set, with <paramref name="ColorPerSide"/>, on a tier that names its prices (T-436).</param>
public sealed record KioskPriceTier(int MinSides, decimal DiscountPercent, decimal? BwPerSide = null, decimal? ColorPerSide = null);

public sealed record PrinterCapabilityFlags(bool Color, bool Duplex, bool A3);

public sealed record ConfiguredPrinter(
    string Name, string? DriverName, bool IsOnline, PrinterCapabilityFlags DetectedCapabilities);

public sealed record PaperStockLevel(int Capacity, int Current);

/// <summary>What the backend says back to a heartbeat (plan section 7.9).</summary>
/// <param name="ConfigurationChangedAt">
/// When the configuration last changed. The kiosk refetches when this moves
/// past what it last saw, rather than polling the whole document.
/// </param>
public sealed record KioskHeartbeatResponse(
    string Status,
    int NextInSeconds,
    DateTime ConfigurationChangedAt,
    DateTime ServerTime);

/// <summary>
/// Raised when the backend refuses the device outright, which in practice means
/// it was revoked (plan section 7.11).
/// </summary>
public sealed class DeviceRevokedException : Exception
{
    public DeviceRevokedException(string message)
        : base(message)
    {
    }
}

// ---------------------------------------------------------------------------
// Client
// ---------------------------------------------------------------------------

/// <summary>
/// The kiosk's HTTP client for the backend (plan sections 6, 7.11).
/// </summary>
/// <remarks>
/// Hand-written over <see cref="HttpClient"/>, as plan section 2.0 requires -
/// no Refit or similar. It holds the kiosk token and renews it from the device
/// key when it expires, so nothing above has to think about tokens.
/// </remarks>
public sealed partial class KioskApiClient
{
    /// <summary>
    /// Name of the configured <see cref="HttpClient"/> this client is built on.
    /// </summary>
    /// <remarks>
    /// The client itself is registered as a singleton, because it holds this
    /// installation's identity and its kiosk token, so it cannot be a typed
    /// client: <c>AddHttpClient&lt;T&gt;</c> registers T as transient, and the
    /// enrollment service and the runtime would each get one of their own -
    /// the one that never registered could not authenticate.
    /// </remarks>
    public const string HttpClientName = "neoprint-kiosk";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Renew when less than this is left of the token's life.</summary>
    private static readonly TimeSpan RenewWindow = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;

    /// <summary>The backend's clock, kept from each heartbeat (T-511).</summary>
    public ServerClock Clock { get; } = new();
    private readonly IDeviceKeyStore _keys;
    private readonly ILogger<KioskApiClient> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _accessToken;
    private DateTime _tokenExpiresAt;

    public KioskApiClient(HttpClient http, IDeviceKeyStore keys, ILogger<KioskApiClient> logger)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
        _keys = keys;
        _logger = logger;
    }

    /// <summary>The device this installation is, once registered.</summary>
    public Guid? DeviceId { get; private set; }

    /// <summary>The kiosk this device is bound to, once activated.</summary>
    public Guid? KioskId { get; private set; }

    /// <summary>The kiosk code, shown in the footer.</summary>
    public string? KioskCode { get; private set; }

    /// <summary>Whether the last token the backend issued was a kiosk token.</summary>
    public bool IsActivated { get; private set; }

    /// <summary>
    /// Waits for a request, and turns the HTTP client's own timeout into what
    /// it is: a request that did not get through.
    /// </summary>
    /// <remarks>
    /// <see cref="HttpClient"/> reports its timeout as a
    /// <see cref="TaskCanceledException"/> although nobody cancelled anything.
    /// Left like that, every loop that treats cancellation as "the kiosk is
    /// shutting down" stops for good the first time the backend is slow to
    /// answer - the heartbeat did, on the real stack, and the kiosk sat there
    /// silent until it was restarted. A real cancellation is passed on as it is.
    /// </remarks>
    private static async Task<HttpResponseMessage> Sent(Task<HttpResponseMessage> sending, CancellationToken cancellationToken)
    {
        try
        {
            return await sending.ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The request to the backend timed out.", exception);
        }
    }

    /// <summary>
    /// Registers this installation. Safe to call on every start: the backend
    /// recognises the key and keeps the same device.
    /// </summary>
    public async Task<DeviceRegistrationResponse> RegisterAsync(
        MachineFingerprint fingerprint,
        string platform,
        string? appVersion,
        string? enrollmentToken,
        IReadOnlyCollection<DetectedPrinter> printers,
        CancellationToken cancellationToken = default)
    {
        var response = await Sent(_http.PostAsJsonAsync(
                "api/devices/register",
                new
                {
                    publicKey = _keys.GetOrCreatePublicKey(),
                    fingerprint = new
                    {
                        fingerprint.Hostname,
                        fingerprint.Os,
                        fingerprint.OsVersion,
                        fingerprint.MachineId,
                        fingerprint.MacAddresses,
                        fingerprint.Cpu,
                        fingerprint.RamGb,
                        fingerprint.ScreenResolution,
                    },
                    platform,
                    appVersion,
                    enrollmentToken,
                    printers = printers.Select(printer => new
                    {
                        printer.Name,
                        printer.DriverName,
                        printer.IsOnline,
                        color = printer.SupportsColor,
                        duplex = printer.SupportsDuplex,
                        a3 = printer.SupportsA3,
                    }),
                },
                JsonOptions,
                cancellationToken), cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            // The backend refuses a revoked key; reinstalling generates a new one.
            throw new DeviceRevokedException(
                "Bu cihaz ləğv edilib. Yeni cihaz açarı yaradılacaq.");
        }

        response.EnsureSuccessStatusCode();

        var registration = await response.Content
                               .ReadFromJsonAsync<DeviceRegistrationResponse>(JsonOptions, cancellationToken)
                               .ConfigureAwait(false)
                           ?? throw new InvalidOperationException("The registration response was empty.");

        DeviceId = registration.DeviceId;
        KioskId = registration.KioskId;
        KioskCode = registration.KioskCode;

        return registration;
    }

    /// <summary>
    /// Obtains a token by signing a challenge with the device key.
    /// </summary>
    public async Task<DeviceTokenResponse> AuthenticateAsync(CancellationToken cancellationToken = default)
    {
        if (DeviceId is null)
        {
            throw new InvalidOperationException("The device must be registered before it can authenticate.");
        }

        var challengeResponse = await _http
            .PostAsJsonAsync("api/devices/challenge", new { deviceId = DeviceId }, JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        if (challengeResponse.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            throw new DeviceRevokedException("Cihaz təsdiqlənmədi. Cihaz ləğv edilmiş ola bilər.");
        }

        challengeResponse.EnsureSuccessStatusCode();

        var challenge = await challengeResponse.Content
                            .ReadFromJsonAsync<DeviceChallengeResponse>(JsonOptions, cancellationToken)
                            .ConfigureAwait(false)
                        ?? throw new InvalidOperationException("The challenge response was empty.");

        var tokenResponse = await Sent(_http.PostAsJsonAsync(
                "api/devices/token",
                new
                {
                    deviceId = DeviceId,
                    nonce = challenge.Nonce,
                    signature = _keys.Sign(challenge.Nonce),
                },
                JsonOptions,
                cancellationToken), cancellationToken)
            .ConfigureAwait(false);

        if (tokenResponse.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized)
        {
            throw new DeviceRevokedException("Cihaz təsdiqlənmədi. Cihaz ləğv edilmiş ola bilər.");
        }

        tokenResponse.EnsureSuccessStatusCode();

        var token = await tokenResponse.Content
                        .ReadFromJsonAsync<DeviceTokenResponse>(JsonOptions, cancellationToken)
                        .ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The token response was empty.");

        _accessToken = token.AccessToken;
        _tokenExpiresAt = token.ExpiresAt;

        IsActivated = string.Equals(token.TokenType, "kiosk", StringComparison.Ordinal);
        KioskId = token.KioskId ?? KioskId;
        KioskCode = token.KioskCode ?? KioskCode;

        _logger.LogInformation(
            "The backend issued a {TokenType} token, valid until {ExpiresAt:u}.", token.TokenType, token.ExpiresAt);

        return token;
    }

    /// <summary>
    /// Asks the backend what this device's state is.
    /// </summary>
    /// <remarks>
    /// What the activation screen polls while it waits. A plain read, so it
    /// does not cost a challenge and a token every few seconds: those two share
    /// a ten-per-minute limit with sign-in, and spending it is what stopped the
    /// screen ever showing a pairing code (plan section 7.11).
    /// </remarks>
    public async Task<DeviceStateResponse> GetOwnStateAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Get, "api/devices/me", cancellationToken).ConfigureAwait(false);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        ThrowIfRefused(response);

        var state = await response.Content
                        .ReadFromJsonAsync<DeviceStateResponse>(JsonOptions, cancellationToken)
                        .ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The device state response was empty.");

        KioskId = state.KioskId;
        KioskCode = state.KioskCode;

        return state;
    }

    /// <summary>Asks for a fresh pairing code for the activation screen.</summary>
    public async Task<PairingCodeResponse> RenewPairingCodeAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Post, "api/devices/me/pairing-code", cancellationToken).ConfigureAwait(false);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();

        return await response.Content
                   .ReadFromJsonAsync<PairingCodeResponse>(JsonOptions, cancellationToken)
                   .ConfigureAwait(false)
               ?? throw new InvalidOperationException("The pairing code response was empty.");
    }

    /// <summary>Reports the printers this machine can see.</summary>
    public async Task ReportPrintersAsync(
        IReadOnlyCollection<DetectedPrinter> printers, CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Put, "api/devices/me/printers", cancellationToken).ConfigureAwait(false);

        request.Content = JsonContent.Create(
            new
            {
                printers = printers.Select(printer => new
                {
                    printer.Name,
                    printer.DriverName,
                    printer.IsOnline,
                    color = printer.SupportsColor,
                    duplex = printer.SupportsDuplex,
                    a3 = printer.SupportsA3,
                }),
            },
            options: JsonOptions);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Fetches this kiosk's own configuration (plan section 7.11).
    /// </summary>
    /// <remarks>
    /// Everything that makes this installation a particular kiosk comes from
    /// here: the build itself is universal and carries none of it.
    /// </remarks>
    public async Task<KioskConfiguration> GetConfigurationAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Get, "api/kiosks/me/config", cancellationToken).ConfigureAwait(false);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        ThrowIfRefused(response);

        return await response.Content
                   .ReadFromJsonAsync<KioskConfiguration>(JsonOptions, cancellationToken)
                   .ConfigureAwait(false)
               ?? throw new InvalidOperationException("The configuration response was empty.");
    }

    /// <summary>
    /// The welcome screen's picture (T-387): this kiosk's own, else the
    /// default's. Null when neither is set.
    /// </summary>
    public async Task<byte[]?> GetBrandingImageAsync(CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Get, "api/kiosks/me/branding/image", cancellationToken).ConfigureAwait(false);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        ThrowIfRefused(response);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports that this kiosk is alive (plan section 7.9).
    /// </summary>
    /// <returns>
    /// What the backend says back, including when to send the next one and
    /// whether the configuration has changed since it was fetched.
    /// </returns>
    public async Task<KioskHeartbeatResponse> SendHeartbeatAsync(
        string? appVersion,
        string? agentVersion,
        bool printerOnline,
        CancellationToken cancellationToken = default,
        bool safeMode = false,
        string? printerProblem = null,
        string? provisioningVersion = null,
        DateTime? sleepingUntil = null)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Post, "api/kiosks/heartbeat", cancellationToken).ConfigureAwait(false);

        // sleepingUntil: the night's sleep (T-448) - set on the beats before it, when the kiosk wakes.
        request.Content = JsonContent.Create(
            new { appVersion, agentVersion, printerOnline, safeMode, printerProblem, provisioningVersion, sleepingUntil }, options: JsonOptions);

        var sentAt = DateTime.UtcNow;
        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);
        var receivedAt = DateTime.UtcNow;

        ThrowIfRefused(response);

        var beat = await response.Content
                   .ReadFromJsonAsync<KioskHeartbeatResponse>(JsonOptions, cancellationToken)
                   .ConfigureAwait(false)
               ?? throw new InvalidOperationException("The heartbeat response was empty.");

        // Countdowns to the backend's moments run on its clock (T-511).
        Clock.Observe(beat.ServerTime, sentAt, receivedAt);
        return beat;
    }

    /// <summary>Reports the kiosk's current state (plan section 7.9).</summary>
    public async Task SendTelemetryAsync(TelemetryReport report, CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Post, "api/kiosks/me/telemetry", cancellationToken).ConfigureAwait(false);

        request.Content = JsonContent.Create(report, options: JsonOptions);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        ThrowIfRefused(response);
    }

    /// <summary>Reports what the kiosk's printers say about themselves (plan section 7.10).</summary>
    public async Task SendPrinterTelemetryAsync(IReadOnlyList<PrinterDetails> printers, CancellationToken cancellationToken = default)
    {
        using var request = await CreateAuthenticatedRequestAsync(
            HttpMethod.Post, "api/kiosks/me/printers/telemetry", cancellationToken).ConfigureAwait(false);

        request.Content = JsonContent.Create(new { printers }, options: JsonOptions);

        using var response = await Sent(_http.SendAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);

        ThrowIfRefused(response);
    }

    /// <summary>
    /// Forgets everything that identifies this installation: its token, its
    /// device id and the kiosk it was bound to.
    /// </summary>
    public void ClearIdentity()
    {
        _accessToken = null;
        _tokenExpiresAt = default;
        IsActivated = false;

        // The device id goes too, not just the token. It is what tells the
        // enrollment service that this installation is already known: left
        // behind after a revocation, the next pass asks about a device the
        // backend has thrown away, gets refused, and asks again for ever -
        // the screen says Activation and never shows a code (plan section 7.11).
        DeviceId = null;
        KioskId = null;
        KioskCode = null;
    }

    /// <summary>
    /// Builds a request carrying a valid token, renewing it first if it is
    /// close to expiring.
    /// </summary>
    private async Task<HttpRequestMessage> CreateAuthenticatedRequestAsync(
        HttpMethod method, string path, CancellationToken cancellationToken)
    {
        await EnsureTokenAsync(cancellationToken).ConfigureAwait(false);

        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        return request;
    }

    /// <summary>
    /// Turns a refusal into <see cref="DeviceRevokedException"/>, and anything
    /// else that went wrong into the usual exception.
    /// </summary>
    /// <remarks>
    /// The device policy checks on every request that the device is still
    /// active, so a 403 is how "Detach device" reaches the kiosk; a kiosk
    /// endpoint answers 403 as well when the device is not bound to a kiosk at
    /// all. Either way there is nothing left to serve and the screen belongs
    /// back at Activation.
    ///
    /// Told apart from an unreachable backend deliberately: treated as a lost
    /// link, a detached kiosk sits on the Degraded screen with the old kiosk
    /// code still in its footer and never returns to Activation
    /// (plan section 7.11).
    /// </remarks>
    /// <exception cref="DeviceRevokedException">The backend refused the device.</exception>
    private static void ThrowIfRefused(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new DeviceRevokedException(
                "Bu cihaz ləğv edilib. Yeni cihaz açarı yaradılacaq.");
        }

        response.EnsureSuccessStatusCode();
    }

    private async Task EnsureTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null && DateTime.UtcNow < _tokenExpiresAt - RenewWindow)
        {
            return;
        }

        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_accessToken is null || DateTime.UtcNow >= _tokenExpiresAt - RenewWindow)
            {
                await AuthenticateAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _tokenLock.Release();
        }
    }
}
