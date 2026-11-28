using MediatR;

using NeoPrint.Domain.Kiosks;

namespace NeoPrint.Application.Devices;

/// <summary>
/// Everything a kiosk needs to run, fetched after activation
/// (plan sections 2.2, 7.11, 6).
/// </summary>
/// <remarks>
/// The kiosk holds no configuration of its own: it is a universal build, so
/// everything that makes it this kiosk comes from here (plan section 7.11).
/// No backend secret is included - the admin PIN travels as a PBKDF2 hash the
/// kiosk compares against, and nothing else here is sensitive.
/// </remarks>
/// <param name="CacheTtlHours">
/// How long this configuration may be acted on if the backend becomes
/// unreachable. Past it the kiosk stops taking orders
/// (<c>Kiosk.ConfigCacheTtlHours</c>, plan section 7.3).
/// </param>
public sealed record KioskConfigResponse(
    Guid KioskId,
    string Code,
    string Name,
    KioskStatus Status,
    string DefaultLanguage,
    string? SelectedPrinter,
    PrinterCapabilitiesDto EffectiveCapabilities,
    IReadOnlyCollection<AvailablePrinterDto> AvailablePrinters,
    string? AdminPinHash,
    int QueueDisplayLimit,
    int MaxFileSizeMb,
    int MaxPages,
    Guid? PricingProfileId,
    IReadOnlyDictionary<string, PaperStockDto> PaperStock,
    IReadOnlyDictionary<string, bool> Features,
    int HeartbeatSeconds,
    int CacheTtlHours,
    DateTime ServerTime,
    KioskPricesDto? Prices = null,
    IReadOnlyList<string>? AllowedFormats = null,
    bool PaperBlockWhenInsufficient = true,
    int IdleResetSeconds = 90,
    int TelemetrySeconds = 30,
    KioskUpdateSettingsDto? Update = null,
    Kiosks.KioskBrandingDto? Branding = null,
    KioskSleepSettingsDto? Sleep = null,
    KioskCameraSettingsDto? Camera = null,
    int MaxFilesAtOnce = Kiosks.PhoneUploadSettings.DefaultMaxFiles);

/// <summary>
/// The kiosk's night sleep (T-448): it never sleeps while it works - only
/// inside <paramref name="Window"/>, after <paramref name="AfterIdleMinutes"/>
/// with no customer and nothing at the printer - and it wakes itself at the
/// window's end.
/// </summary>
/// <param name="Window">The night, the kiosk's local time ("23:00-06:00").</param>
public sealed record KioskSleepSettingsDto(bool Enabled, string Window, int AfterIdleMinutes);

/// <summary>
/// The kiosk camera (T-482): sent only to a kiosk the <c>kiosk_camera</c>
/// flag is on for - no camera section means "do not record".
/// </summary>
/// <param name="Mode"><c>Activity</c> (only while somebody is at the kiosk, a minute either side) or <c>Continuous</c>.</param>
/// <param name="RetentionDays">How long recordings stay on the kiosk's disk (<c>Camera.RetentionDays</c>, 1-31).</param>
/// <param name="MaxDiskGb">The most disk they may take; the oldest go first.</param>
/// <param name="Resolution"><c>640x480</c>, <c>1280x720</c> or <c>1920x1080</c>.</param>
/// <param name="KeyId">The backend's camera key, named in every sealed segment.</param>
/// <param name="PublicKey">Its public half, X.509 SubjectPublicKeyInfo (DER), base64: the kiosk can seal, never open.</param>
/// <param name="Quality"><c>Low</c>, <c>Medium</c> or <c>High</c> (T-486).</param>
/// <param name="Archive">Send each sealed minute to the backend too, for its file server (T-485).</param>
public sealed record KioskCameraSettingsDto(
    string Mode,
    int RetentionDays,
    int MaxDiskGb,
    string Resolution,
    int Fps,
    string KeyId,
    string PublicKey,
    string Quality = "Medium",
    bool Archive = false);

