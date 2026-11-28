using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using NeoPrint.Kiosk.Core;

namespace NeoPrint.Kiosk.ViewModels;

/// <summary>Where one received file stands on the list (T-503).</summary>
public enum IncomingStatus
{
    Ready = 0,
    Printed = 1,
    Failed = 2,
}

/// <summary>One line of "Gələn fayllar" (docs/DESIGN_SYSTEM.md §5.1, T-503).</summary>
public sealed partial class IncomingFile : ObservableObject
{
    public IncomingFile(string name, string path, long size)
    {
        Name = name;
        Path = path;
        Size = size;
    }

    public string Name { get; }

    public string Path { get; }

    public long Size { get; }

    /// <summary>"PDF · 1.2 MB".</summary>
    public string Detail => $"{System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant()} · {SizeText(Size)}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(IsPrinted))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    private IncomingStatus _status;

    /// <summary>Why it could not be opened, in the kiosk's language.</summary>
    [ObservableProperty]
    private string? _reason;

    public bool IsReady => Status == IncomingStatus.Ready;

    public bool IsPrinted => Status == IncomingStatus.Printed;

    public bool IsFailed => Status == IncomingStatus.Failed;

    private static string SizeText(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
        : Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
}

/// <summary>
/// Files from the phone (T-504) and the list they arrive as (T-503): the
/// kiosk shows a QR, the phone sends files, and each is opened, paid and
/// printed on its own through the usual screens, coming back to the list.
/// </summary>
public sealed partial class PrintFlowViewModel
{
    /// <summary>How often the QR screen asks whether the phone sent anything.</summary>
    public static readonly TimeSpan PhonePollEvery = TimeSpan.FromSeconds(2);

    private PhoneUploadSession? _phone;
    private CancellationTokenSource? _phoneWatch;
    private string? _incomingFolder;
    private IncomingFile? _incomingCurrent;
    private bool _keepIncoming;
    private bool _finishConfirmed;

    public ObservableCollection<IncomingFile> IncomingFiles { get; } = [];

    /// <summary>The QR's link: the phone's page.</summary>
    [ObservableProperty]
    private string? _phoneQrUrl;

    /// <summary>"Gözlənilir…", "2 fayl yükləndi", "Fayllar gəlir…".</summary>
    [ObservableProperty]
    private string? _phoneStatusText;

    /// <summary>"Bu QR 14:32 dəqiqə etibarlıdır".</summary>
    [ObservableProperty]
    private string? _phoneCountdownText;

    /// <summary>"Çap olunmamış N fayl silinəcək" after the first "Bitirdim".</summary>
    [ObservableProperty]
    private string? _incomingWarning;

    /// <summary>Whether the list of received files is in use: the screens return to it.</summary>
    public bool HasIncoming => _incomingFolder is not null;

    public string PhoneTitle => T("phone.title");

    public string PhoneStep1 => T("phone.step1");

    public string PhoneStep2 => T("phone.step2");

    public string PhoneStep3 => T("phone.step3");

    public string PhoneCancelText => T("phone.cancel");

    public string IncomingTitle => T("incoming.title");

    public string IncomingHint => T("incoming.hint");

    public string IncomingPrintText => T("incoming.print");

    public string IncomingPrintedText => T("incoming.printed");

    public string IncomingFinishText => _finishConfirmed ? T("incoming.finishConfirm") : T("incoming.finish");

