using FluentAssertions;

using NeoPrint.Kiosk.Core;
using NeoPrint.Kiosk.Localization;
using NeoPrint.Kiosk.Platform.Abstractions;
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
    public async Task Several_files_chosen_on_the_stick_make_the_same_list_and_the_stick_keeps_them()
    {
        var (flow, kit) = await FlowAsync();
        var drive = Path.Combine(kit.Paths.Root, "stick");
        Directory.CreateDirectory(drive);
        var first = kit.Pdf(1, drive, "a.pdf");
        kit.Pdf(1, drive, "b.pdf");
        var third = kit.Pdf(1, drive, "c.pdf");
        var finished = 0;
        flow.Finished += () => finished++;

        await flow.StartFromDriveAsync(new RemovableDrive(drive, "USB", 1, 1));
        flow.HasChosen.Should().BeFalse();
        var a = flow.Entries.Single(entry => entry.Name == "a.pdf");
        var c = flow.Entries.Single(entry => entry.Name == "c.pdf");

        flow.ToggleChosenCommand.Execute(a);
        flow.ToggleChosenCommand.Execute(c);
        a.Chosen.IsOn.Should().BeTrue();
        flow.ChosenText.Should().Be(T("browse.printChosen", 2));

        // Taken off again, and on again.
        flow.ToggleChosenCommand.Execute(c);
        c.Chosen.IsOn.Should().BeFalse();
        flow.ToggleChosenCommand.Execute(c);

        flow.PrintChosenCommand.Execute(null);

        flow.Stage.Should().Be(FlowStage.Incoming);
        flow.IncomingFiles.Select(file => file.Name).Should().Equal("a.pdf", "c.pdf");

        flow.FinishIncomingCommand.Execute(null);
        flow.FinishIncomingCommand.Execute(null);
        finished.Should().Be(1);
        File.Exists(first).Should().BeTrue("the customer's own files on the stick are never deleted");
        File.Exists(third).Should().BeTrue();
    }

    [Fact]
    public async Task No_more_files_are_chosen_than_the_panel_allows_at_once()
    {
        var (flow, kit) = await FlowAsync();
        var drive = Path.Combine(kit.Paths.Root, "stick");
        Directory.CreateDirectory(drive);
        for (var i = 0; i < 7; i++)
        {
            kit.Pdf(1, drive, $"{i}.pdf");
        }

        await flow.StartFromDriveAsync(new RemovableDrive(drive, "USB", 1, 1));
        foreach (var entry in flow.Entries.ToList())
        {
            flow.ToggleChosenCommand.Execute(entry);
        }

        flow.Entries.Count(entry => entry.Chosen.IsOn).Should().Be(flow.MaxFilesAtOnce);
        flow.Error.Should().Be(T("browse.tooManyChosen", flow.MaxFilesAtOnce));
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

    public void Dispose()
    {
        foreach (var kit in _kits)
        {
            kit.Dispose();
        }
    }
}
