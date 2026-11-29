using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using NeoPrint.Kiosk.Core;
using NeoPrint.Kiosk.Core.Printing;
using NeoPrint.Kiosk.Localization;

namespace NeoPrint.Kiosk.ViewModels;

/// <summary>Which screen the central area is showing (plan section 7.3).</summary>
public enum KioskScreen
{
    /// <summary>Shown while the kiosk works out what it is.</summary>
    Starting = 0,

    /// <summary>Screen 0: not activated yet.</summary>
    Activation = 1,

    /// <summary>Screen 1.</summary>
    Home = 2,

    /// <summary>Screen 14: activated, but no printer selected.</summary>
    NotConfigured = 3,

    /// <summary>
    /// Screen 15: the backend cannot be reached but the cached configuration is
    /// still fresh. Paid work keeps printing; no new payment is taken.
    /// </summary>
    Degraded = 4,

    /// <summary>Screen 16: no connection, or the cache has gone stale.</summary>
    Offline = 5,

    /// <summary>A flash order or the cancel screen: <see cref="PrintFlowViewModel"/> decides which part.</summary>
    Flow = 6,

    /// <summary>Screen 13 (plan section 7.3): the printer stopped; the queue waits.</summary>
    OutOfService = 7,

    /// <summary>
    /// The UI kept crashing (plan section 7.12): "Texniki xidmət", no orders,
    /// until somebody looks at it.
    /// </summary>
    SafeMode = 8,

    /// <summary>The hidden admin menu (plan section 7.12): PIN, then the service actions.</summary>
    Admin = 9,
}

/// <summary>One line in the queue panel (plan section 7.2).</summary>
/// <param name="Position">Place in the queue, from 1.</param>
/// <param name="JobCode">The six-digit code the customer was given.</param>
/// <param name="OwnerInitial">First letter of the owner's name, or empty when anonymous.</param>
/// <param name="Pages">Page count.</param>
/// <param name="IsPrinting">Whether this job is on the printer now.</param>
public sealed record QueueEntry(int Position, string JobCode, string OwnerInitial, int Pages, bool IsPrinting)
{
    /// <summary>"12 səhifə", in the kiosk's language (Localization.Formats).</summary>
    public string PagesText { get; init; } = string.Empty;

    /// <summary>Queued or printing, in words: status is never colour alone (docs/DESIGN_SYSTEM.md).</summary>
    public string StatusText { get; init; } = string.Empty;

    /// <summary>Printed pages the job takes: pages times copies (T-360).</summary>
    public int Sides { get; init; }

    /// <summary>Pages of it already out, while it prints (T-360).</summary>
    public int PrintedSides { get; init; }

    /// <summary>"3 / 7 səhifə" while it prints; empty otherwise.</summary>
    public string ProgressText { get; init; } = string.Empty;

    /// <summary>How far it is, 0 to 100, for the bar.</summary>
    public double ProgressPercent { get; init; }

    /// <summary>"Hazır ≈ 14:32" - an estimate from the printer's pace (T-360).</summary>
    public string FinishText { get; init; } = string.Empty;

    public bool ShowProgress => IsPrinting && Sides > 0;
}