    /// <summary>"Telefondan yüklə" on the home screen: a QR for the phone.</summary>
    public async Task StartPhoneUploadAsync()
    {
        Reset();
        BeginVisit();
        Stage = FlowStage.Working;

        try
        {
            var session = await _orders.StartPhoneUploadAsync(CancellationToken.None).ConfigureAwait(true);
            _phone = session;
            PhoneQrUrl = session.Url;
            PhoneStatusText = T("phone.waiting");
            UpdatePhoneCountdown();
            Stage = FlowStage.PhoneQr;
            Track("screen_view", ("screen", nameof(FlowStage.PhoneQr)));

            _phoneWatch = new CancellationTokenSource();
            _ = WatchPhoneAsync(session, _phoneWatch.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or KioskApiException or TaskCanceledException or InvalidOperationException)
        {
            PhoneQrUrl = null;
            PhoneStatusText = null;
            Error = T("phone.failed");
            Stage = FlowStage.PhoneQr;
        }
    }

    /// <summary>
    /// While the QR is shown: the countdown every second, the phone every
    /// two; when it sent, the files are taken.
    /// </summary>
    private async Task WatchPhoneAsync(PhoneUploadSession session, CancellationToken cancellationToken)
    {
        var sincePoll = TimeSpan.Zero;

        try
        {
            while (!cancellationToken.IsCancellationRequested && Stage == FlowStage.PhoneQr && _phone == session)
            {
                await Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(true);
                if (_phone != session || Stage != FlowStage.PhoneQr)
                {
                    return;
                }

                UpdatePhoneCountdown();
                if (DateTime.UtcNow >= session.ExpiresAt)
                {
                    // The link died: nothing came, the customer is not here any more.
                    Leave();
                    return;
                }

                sincePoll += TimeSpan.FromSeconds(1);
                if (sincePoll < PhonePollEvery)
                {
                    continue;
                }

                sincePoll = TimeSpan.Zero;
                PhoneUploadState state;
                try
                {
                    state = await _orders.PhoneUploadAsync(session.Id, cancellationToken).ConfigureAwait(true);
                }
                catch (Exception exception) when (exception is HttpRequestException or KioskApiException
                    || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    // Offline for a moment: asked again.
                    continue;
                }

                if (state.IsSent)
                {
                    await TakePhoneFilesAsync(session, state).ConfigureAwait(true);
                    return;
                }

                if (state.IsClosed)
                {
                    Leave();
                    return;
                }

                PhoneStatusText = state.Files.Count == 0 ? T("phone.waiting") : T("phone.files", state.Files.Count);
            }
        }
        catch (OperationCanceledException)
        {
            // Left the QR screen.
        }
    }

    /// <summary>The phone sent: each file to the kiosk's own folder, the link closed, the list shown.</summary>
    private async Task TakePhoneFilesAsync(PhoneUploadSession session, PhoneUploadState state)
    {
        PhoneStatusText = T("phone.receiving");
        Stage = FlowStage.Working;
        var folder = _orders.NewWorkFolder();
        var files = new List<IncomingFile>();

        try
        {
            var index = 0;
            foreach (var file in state.Files)
            {
                index++;
                var path = System.IO.Path.Combine(folder, $"{index:00}-{SafeName(file.Name)}");
                await _orders.DownloadPhoneUploadFileAsync(session.Id, file.Id, path, CancellationToken.None).ConfigureAwait(true);
                files.Add(new IncomingFile(file.Name, path, file.Size));
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or KioskApiException or IOException or TaskCanceledException)
        {
            _orders.Discard(folder);
            ClosePhoneQuietly(session.Id);
            _phone = null;
            Error = T("phone.receiveFailed");
            Stage = FlowStage.PhoneQr;
            PhoneQrUrl = null;
            return;
        }

        // Taken: the backend deletes its copies.
        ClosePhoneQuietly(session.Id);
        _phone = null;
        ShowIncoming(folder, files);
    }

    private void ShowIncoming(string folder, IReadOnlyList<IncomingFile> files)
    {
        _incomingFolder = folder;
        IncomingFiles.Clear();
        foreach (var file in files)
        {
            IncomingFiles.Add(file);
        }

        BackToIncoming();
    }

    /// <summary>The list again: after a file was printed, could not be opened, or "Geri".</summary>
    private void BackToIncoming()
    {
        _incomingCurrent = null;
        _finishConfirmed = false;
        IncomingWarning = null;
        OnPropertyChanged(nameof(IncomingFinishText));
        OnPropertyChanged(nameof(HasIncoming));
        Stage = FlowStage.Incoming;
        Track("screen_view", ("screen", nameof(FlowStage.Incoming)));
    }

    /// <summary>"Çap et" on a line: the file goes through preview, options and payment.</summary>
    [RelayCommand]
    private async Task OpenIncomingAsync(IncomingFile? file)
    {
        if (file is null || !file.IsReady)
        {
            return;
        }

        _incomingCurrent = file;
        await PrepareAsync(file.Path, file.Name).ConfigureAwait(true);

        if (Stage == FlowStage.Browse && HasIncoming)
        {
            // Not opened: the reason stays on its line.
            file.Status = IncomingStatus.Failed;
            file.Reason = Error;
            Error = null;
            BackToIncoming();
        }
    }

    /// <summary>"Bitirdim": the files go; asked once more while some were not printed.</summary>
    [RelayCommand]
    private void FinishIncoming()
    {
        var left = IncomingFiles.Count(file => file.IsReady);
        if (left > 0 && !_finishConfirmed)
        {
            _finishConfirmed = true;
            IncomingWarning = T("incoming.finishWarn", left);
            OnPropertyChanged(nameof(IncomingFinishText));
            return;
        }

        Leave();
    }

    /// <summary>"Ləğv et" on the QR screen: the link dies at once.</summary>
    [RelayCommand]
    private void CancelPhone() => Leave();

    /// <summary>"Hazırdır" after an order placed from the list: the file is done, the list again.</summary>
    private bool ReturnToIncomingAfterOrder()
    {
        if (!HasIncoming || Stage is not (FlowStage.Placed or FlowStage.Collected))
        {
            return false;
        }

        if (_incomingCurrent is { } current)
        {
            current.Status = IncomingStatus.Printed;
        }

        var folder = _incomingFolder!;
        var files = IncomingFiles.ToList();
        _keepIncoming = true;
        try
        {
            Reset();
        }
        finally
        {
            _keepIncoming = false;
        }

        ShowIncoming(folder, files);
        return true;
    }

    /// <summary>Part of <see cref="Reset"/>: the QR's link closed, the received files deleted.</summary>
    private void ResetPhone()
    {
        _phoneWatch?.Cancel();
        _phoneWatch?.Dispose();
        _phoneWatch = null;

        if (_phone is { } phone)
        {
            ClosePhoneQuietly(phone.Id);
            _phone = null;
        }

        PhoneQrUrl = null;
        PhoneStatusText = null;
        PhoneCountdownText = null;

        if (_keepIncoming)
        {
            return;
        }

        _orders.Discard(_incomingFolder);
        _incomingFolder = null;
        _incomingCurrent = null;
        _finishConfirmed = false;
        IncomingWarning = null;
        IncomingFiles.Clear();
    }

    private void UpdatePhoneCountdown()
    {
        if (_phone is not { } phone)
        {
            return;
        }

        var seconds = Math.Max(0, (int)Math.Ceiling((phone.ExpiresAt - DateTime.UtcNow).TotalSeconds));
        PhoneCountdownText = T("phone.timeLeft", $"{seconds / 60}:{seconds % 60:00}");
    }

    private void ClosePhoneQuietly(Guid id)
        => _ = Task.Run(async () =>
        {
            try
            {
                await _orders.ClosePhoneUploadAsync(id, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or KioskApiException or TaskCanceledException)
            {
                // The backend closes it on its own when its time runs out.
            }
        });

    private static string SafeName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var cleaned = new string([.. System.IO.Path.GetFileName(name).Select(ch => invalid.Contains(ch) ? '_' : ch)]);
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }
}

/// <summary>Several files from the stick (T-503): chosen in the folder view, printed one by one from the list.</summary>
public sealed partial class PrintFlowViewModel
{
    private readonly List<DriveEntry> _chosen = [];

    /// <summary>The most files on the list at once (<c>PhoneUpload.MaxFiles</c>).</summary>
    public int MaxFilesAtOnce => Math.Max(1, _orders.Configuration?.MaxFilesAtOnce ?? 5);

    public bool HasChosen => _chosen.Count > 0;

    public string ChosenText => T("browse.printChosen", _chosen.Count);

    public string ChooseText => T("browse.choose");

    /// <summary>"Siyahıya əlavə et" / off it again; past the limit the reason shows.</summary>
    [RelayCommand]
    private void ToggleChosen(DriveEntry? entry)
    {
        if (entry is null || !entry.IsChoosable)
        {
            return;
        }

        var existing = _chosen.FirstOrDefault(chosen => string.Equals(chosen.Path, entry.Path, StringComparison.Ordinal));
        if (existing is not null)
        {
            _chosen.Remove(existing);
            entry.Chosen.IsOn = false;
            existing.Chosen.IsOn = false;
            Error = null;
        }
        else if (_chosen.Count >= MaxFilesAtOnce)
        {
            Error = T("browse.tooManyChosen", MaxFilesAtOnce);
        }
        else
        {
            _chosen.Add(entry);
            entry.Chosen.IsOn = true;
            Error = null;
        }

        OnPropertyChanged(nameof(HasChosen));
        OnPropertyChanged(nameof(ChosenText));
    }

    /// <summary>"Seçilmişləri çap et (N)": the list, the stick's files as they are.</summary>
    [RelayCommand]
    private void PrintChosen()
    {
        if (_chosen.Count == 0)
        {
            return;
        }

        var files = _chosen.Select(entry => new IncomingFile(entry.Name, entry.Path, SizeOf(entry.Path))).ToList();
        _chosen.Clear();
        OnPropertyChanged(nameof(HasChosen));

        // Its own empty folder marks the list in use; the stick's files are not copied or deleted.
        ShowIncoming(_orders.NewWorkFolder(), files);
    }

    /// <summary>The marks of the folder shown again: what is on the list stays marked.</summary>
    private void MarkChosen()
    {
        foreach (var entry in Entries)
        {
            entry.Chosen.IsOn = _chosen.Any(chosen => string.Equals(chosen.Path, entry.Path, StringComparison.Ordinal));
        }
    }

    private void ResetChosen()
    {
        _chosen.Clear();
        OnPropertyChanged(nameof(HasChosen));
    }

    private static long SizeOf(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