/// <summary>
/// When and how the kiosk updates itself (plan section 7.12, T-321;
/// docs/KIOSK_UPDATES.md).
/// </summary>
/// <param name="Window">The hours updates may be applied in, the kiosk's local time ("02:00-05:00").</param>
/// <param name="MaxIdleWaitMinutes">How long a moment with no customer is waited for before new customers are turned away.</param>
/// <param name="MaxLogUploadMb">The largest compressed log upload the backend takes.</param>
public sealed record KioskUpdateSettingsDto(
    string Window,
    int CheckIntervalMinutes,
    int HealthTimeoutMinutes,
    int KeepVersions,
    int MaxIdleWaitMinutes,
    int MaxLogUploadMb);

/// <summary>
/// The rates of the kiosk's pricing profile, so the options screen shows a
/// live price - also while the backend is out of reach. The server prices the
/// order again when it is placed; this is only the quote.
/// </summary>
public sealed record KioskPricesDto(
    string ProfileName,
    decimal BwPerSide,
    decimal ColorPerSide,
    IReadOnlyDictionary<string, decimal> PaperMultipliers,
    decimal MinOrder,
    IReadOnlyList<KioskPriceTierDto> Tiers,
    string Currency,
    NeoPrint.Pricing.TierMode TierMode = NeoPrint.Pricing.TierMode.WholeOrder,
    decimal CampaignPercent = 0m,
    string? CampaignName = null)
{
    /// <summary>The rates a kiosk charges now, the running campaign already on them (T-436).</summary>
    public static KioskPricesDto From(string profileName, NeoPrint.Pricing.PriceTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        return new(
            profileName,
            table.BwPerSide,
            table.ColorPerSide,
            table.PaperMultipliers,
            table.MinOrder,
            [.. table.Tiers.Select(tier => new KioskPriceTierDto(tier.MinSides, tier.DiscountPercent, tier.BwPerSide, tier.ColorPerSide))],
            table.Currency,
            table.TierMode,
            table.CampaignPercent,
            table.CampaignName);
    }
}

/// <param name="BwPerSide">Set, with <paramref name="ColorPerSide"/>, on a tier that names its prices (T-436).</param>
public sealed record KioskPriceTierDto(int MinSides, decimal DiscountPercent, decimal? BwPerSide = null, decimal? ColorPerSide = null);

public sealed record PrinterCapabilitiesDto(bool Color, bool Duplex, bool A3);

public sealed record AvailablePrinterDto(
    string Name, string? DriverName, bool IsOnline, PrinterCapabilitiesDto DetectedCapabilities);

public sealed record PaperStockDto(int Capacity, int Current);

/// <summary>The configuration of the kiosk the calling device is bound to.</summary>
public sealed record GetKioskConfigQuery(Guid DeviceId) : IRequest<KioskConfigResponse?>;

/// <summary>
/// A kiosk reporting that it is alive (plan sections 7.9, 6).
/// </summary>
/// <remarks>
/// Also the moment a kiosk comes back: a kiosk marked Offline because its
/// heartbeat stopped returns to service on the next one, without an operator
/// having to do anything.
/// </remarks>
/// <param name="SafeMode">The UI started in safe mode after a crash loop (plan section 7.12).</param>
/// <param name="ProvisioningVersion">The provisioning scripts' version, once the agent reports it (T-317).</param>
/// <param name="SleepingUntil">Set on the last heartbeat before the night's sleep: when the kiosk wakes itself (T-448).</param>
public sealed record KioskHeartbeatCommand(
    Guid DeviceId,
    string? AppVersion,
    string? AgentVersion,
    bool PrinterOnline,
    string? Ip,
    bool SafeMode = false,
    string? PrinterProblem = null,
    string? ProvisioningVersion = null,
    DateTime? SleepingUntil = null) : IRequest<KioskHeartbeatResult>;

/// <param name="NextInSeconds">
/// When to send the next one, so the interval can be changed from the panel
/// without redeploying the kiosk.
/// </param>
/// <param name="ConfigurationChangedAt">
/// When the kiosk's configuration last changed, so a kiosk can tell it should
/// fetch the configuration again without polling the whole thing.
/// </param>
public sealed record KioskHeartbeatResult(
    KioskStatus Status,
    int NextInSeconds,
    DateTime ConfigurationChangedAt,
    DateTime ServerTime);