/// <summary>
/// The shell: header, footer and queue panel, with one changing central area
/// (plan section 7.2).
/// </summary>
/// <remarks>
/// The header, the footer and the queue live here rather than on each screen,
/// so the kiosk QR and code stay visible everywhere and a dialog cannot cover
/// them (plan sections 7.2, 2.9).
/// </remarks>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private KioskScreen _screen = KioskScreen.Starting;

    [ObservableProperty]
    private string? _kioskName;

    /// <summary>The backend's <c>user_qr_print</c> for this kiosk (T-502); off until a configuration says.</summary>
    private bool _userQrPrint;

    /// <summary>The backend's <c>kiosk_phone_upload</c> for this kiosk (T-504); off until a configuration says.</summary>
    private bool _phoneUpload;

    [ObservableProperty]
    private string? _kioskCode;

    [ObservableProperty]
    private DateTime _now = DateTime.Now;

    [ObservableProperty]
    private int _queueDisplayLimit = 5;

    /// <summary>
    /// The active printer, as the configuration named it.
    /// </summary>
    /// <remarks>
    /// Kept so that coming back online returns to the right screen: a kiosk
    /// with no printer chosen belongs on screen 14, not the home screen.
    /// </remarks>
    [ObservableProperty]
    private string? _selectedPrinterName;

    /// <summary>The welcome screen's words and picture from the panel (T-387); null keeps the kiosk's own.</summary>
    private KioskBranding? _branding;

    /// <summary>The welcome screen's picture on disk (T-387); null shows the printer drawing.</summary>
    [ObservableProperty]
    private string? _heroImagePath;

    /// <summary>The footer's help line, as the panel set it (T-387); nothing when it did not.</summary>
    public string? Hotline => _branding?.Text("hotline", Language);

    public bool HasHeroImage => HeroImagePath is not null;

    partial void OnHeroImagePathChanged(string? value) => OnPropertyChanged(nameof(HasHeroImage));

    /// <summary>The panel's text for this key in the language on now, else the kiosk's own words.</summary>
    private string Brand(string key) => _branding?.Text(key, Language) ?? T("home." + key);

    public MainWindowViewModel()
    {
        Activation = new ActivationViewModel { Language = Language };
        MarkSelectedLanguage();
    }

    /// <summary>The activation screen, kept alive so its countdown keeps running.</summary>
    public ActivationViewModel Activation { get; }

    /// <summary>The queue, trimmed to the configured display limit.</summary>
    public ObservableCollection<QueueEntry> Queue { get; } = [];

    /// <summary>The languages the header offers.</summary>
    public IReadOnlyList<LanguageOption> Languages { get; } =
    [
        .. Strings.SupportedLanguages.Select(code => new LanguageOption(code, Strings.LanguageNames[code])),
    ];

    /// <summary>
    /// The kiosk QR, shown only in the footer and on every screen
    /// (plan section 2.9).
    /// </summary>
    public string? KioskQr => KioskCode is null ? null : $"neoprint://kiosk/{KioskCode}";

    /// <summary>
    /// Whether the footer shows the kiosk QR. An unactivated kiosk has no code
    /// yet, so the activation screen takes that space instead
    /// (plan section 7.3).
    /// </summary>
    public bool ShowKioskQr => Screen != KioskScreen.Activation && KioskCode is not null;

    public string QueueTitle => T("queue.title");

    public string QueueEmptyText => T("queue.empty");

    public string StartingText => T("app.starting");

    public string NotConfiguredTitle => T("notConfigured.title");

    public string NotConfiguredBody => T("notConfigured.body");

    public string DegradedTitle => T("degraded.title");

    public string DegradedBody => T("degraded.body");

    public string OfflineTitle => T("offline.title");

    public string OfflineBody => T("offline.body");

    public string HomeTitle => T("home.title");

    public string PrintFromUsbText => T("home.printFromUsb");

    public string ScanMyQrText => T("home.scanMyQr");

    public string CancelByCodeText => T("home.cancelByCode");

    // The welcome screen as the design draws it (T-341): a big line, the
    // ways a file comes in as cards, and what the kiosk offers right now.
    public string HeroTitle => Brand("heroTitle");

    public string HeroSubtitle => Brand("heroSubtitle");

    public string UsbCardTitle => Brand("usbTitle");

    public string UsbCardHint => Brand("usbHint");

    public string PhoneCardTitle => Brand("phoneTitle");

    public string PhoneCardHint => Brand("phoneHint");

    public string ReadyText => T("home.ready");

    public string SecureText => T("home.secure");

    /// <summary>"Növbə: 3" - how many orders are ahead, the same count the side panel lists.</summary>
    public string QueueSummaryText => Queue.Count == 0 ? T("home.queueEmpty") : T("home.queue", Queue.Count);

    /// <summary>The flash order and the cancel screen; set once the services are up.</summary>
    [ObservableProperty]
    private PrintFlowViewModel? _flow;

    /// <summary>Whether this kiosk can complete a flash order (payment arrives in step 4).</summary>
    [ObservableProperty]
    private bool _canPrintFromFlash;

    /// <summary>What stopped the printer, as a message key; null while it is fine.</summary>
    [ObservableProperty]
    private string? _printerProblem;

    /// <summary>The hidden admin menu; set once the services are up.</summary>
    [ObservableProperty]
    private AdminMenuViewModel? _admin;

    private readonly List<DateTime> _adminTaps = [];
    private KioskScreen _beforeAdmin;

    /// <summary>
    /// A tap on the logo. Five within three seconds open the admin menu
    /// (plan sections 7.1, 7.12); fewer do nothing a customer could notice.
    /// </summary>
    public void AdminTap(DateTime at)
    {
        _adminTaps.RemoveAll(tap => at - tap > TimeSpan.FromSeconds(3));
        _adminTaps.Add(at);

        if (_adminTaps.Count < 5 || Admin is null || Screen == KioskScreen.Admin)
        {
            return;
        }

        _adminTaps.Clear();
        _beforeAdmin = Screen;
        Admin.Open(IsSafeMode);
        Screen = KioskScreen.Admin;
    }

    /// <summary>The admin menu was closed: back to where the kiosk was.</summary>
    public void CloseAdmin()
    {
        if (Screen == KioskScreen.Admin)
        {
            Screen = IsSafeMode ? KioskScreen.SafeMode : _beforeAdmin;
        }
    }

    /// <summary>Whether this run started in safe mode; no other screen replaces it.</summary>
    public bool IsSafeMode { get; private set; }

    public string SafeModeTitle => T("safeMode.title");

    public string SafeModeBody => T("safeMode.body");

    /// <summary>The kiosk crashed too often: it shows the maintenance screen and takes no orders.</summary>
    public void EnterSafeMode()
    {
        IsSafeMode = true;
        CanPrintFromFlash = false;
        Screen = KioskScreen.SafeMode;
    }

    /// <summary>
    /// Whether an administrator has the kiosk paused (plan section 7.8,
    /// <c>Pause</c>): it takes no new orders and finishes its queue. Comes
    /// with the configuration, so it is still known after a restart.
    /// </summary>
    public bool IsMaintenance { get; private set; }

    /// <summary>Whether the home screen may be offered: no printer problem and no pause.</summary>
    private bool TakesOrders => PrinterProblem is null && !IsMaintenance;

    /// <summary>
    /// Where the kiosk goes when an order ends or is abandoned: the home screen,
    /// or the notice that it takes no orders - a pause that arrived while
    /// somebody was at the kiosk shows up here, when they are done.
    /// </summary>
    public KioskScreen RestingScreen => TakesOrders ? KioskScreen.Home : KioskScreen.OutOfService;

    // ---- Updates (docs/KIOSK_UPDATES.md, T-321; DESIGN_SYSTEM.md "Kiosk: Yenilənir ekranı")

    /// <summary>Waited too long for an idle moment: new customers are turned away; the one here finishes.</summary>
    public bool IsDraining { get; private set; }

    /// <summary>The agent is about to stop this UI for a new version.</summary>
    public bool IsUpdating { get; private set; }

    /// <summary>
    /// The "Yenilənir" screen over the content: while updating, and while
    /// turning customers away once nobody is in the middle of an order.
    /// </summary>
    public bool ShowUpdating => IsUpdating || (IsDraining && Screen is KioskScreen.Home or KioskScreen.OutOfService);

    /// <summary>Whether a customer could start an order now; false while the kiosk turns them away.</summary>
    public bool TurnsCustomersAway => IsDraining || IsUpdating;

    public string UpdatingTitle => T(IsUpdating ? "updating.title" : "updating.drainingTitle");

    public string UpdatingBody => T(IsUpdating ? "updating.body" : "updating.drainingBody");

    public void SetDraining(bool on)
    {
        IsDraining = on;
        UpdatingChanged();
    }

    public void SetUpdating(bool on)
    {
        IsUpdating = on;
        UpdatingChanged();
    }

    /// <summary>
    /// No customer and nothing at the printer (docs/KIOSK_UPDATES.md step 4):
    /// a screen nobody is using, no phone connected, no job on the printer and,
    /// while the printer works, none waiting for it. A paused or out-of-service
    /// kiosk's waiting jobs stay in the spool and go on afterwards.
    /// </summary>
    public bool IsIdleForUpdate => UpdateBlocker is null;

    /// <summary>
    /// Why an update cannot be applied now, as a message key the panel shows
    /// (T-361); null when the kiosk is idle (<see cref="IsIdleForUpdate"/>).
    /// </summary>
    public string? UpdateBlocker
        => Screen switch
        {
            KioskScreen.Home or KioskScreen.OutOfService or KioskScreen.Offline or KioskScreen.Degraded
                or KioskScreen.NotConfigured or KioskScreen.SafeMode => null,
            KioskScreen.Admin => "updates.waiting.admin",
            KioskScreen.Flow => "updates.waiting.customer",
            _ => "updates.waiting.screen",
        }
           ?? (HasConnectedPhones ? "updates.waiting.phone" : null)
           ?? (Queue.Any(entry => entry.IsPrinting) ? "updates.waiting.printing" : null)
           ?? (Queue.Count > 0 && TakesOrders ? "updates.waiting.queue" : null);

    private void UpdatingChanged()
    {
        OnPropertyChanged(nameof(IsDraining));
        OnPropertyChanged(nameof(IsUpdating));
        OnPropertyChanged(nameof(ShowUpdating));
        OnPropertyChanged(nameof(UpdatingTitle));
        OnPropertyChanged(nameof(UpdatingBody));
    }

    /// <summary>
    /// What the notice says. A printer problem is said first, whatever else
    /// holds the kiosk: "the queue is being printed" - what a pause says - is
    /// not true while the printer cannot print (T-237).
    /// </summary>
    public string OutOfServiceTitle => PrinterProblem is null && IsMaintenance ? T("maintenance.title") : T("outOfService.title");

    public string OutOfServiceBody => PrinterProblem is not null
        ? T("outOfService.body", T(PrinterProblem))
        : IsMaintenance ? T("maintenance.body") : string.Empty;

    /// <summary>
    /// Puts the "maintenance" screen up or takes it away. Somebody in the
    /// middle of an order finishes it: the screen changes when they are done.
    /// </summary>
    public void SetMaintenance(bool on)
    {
        if (IsMaintenance == on)
        {
            return;
        }

        IsMaintenance = on;

        ShellPrinterChanged();
        OnPropertyChanged(nameof(IsMaintenance));
        OnPropertyChanged(nameof(OutOfServiceTitle));
        OnPropertyChanged(nameof(OutOfServiceBody));

        if (IsSafeMode || Screen == KioskScreen.Admin)
        {
            return;
        }

        if (on && Screen == KioskScreen.Home)
        {
            Screen = KioskScreen.OutOfService;
        }
        else if (!on && Screen == KioskScreen.OutOfService && PrinterProblem is null)
        {
            Screen = KioskScreen.Home;
        }
    }

    // ---- RefundInfo after the printer stopped a paid order (plan sections 2.5, 7.3)

    private decimal _refundAmount;
    private string? _refundDestination;

    /// <summary>The status page's address for the QR; null when there is nothing to tell.</summary>
    [ObservableProperty]
    private string? _refundNoticeQr;

    public bool HasRefundNotice => RefundNoticeQr is not null;

    public string RefundNoticeTitle => T("refund.printerTitle");

    public string RefundNoticeBody => _refundDestination switch
    {
        null => string.Empty,
        "Wallet" => T("refund.walletBody", Localization.Formats.Money(_refundAmount, Language)),
        "Voucher" => T("refund.voucherBody", Localization.Formats.Money(_refundAmount, Language)),
        _ => T("refund.cardBody", Localization.Formats.Money(_refundAmount, Language)),
    };

    public string RefundNoticeScan => T("refund.scan");

    public string RefundNoticeDone => T("common.done");

    /// <summary>The backend refunded the order the printer stopped: the customer standing here sees it.</summary>
    public void ShowRefund(decimal amount, string destination, string statusUrl)
    {
        _refundAmount = amount;
        _refundDestination = destination;
        RefundNoticeQr = statusUrl;
        OnPropertyChanged(nameof(RefundNoticeBody));
    }

    /// <summary>
    /// The backend refunded an order the printer stopped, or one that was
    /// waiting when it stopped (plan sections 2.5, 9.6). The customer still
    /// on that order's receipt screen reads it there (T-133) - and it is kept
    /// for the screen that follows. Somebody waiting for their pages does not
    /// touch the screen, the receipt closes by itself after a while, and the
    /// notice went with it: the money came back and nothing on the kiosk said
    /// so (T-238). A new customer starting an order clears it, as before.
    /// </summary>
    public void ShowRefundFor(Guid jobId, decimal amount, string destination, string statusUrl)
    {
        if (Screen == KioskScreen.Flow)
        {
            Flow?.ShowPrinterRefund(jobId, amount, destination, statusUrl);
        }

        ShowRefund(amount, destination, statusUrl);
    }

    [RelayCommand]
    private void DismissRefund()
    {
        _refundDestination = null;
        RefundNoticeQr = null;
    }

    partial void OnRefundNoticeQrChanged(string? value) => OnPropertyChanged(nameof(HasRefundNotice));

    /// <summary>Asked for by the home screen's buttons; the application opens the flow.</summary>
    public event Action? PrintFromUsbRequested;

    public event Action? CancelByCodeRequested;

    [RelayCommand]
    private void PrintFromUsb() => PrintFromUsbRequested?.Invoke();

    /// <summary>"Telefondan yüklə" (T-504): the application shows the QR.</summary>
    public event Action? PhoneUploadRequested;

    [RelayCommand]
    private void StartPhoneUpload() => PhoneUploadRequested?.Invoke();

    [RelayCommand]
    private void CancelByCode() => CancelByCodeRequested?.Invoke();

    /// <summary>The QR scanner read a personal QR where a new order may start; the application opens screen 10.</summary>
    public event Action<string>? UserQrRequested;

    /// <summary>
    /// The QR scanner read a line (plan section 9.4, step 2). Only a personal
    /// QR (<c>NPU:</c>) does anything, and only where a customer could start an
    /// order: the home screen, or the first screen of one not yet placed. A
    /// read during a payment is ignored - that customer is still here.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    public bool Scanned(string line)
    {
        // Any read shows the scanner works, whatever was on the code.
        LastScanAt = DateTime.UtcNow;

        if (!line.StartsWith("NPU:", StringComparison.Ordinal) || !_userQrPrint || !CanPrintFromFlash || IsSafeMode || TurnsCustomersAway)
        {
            return false;
        }

        var free = Screen == KioskScreen.Home
                   || (Screen == KioskScreen.Flow && Flow is { Stage: FlowStage.Browse or FlowStage.UserFiles or FlowStage.CancelLookup });

        if (!free)
        {
            return false;
        }

        UserQrRequested?.Invoke(line);
        return true;
    }

    /// <summary>
    /// The printer stopped or recovered. A stopped printer takes the kiosk to
    /// screen 13 - unless somebody is in the middle of an order, which they
    /// may finish: it waits in the queue like the rest (plan section 7.4).
    /// </summary>
    public void SetPrinterProblem(string? problemKey)
    {
        PrinterProblem = problemKey;
        OnPropertyChanged(nameof(OutOfServiceTitle));
        OnPropertyChanged(nameof(OutOfServiceBody));
        ShellPrinterChanged();

        if (IsSafeMode || Screen == KioskScreen.Admin)
        {
            return;
        }

        if (problemKey is not null && Screen == KioskScreen.Home)
        {
            Screen = KioskScreen.OutOfService;
        }
        else if (problemKey is null && Screen == KioskScreen.OutOfService && !IsMaintenance)
        {
            Screen = KioskScreen.Home;
        }
    }

    /// <summary>How long a customer's language choice outlives them (docs/DESIGN_SYSTEM.md 5.1).</summary>
    public static readonly TimeSpan LanguageResetAfter = TimeSpan.FromSeconds(90);

    /// <summary>How long the list of the user's own files stays without a touch.</summary>
    public static readonly TimeSpan UserFilesFor = TimeSpan.FromSeconds(60);

    /// <summary>How long a refund notice stays for the customer who was here.</summary>
    public static readonly TimeSpan RefundNoticeFor = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Nobody has touched the screen for <paramref name="idle"/>: an order left
    /// half-way is dropped after <paramref name="orderLimit"/> (plan section
    /// 2.4, <c>Kiosk.IdleResetSeconds</c>), and the language goes back to the
    /// kiosk's default after 90 seconds, so the next person does not start in
    /// the last one's language.
    /// </summary>
    /// <returns>Whether anything was reset.</returns>
    public bool ResetIfIdle(TimeSpan idle, TimeSpan orderLimit, string? defaultLanguage)
    {
        var reset = false;
        CloseShellIfIdle(idle);

        // A file being prepared or an order being placed is left to finish; a
        // QR being paid on a phone, or the QR a phone sends files to (T-512), is
        // not idleness - its own countdown ends it.
        // The user's own file list closes sooner: their file names are on a public screen (plan 7.3, screen 10).
        var limit = OrderLimit(orderLimit);

        if (Screen == KioskScreen.Flow && Flow is { Stage: not (FlowStage.Working or FlowStage.QrPayment or FlowStage.PhoneQr) } flow && idle > limit)
        {
            flow.Abandon();
            Screen = RestingScreen;
            reset = true;
        }

        // The customer the refund notice was for has gone.
        if (HasRefundNotice && idle > RefundNoticeFor)
        {
            DismissRefund();
            reset = true;
        }

        if (Screen != KioskScreen.Flow
            && idle > LanguageResetAfter
            && defaultLanguage is not null
            && Strings.SupportedLanguages.Contains(defaultLanguage)
            && Language != defaultLanguage)
        {
            Language = defaultLanguage;
            reset = true;
        }

        return reset;
    }

    // ---- "Sessiya bitmək üzrədir" (T-341, the poster's screen 15) ----
    //
    // The idle reset above used to drop a half-made order without a word. For
    // the last half minute the customer now sees a countdown with "Davam et"
    // (any touch does the same) and "Ləğv et"; at zero the order goes, as before.

    /// <summary>How long before an idle order is dropped the countdown shows.</summary>
    public static readonly TimeSpan IdleWarningFor = TimeSpan.FromSeconds(30);

    private DateTime _lastTouchUtc = DateTime.UtcNow;
    private TimeSpan _orderIdleLimit = TimeSpan.FromSeconds(90);

    /// <summary>Seconds left before the order is dropped; 0 while no warning shows.</summary>
    [ObservableProperty]
    private int _idleSecondsLeft;

    public bool ShowIdleWarning => IdleSecondsLeft > 0;

    public string IdleWarningTitle => T("idle.title");

    public string IdleWarningBody => T("idle.body", IdleSecondsLeft);

    public string IdleCountdownText => $"00:{IdleSecondsLeft:00}";

    /// <summary>How much of the countdown is left, 0..1, for the bar under the number.</summary>
    public double IdleWarningProgress => IdleSecondsLeft / WarningWindow(_orderIdleLimit).TotalSeconds;

    public string IdleStayText => T("idle.stay");

    public string IdleEndText => T("idle.end");

    /// <summary><c>Kiosk.IdleResetSeconds</c> as the session last read it.</summary>
    public void SetOrderIdleLimit(TimeSpan limit) => _orderIdleLimit = limit;

    /// <summary>
    /// When the customer was last active: the last touch, or the moment a wait
    /// ended (T-516). The one idle clock - the session resets by it too.
    /// </summary>
    public DateTime LastActivityUtc => _lastTouchUtc;

    /// <summary>Somebody touched the screen: the countdown, if any, goes away.</summary>
    public void Touched(DateTime utcNow)
    {
        _lastTouchUtc = utcNow;
        IdleSecondsLeft = 0;
    }

    /// <summary>
    /// Stages where the customer waits on the kiosk or works on their phone, not
    /// at the screen: no touch is expected there, so their time is not idleness.
    /// </summary>
    private static bool IsWaiting(FlowStage stage) =>
        stage is FlowStage.Working or FlowStage.QrPayment or FlowStage.PhoneQr;

    private FlowStage? _lastStage;

    partial void OnFlowChanged(PrintFlowViewModel? oldValue, PrintFlowViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnFlowPropertyChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnFlowPropertyChanged;
        }

        _lastStage = newValue?.Stage;
    }

    /// <summary>
    /// A wait ends - the phone sent its files, a file is ready, a phone payment
    /// is answered: the idle clock starts from now (T-516). It used to count
    /// from the last touch, before the wait, so the files from the phone came
    /// with "the session ends" already on the screen.
    /// </summary>
    private void OnFlowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PrintFlowViewModel.Stage) || sender is not PrintFlowViewModel flow)
        {
            return;
        }

        if (_lastStage is { } previous && IsWaiting(previous) && !IsWaiting(flow.Stage))
        {
            Touched(DateTime.UtcNow);
        }

        _lastStage = flow.Stage;
    }

    /// <summary>
    /// Each second: shows the countdown over a half-made order in its last
    /// <see cref="IdleWarningFor"/>, and drops the order at zero.
    /// </summary>
    public void UpdateIdleWarning(TimeSpan idle)
    {
        if (!HasOpenOrder)
        {
            IdleSecondsLeft = 0;
            return;
        }

        var limit = OrderLimit(_orderIdleLimit);
        var left = limit - idle;

        if (left <= TimeSpan.Zero)
        {
            IdleSecondsLeft = 0;
            ResetIfIdle(idle, _orderIdleLimit, defaultLanguage: null);
            return;
        }

        IdleSecondsLeft = left <= WarningWindow(limit) ? (int)Math.Ceiling(left.TotalSeconds) : 0;
    }

    [RelayCommand]
    private void StayInSession() => Touched(DateTime.UtcNow);

    [RelayCommand]
    private void EndSession()
    {
        IdleSecondsLeft = 0;

        if (Screen == KioskScreen.Flow && Flow is { } flow)
        {
            flow.Abandon();
            Screen = RestingScreen;
        }
    }

    /// <summary>
    /// An order the customer is still making: not one being prepared or paid
    /// on a phone, and not a finished one whose screen simply goes home.
    /// </summary>
    private bool HasOpenOrder => Screen == KioskScreen.Flow
        && Flow is { Stage: not (FlowStage.Working or FlowStage.QrPayment or FlowStage.PhoneQr or FlowStage.Placed or FlowStage.Collected or FlowStage.CancelDone) };

    private TimeSpan OrderLimit(TimeSpan orderLimit) =>
        Flow?.Stage == FlowStage.UserFiles && orderLimit > UserFilesFor ? UserFilesFor : orderLimit;

    // A short limit (30 s is the floor) warns for its second half, not the whole of it.
    private static TimeSpan WarningWindow(TimeSpan limit) =>
        limit / 2 < IdleWarningFor ? limit / 2 : IdleWarningFor;

    partial void OnIdleSecondsLeftChanged(int value)
    {
        OnPropertyChanged(nameof(ShowIdleWarning));
        OnPropertyChanged(nameof(IdleWarningBody));
        OnPropertyChanged(nameof(IdleCountdownText));
        OnPropertyChanged(nameof(IdleWarningProgress));
    }

    /// <summary>The wall clock, rendered in Asia/Baku (plan section 2.1).</summary>
    public string ClockText => Localization.Formats.Time(Now);

    // ---- phones joined in a session (plan section 9.3; docs/DESIGN_SYSTEM.md "Telefon qoşulub")

    /// <summary>The last time the QR scanner read anything; telemetry reports it (plan section 7.9).</summary>
    public DateTime? LastScanAt { get; private set; }

    /// <summary>
    /// Where the customer is, for telemetry: the screen, who is at the kiosk
    /// and how long the queue is. Never who they are or what they print.
    /// </summary>
    public TelemetryScreenState TelemetryState(int? screenWidth, int? screenHeight) => new(
        Screen == KioskScreen.Flow && Flow is { } flow ? $"Flow.{flow.Stage}" : Screen.ToString(),
        HasConnectedPhones ? "Mobile"
        : Flow is { IsUserQrSession: true } ? "UserQr"
        : Screen == KioskScreen.Flow ? "Anonymous"
        : null,
        Queue.Count,
        screenWidth,
        screenHeight);

    /// <summary>Open sessions at this kiosk and when each ends; never whose.</summary>
    private readonly Dictionary<Guid, DateTime> _sessions = [];

    public int ConnectedPhones => _sessions.Count;

    public bool HasConnectedPhones => _sessions.Count > 0;

    /// <summary>
    /// The camera is recording (T-482): the header says so on every screen,
    /// for as long as it does - people are told they are filmed.
    /// </summary>
    [ObservableProperty]
    private bool _cameraRecording;

    public string CameraRecordingText => T("camera.recording");

    public string ConnectedPhonesText => _sessions.Count > 1 ? T("session.phones", _sessions.Count) : T("session.phone");

    /// <summary>A phone opened (or extended) a session here.</summary>
    public void SessionOpened(Guid sessionId, DateTime expiresAt)
    {
        _sessions[sessionId] = expiresAt.ToUniversalTime();
        SessionsChanged();
    }

    /// <summary>The phone left: closed, replaced or expired.</summary>
    public void SessionClosed(Guid sessionId)
    {
        if (_sessions.Remove(sessionId))
        {
            SessionsChanged();
        }
    }

    /// <summary>
    /// The sessions the server says are open here (T-170): after a restart or a
    /// lost connection the badge is rebuilt from them, not from what this
    /// screen happened to hear.
    /// </summary>
    public void ReplaceSessions(IEnumerable<(Guid SessionId, DateTime ExpiresAt)> open)
    {
        ArgumentNullException.ThrowIfNull(open);

        _sessions.Clear();

        foreach (var (sessionId, expiresAt) in open)
        {
            _sessions[sessionId] = expiresAt.ToUniversalTime();
        }

        ForgetEndedSessions();
        SessionsChanged();
    }

    /// <summary>
    /// The device was detached (T-170): nothing of the kiosk it belonged to
    /// stays on screen - not its name in the header, its code or its phones.
    /// </summary>
    public void ForgetKiosk()
    {
        KioskName = null;
        KioskCode = null;
        _sessions.Clear();
        SessionsChanged();
    }

    /// <summary>A missed "closed" message does not leave the badge on: past its end, a session is gone.</summary>
    private void ForgetEndedSessions()
    {
        var now = DateTime.UtcNow;
        var ended = _sessions.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList();

        foreach (var sessionId in ended)
        {
            _sessions.Remove(sessionId);
        }

        if (ended.Count > 0)
        {
            SessionsChanged();
        }
    }

    private void SessionsChanged()
    {
        OnPropertyChanged(nameof(ConnectedPhones));
        OnPropertyChanged(nameof(HasConnectedPhones));
        OnPropertyChanged(nameof(ConnectedPhonesText));
    }

    /// <summary>Switches the interface language from the header.</summary>
    [RelayCommand]
    private void SelectLanguage(string? code)
    {
        if (code is not null)
        {
            Language = code;
        }

        IsLanguageOpen = false;
    }

    /// <summary>Applies the enrollment state and moves to the right screen.</summary>
    public void Apply(EnrollmentState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        Activation.Apply(state);

        if (IsSafeMode && state.Lifecycle == KioskLifecycle.Active)
        {
            Screen = KioskScreen.SafeMode;
            KioskCode = state.KioskCode ?? KioskCode;
            return;
        }

        Screen = state.Lifecycle switch
        {
            KioskLifecycle.Active => KioskScreen.NotConfigured,
            KioskLifecycle.Unregistered => KioskScreen.Starting,
            _ => KioskScreen.Activation,
        };

        if (state.KioskCode is not null)
        {
            KioskCode = state.KioskCode;
        }
    }

    /// <summary>
    /// Applies the configuration the backend sent (plan section 7.11).
    /// </summary>
    /// <remarks>
    /// Everything the shell shows about this kiosk comes from here, because the
    /// build itself carries none of it.
    /// </remarks>
    public void ApplyConfiguration(KioskConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        KioskName = configuration.Name;
        KioskCode = configuration.Code;

        // The panel's words for the welcome screen and footer (T-387): every text bound to them again.
        _branding = configuration.Branding;
        _userQrPrint = configuration.IsOn(KioskFeatures.UserQrPrint);
        _phoneUpload = configuration.IsOn(KioskFeatures.PhoneUpload);
        foreach (var name in BrandedProperties)
        {
            OnPropertyChanged(name);
        }
        QueueDisplayLimit = configuration.QueueDisplayLimit;
        SelectedPrinterName = configuration.SelectedPrinter;

        // A feature flag switched (T-160): the order on screen hides or shows
        // its ways in now, not at the next order.
        Flow?.ConfigurationChanged();

        // An administrator paused the kiosk, or lifted the pause (plan 7.8).
        SetMaintenance(string.Equals(configuration.Status, "Maintenance", StringComparison.Ordinal));

        // A kiosk with no printer chosen yet waits on screen 14 rather than
        // offering to print (plan section 7.3).
        if (Screen is KioskScreen.Flow or KioskScreen.SafeMode or KioskScreen.Admin)
        {
            // A new configuration (a price change, a printer change) does not
            // take the customer out of their order.
            return;
        }

        Screen = configuration.SelectedPrinter is null
            ? KioskScreen.NotConfigured
            : TakesOrders ? KioskScreen.Home : KioskScreen.OutOfService;
    }

    /// <summary>
    /// Shows what the kiosk may actually do (plan section 7.3).
    /// </summary>
    /// <param name="hasConfiguration">
    /// Whether a configuration has been fetched at all. Without one there is
    /// nothing to work from, whatever the link is doing.
    /// </param>
    public void ApplyAvailability(KioskAvailability availability, bool hasConfiguration)
    {
        if (IsSafeMode || Screen == KioskScreen.Admin)
        {
            return;
        }

        if (!hasConfiguration)
        {
            Screen = KioskScreen.Offline;
            return;
        }

        Screen = availability switch
        {
            KioskAvailability.Degraded => KioskScreen.Degraded,
            KioskAvailability.Offline => KioskScreen.Offline,

            // Back online: the home screen unless a printer still has to be
            // chosen.
            _ when Screen is KioskScreen.Degraded or KioskScreen.Offline =>
                SelectedPrinterName is null ? KioskScreen.NotConfigured : TakesOrders ? KioskScreen.Home : KioskScreen.OutOfService,

            // Online and already on a working screen: leave it where it is, so
            // a heartbeat does not interrupt somebody mid-order.
            _ => Screen,
        };
    }

    /// <summary>How fast the printer goes, for the queue's finish times (T-360); none - no times.</summary>
    public PrintPace? Pace { get; set; }

    private string? _printingCode;
    private int _printedSides;
    private int _printingSides;

    /// <summary>
    /// The page the printer is on (T-360): <paramref name="printed"/> of
    /// <paramref name="total"/> for the job with this code; null - nothing prints.
    /// </summary>
    public void SetPrintProgress(string? jobCode, int printed, int total)
    {
        if (jobCode == _printingCode && printed == _printedSides && total == _printingSides)
        {
            return;
        }

        _printingCode = jobCode;
        _printedSides = printed;
        _printingSides = total;
        SetQueue([.. Queue]);
    }

    /// <summary>Replaces the queue, trimmed to the display limit.</summary>
    public void SetQueue(IEnumerable<QueueEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var shown = entries.Take(QueueDisplayLimit).Select(entry =>
        {
            var sides = entry.Sides > 0 ? entry.Sides : entry.Pages;
            var printing = entry.IsPrinting && entry.JobCode == _printingCode;
            return entry with
            {
                Sides = printing && _printingSides > 0 ? _printingSides : sides,
                PrintedSides = printing ? Math.Min(_printedSides, printing && _printingSides > 0 ? _printingSides : sides) : 0,
            };
        }).ToList();

        var finishes = Pace?.Finishes(
            [.. shown.Select(entry => new QueuedWork(entry.Sides, entry.PrintedSides, entry.IsPrinting))], DateTime.Now);

        Queue.Clear();

        for (var i = 0; i < shown.Count; i++)
        {
            var entry = shown[i];
            Queue.Add(entry with
            {
                PagesText = Localization.Formats.Pages(entry.Pages, Language),
                StatusText = T(entry.IsPrinting ? "queue.statusPrinting" : "queue.statusQueued"),
                ProgressText = entry.IsPrinting && entry.Sides > 0
                    ? T("queue.progress", entry.PrintedSides, entry.Sides)
                    : string.Empty,
                ProgressPercent = entry.Sides > 0 ? 100.0 * entry.PrintedSides / entry.Sides : 0,
                FinishText = finishes is null
                    ? string.Empty
                    : T("queue.finishAt", finishes[i].ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)),
            });
        }

        // The receipt says where the customer's order stands (T-371).
        if (Flow is { PlacedCode: { } placed } flow)
        {
            var at = shown.FindIndex(entry => entry.JobCode == placed);

            if (at >= 0)
            {
                flow.ShowQueuePlace(placed, at + 1, finishes?[at], DateTime.Now);
            }
        }

        OnPropertyChanged(nameof(QueueSummaryText));
    }

    protected override void OnLanguageChanged()
    {
        Activation.Language = Language;

        if (Admin is not null)
        {
            Admin.Language = Language;
        }

        if (Flow is not null)
        {
            Flow.Language = Language;
        }

        KioskLanguage.Current = Language;
        MarkSelectedLanguage();
        base.OnLanguageChanged();

        // The queue lines carry text of their own; word them again.
        SetQueue([.. Queue]);
    }

    partial void OnKioskCodeChanged(string? value)
    {
        OnPropertyChanged(nameof(KioskQr));
        OnPropertyChanged(nameof(ShowKioskQr));
    }

    partial void OnScreenChanged(KioskScreen value)
    {
        OnPropertyChanged(nameof(ShowKioskQr));
        OnPropertyChanged(nameof(ShowUpdating));

        if (value == KioskScreen.Flow)
        {
            // A new customer: the last one's refund notice is not theirs.
            DismissRefund();
        }
    }

    partial void OnNowChanged(DateTime value)
    {
        OnPropertyChanged(nameof(ClockText));
        OnPropertyChanged(nameof(DateText));
        ForgetEndedSessions();
        UpdateIdleWarning(DateTime.UtcNow - _lastTouchUtc);
    }

    /// <summary>The header shows which language is on (docs/TASKS.md T-086).</summary>
    private void MarkSelectedLanguage()
    {
        foreach (var option in Languages)
        {
            option.IsSelected = option.Code == Language;
        }
    }

    /// <summary>One language in the header picker.</summary>
    public sealed partial class LanguageOption(string code, string name) : ObservableObject
    {
        /// <summary>Language code.</summary>
        public string Code { get; } = code;

        /// <summary>Name as shown in the picker.</summary>
        public string Name { get; } = name;

        [ObservableProperty]
        private bool _isSelected;
    }
}
