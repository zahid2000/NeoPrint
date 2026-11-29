using FluentAssertions;

using NeoPrint.Kiosk.Core;
using NeoPrint.Kiosk.Localization;
using NeoPrint.Kiosk.ViewModels;

using Xunit;

namespace NeoPrint.Kiosk.Tests;

/// <summary>
/// Files from the phone (T-504) as a list on the kiosk (T-503): the QR, the
/// files taken once the phone sends them, each opened on its own, the list
/// again, and nothing left behind.
/// </summary>
public sealed class PhoneUploadFlowTests : IDisposable
{
    private readonly List<OrderTestKit> _kits = [];

    private static string T(string key, params object?[] arguments) => Strings.Get("az", key, arguments);

    private async Task<(PrintFlowViewModel Flow, OrderTestKit Kit)> FlowAsync()
    {
        var kit = await OrderTestKit.CreateAsync(skipPayment: false);
        _kits.Add(kit);

        var flow = new PrintFlowViewModel(kit.Orders, new FakeRemovableDriveWatcher(), pageImage: _ => null)
        {
            Language = "az",
            Delay = (_, token) => Task.Delay(5, token),
        };

        return (flow, kit);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        condition().Should().BeTrue();
    }

    [Fact]
    public async Task The_phone_s_files_come_as_a_list_each_opened_on_its_own_and_go_when_the_customer_is_done()
    {
        var (flow, kit) = await FlowAsync();
        var finished = 0;
        flow.Finished += () => finished++;

        await flow.StartPhoneUploadAsync();

        flow.Stage.Should().Be(FlowStage.PhoneQr);
        flow.PhoneQrUrl.Should().Be($"https://upload.test/u/{kit.Backend.PhoneUploadId:N}");
        flow.PhoneStatusText.Should().Be(T("phone.waiting"));

        // The phone adds two files: the QR screen says so.
        var pdf = await File.ReadAllBytesAsync(kit.Pdf(2), TestContext.Current.CancellationToken);
        kit.Backend.PhoneFiles.Add((Guid.NewGuid(), "hesabat.pdf", pdf));
        kit.Backend.PhoneFiles.Add((Guid.NewGuid(), "pozuq.pdf", "not a pdf"u8.ToArray()));
        await UntilAsync(() => flow.PhoneStatusText == T("phone.files", 2));

        // "Çapa göndər": the files are taken and the link closed.
        kit.Backend.PhoneUploadStatus = "Sent";
        await UntilAsync(() => flow.Stage == FlowStage.Incoming);
        flow.IncomingFiles.Select(file => file.Name).Should().Equal("hesabat.pdf", "pozuq.pdf");
        flow.IncomingFiles.Should().OnlyContain(file => file.IsReady);
        await UntilAsync(() => kit.Backend.PhoneUploadsClosed == 1);

        // A file that cannot be opened says why on its line; the list stays.
        await flow.OpenIncomingCommand.ExecuteAsync(flow.IncomingFiles[1]);
        flow.Stage.Should().Be(FlowStage.Incoming);
        flow.IncomingFiles[1].IsFailed.Should().BeTrue();
        flow.IncomingFiles[1].Reason.Should().NotBeNullOrEmpty();

        // One opened, then "Geri": back to the list, not to a folder.
        await flow.OpenIncomingCommand.ExecuteAsync(flow.IncomingFiles[0]);
        flow.Stage.Should().Be(FlowStage.Preview);
        flow.FileName.Should().Be("hesabat.pdf");
        flow.BackCommand.Execute(null);
        await UntilAsync(() => flow.Stage == FlowStage.Incoming);

        // "Bitirdim" with a file not printed asks once more, then the files go.
        var folder = Path.GetDirectoryName(flow.IncomingFiles[0].Path)!;
        flow.FinishIncomingCommand.Execute(null);
        flow.IncomingWarning.Should().Be(T("incoming.finishWarn", 1));
        flow.IncomingFinishText.Should().Be(T("incoming.finishConfirm"));
        finished.Should().Be(0);

        flow.FinishIncomingCommand.Execute(null);
        finished.Should().Be(1);
        flow.IncomingFiles.Should().BeEmpty();
        Directory.Exists(folder).Should().BeFalse("the received files are deleted with the visit");
    }

    [Fact]
    public async Task A_file_ordered_from_the_list_is_marked_printed_and_the_list_comes_back_not_the_home_screen()
    {
        var kit = await OrderTestKit.CreateAsync();
        _kits.Add(kit);
        var flow = new PrintFlowViewModel(kit.Orders, new FakeRemovableDriveWatcher(), pageImage: _ => null)
        {
            Language = "az",
            Delay = (_, token) => Task.Delay(5, token),
        };
        var finished = 0;
        flow.Finished += () => finished++;

        await flow.StartPhoneUploadAsync();
        var pdf = await File.ReadAllBytesAsync(kit.Pdf(1), TestContext.Current.CancellationToken);
        kit.Backend.PhoneFiles.Add((Guid.NewGuid(), "bir.pdf", pdf));
        kit.Backend.PhoneFiles.Add((Guid.NewGuid(), "iki.pdf", pdf));
        kit.Backend.PhoneUploadStatus = "Sent";
        await UntilAsync(() => flow.Stage == FlowStage.Incoming);

        await flow.OpenIncomingCommand.ExecuteAsync(flow.IncomingFiles[0]);
        flow.ContinueCommand.Execute(null);
        await flow.PlaceCommand.ExecuteAsync(null);
        flow.Stage.Should().Be(FlowStage.Placed);

        flow.LeaveCommand.Execute(null);

        finished.Should().Be(0, "the second file waits");
        flow.Stage.Should().Be(FlowStage.Incoming);
        flow.IncomingFiles[0].IsPrinted.Should().BeTrue();
        flow.IncomingFiles[1].IsReady.Should().BeTrue();
        File.Exists(flow.IncomingFiles[1].Path).Should().BeTrue("the list keeps its files between orders");

        // The second, too; then nothing is left to ask about.
        await flow.OpenIncomingCommand.ExecuteAsync(flow.IncomingFiles[1]);
        flow.ContinueCommand.Execute(null);
        await flow.PlaceCommand.ExecuteAsync(null);
        flow.LeaveCommand.Execute(null);
        flow.IncomingFiles.Should().OnlyContain(file => file.IsPrinted);
        flow.FinishIncomingCommand.Execute(null);
        finished.Should().Be(1, "all printed: no second question");
    }

    [Fact]
    public async Task Cancelling_the_qr_closes_the_link_at_once()
    {
        var (flow, kit) = await FlowAsync();
        var finished = 0;
        flow.Finished += () => finished++;

        await flow.StartPhoneUploadAsync();
        flow.CancelPhoneCommand.Execute(null);

        finished.Should().Be(1);
        await UntilAsync(() => kit.Backend.PhoneUploadsClosed == 1);
    }

    [Fact]
    public async Task Without_the_backend_the_qr_screen_says_why_and_offers_the_way_out()
    {
        var (flow, kit) = await FlowAsync();
        kit.Backend.PhoneUploadOffline = true;

        await flow.StartPhoneUploadAsync();

        flow.Stage.Should().Be(FlowStage.PhoneQr);
        flow.PhoneQrUrl.Should().BeNull();
        flow.Error.Should().Be(T("phone.failed"));
    }

    [Fact]
    public async Task The_qr_counts_down_on_the_backend_s_clock_so_fifteen_minutes_read_15_00()
    {
        // The kiosk's own clock is three seconds behind the backend's (T-511).
        var (flow, kit) = await FlowAsync();
        kit.Backend.ServerAhead = TimeSpan.FromSeconds(3);
        await kit.Api.SendHeartbeatAsync("1.0", null, printerOnline: true, TestContext.Current.CancellationToken);
        kit.Api.Clock.Offset.Should().BeCloseTo(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1), "the heartbeat carries the backend's time");

        // Exactly, so a slow test machine does not move the second.
        var now = DateTime.UtcNow;
        kit.Api.Clock.Observe(now + kit.Backend.ServerAhead, now, now);

        await flow.StartPhoneUploadAsync();

        flow.PhoneCountdownText.Should().Be(T("phone.timeLeft", "15:00"));
        flow.CancelPhoneCommand.Execute(null);
    }

    [Fact]
    public async Task The_qr_screen_is_not_ended_by_the_idle_timer_only_by_its_own_fifteen_minutes()
    {
        // "Sessiya bitir" came up a minute into the QR (T-512).
        var (flow, _) = await FlowAsync();
        var shell = new MainWindowViewModel { Flow = flow, Screen = KioskScreen.Flow };
        await flow.StartPhoneUploadAsync();

        shell.UpdateIdleWarning(TimeSpan.FromSeconds(80));
        shell.ShowIdleWarning.Should().BeFalse();
        shell.ResetIfIdle(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(90), "az").Should().BeFalse();

        shell.Screen.Should().Be(KioskScreen.Flow);
        flow.Stage.Should().Be(FlowStage.PhoneQr);
        flow.CancelPhoneCommand.Execute(null);
    }

    [Fact]
    public async Task The_files_from_the_phone_start_the_idle_clock_again_they_do_not_come_with_the_session_ending()
    {
        // "Çapa göndər" on the phone, and the kiosk showed "Sessiya bitir" with
        // the files: the clock counted from the last touch, before the QR (T-516).
        var (flow, kit) = await FlowAsync();
        var shell = new MainWindowViewModel { Flow = flow, Screen = KioskScreen.Flow };
        shell.Touched(DateTime.UtcNow - TimeSpan.FromMinutes(5));
        await flow.StartPhoneUploadAsync();

        var pdf = await File.ReadAllBytesAsync(kit.Pdf(1), TestContext.Current.CancellationToken);
        kit.Backend.PhoneFiles.Add((Guid.NewGuid(), "bir.pdf", pdf));
        kit.Backend.PhoneUploadStatus = "Sent";
        await UntilAsync(() => flow.Stage == FlowStage.Incoming);

        var idle = DateTime.UtcNow - shell.LastActivityUtc;
        idle.Should().BeLessThan(TimeSpan.FromSeconds(10));
        shell.UpdateIdleWarning(idle);
        shell.ShowIdleWarning.Should().BeFalse();
        shell.ResetIfIdle(idle, TimeSpan.FromSeconds(90), "az").Should().BeFalse();
        flow.Stage.Should().Be(FlowStage.Incoming);

        // Left untouched after that, the session still ends as it should.
        shell.UpdateIdleWarning(TimeSpan.FromSeconds(70));
        shell.ShowIdleWarning.Should().BeTrue();
    }

    public void Dispose()
    {
        foreach (var kit in _kits)
        {
            kit.Dispose();
        }
    }
}
