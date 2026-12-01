using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using MediatR;

using Microsoft.Extensions.DependencyInjection;

using MongoDB.Driver;

using NeoPrint.Application.Localization;
using NeoPrint.Application.Supplies;
using NeoPrint.Domain.Admin;
using NeoPrint.Domain.Common;
using NeoPrint.Domain.Incidents;
using NeoPrint.Domain.Kiosks;
using NeoPrint.Domain.Supplies;
using NeoPrint.Infrastructure.Persistence;

using static NeoPrint.Api.IntegrationTests.PaymentTestKit;

namespace NeoPrint.Api.IntegrationTests;

/// <summary>
/// The supply module (plan sections 2.15, 9.9): a tray running low raises an
/// alert and a task for the kiosk's operator, the operator refills and
/// finishes it, the counter and the warehouse follow and the alert clears.
/// </summary>
/// <remarks>
/// The test host does not run the supply jobs by itself: a test runs the
/// evaluator, the forecast and the escalation when it means to. What follows a
/// paper movement by its event (<c>SupplyLevelChanged</c>) is waited for.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class SupplyFlowTests
{
    private const string OperatorPassword = "SupplyOperator!2026";

    private static readonly string[] OperatorPermissions =
    [
        Permissions.KiosksView, Permissions.SuppliesView, Permissions.PaperRefill,
        Permissions.ServiceTasksView, Permissions.ServiceTasksComplete, Permissions.InventoryView,
        Permissions.OperatorPanel, Permissions.PrintersView, Permissions.JobsView, Permissions.IncidentsView,
    ];

    private readonly NeoPrintApiFixture _fixture;

    public SupplyFlowTests(NeoPrintApiFixture fixture) => _fixture = fixture;

    private bool Skip => _fixture.Skipped;

    // -----------------------------------------------------------------------
    // Plan section 9.9, start to finish
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task Paper_running_low_alerts_gives_the_operator_a_task_and_a_refill_clears_it_all()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-flow");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);
        await using var panel = await RawHubConnection.ConnectAsync(_fixture, "admin", Token(operatorClient));
        var reams = await ItemAsync(admin, InventoryItemType.PaperA4Ream, stock: 10, minStock: 2, sheetsPerUnit: 500);

        (await RefillAsync(admin, kiosk.KioskId, "Exact", 205)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Step 1-2: a job takes the tray below 200.
        await PrintAsync(kiosk, sheets: 10);

        var warning = await EventuallyAsync(
            () => ActiveAlertsAsync(kiosk.KioskId), alerts => alerts.Count == 1, "the Warning alert after the job's sheets");
        warning[0].Level.Should().Be(SupplyAlertLevel.Warning);
        warning[0].Resource.Should().Be(SupplyResource.PaperA4);
        warning[0].Value.Should().Be(195);

        var task = await TaskAsync(warning[0].ServiceTaskId!.Value);
        task.Type.Should().Be(ServiceTaskType.RefillPaper);
        task.Source.Should().Be(ServiceTaskSource.AlertRule);
        task.Status.Should().Be(ServiceTaskStatus.Assigned);
        task.AssignedTo.Should().Be(operatorAccount.Id, "the kiosk's operator");
        task.Priority.Should().Be(TaskPriority.High, "the seeded rule's priority");

        // The operator's open panel hears both, and gets an e-mail about the task.
        var heard = await panel.ReadUntilAsync((target, _) => target == "ServiceTaskAssigned", TimeSpan.FromSeconds(15));
        heard.Should().Contain(item => item.Target == "SupplyAlertRaised" || item.Target == "ServiceTaskAssigned");
        heard[^1].Argument.GetProperty("assignedTo").GetGuid().Should().Be(operatorAccount.Id);

        var mail = _fixture.Services.GetRequiredService<CapturedEmails>().Latest(operatorAccount.Email);
        mail.Should().NotBeNull();
        mail!.Subject.Should().Contain("Kağız doldurmaq").And.Contain(kiosk.KioskCode);

        // Looking again changes nothing: one alert, one task.
        (await EvaluateAsync(kiosk.KioskId)).Should().Be(SupplyEvaluationResult.Nothing);
        (await ActiveAlertsAsync(kiosk.KioskId)).Should().ContainSingle();

        // Step 3: below 50 it is Critical, and so is the task.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 55)).StatusCode.Should().Be(HttpStatusCode.OK);
        await PrintAsync(kiosk, sheets: 10);

        var critical = await EventuallyAsync(
            () => ActiveAlertsAsync(kiosk.KioskId), alerts => alerts.Count == 1 && alerts[0].Level == SupplyAlertLevel.Critical, "the alert becoming Critical");
        critical[0].Id.Should().Be(warning[0].Id, "the same alert, another level");
        var urgent = await TaskAsync(task.Id);
        urgent.Priority.Should().Be(TaskPriority.Critical);
        NeoPrint.Application.Localization.Messages.WriteStored(urgent.Notes, "az").Should().Contain("45", "the note follows the level");

        // Step 4: the operator, from their phone.
        var mine = await operatorClient.GetFromJsonAsync<JsonElement>("/api/admin/service-tasks?mine=true&status=Assigned");
        mine.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == task.Id);

        (await operatorClient.PostAsync($"/api/admin/service-tasks/{task.Id}/start", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var done = await CompleteAsync(operatorClient, task.Id, new { refillMode = "Full", inventoryItemId = reams, quantity = 1, note = "Bir bağlama" });
        done.StatusCode.Should().Be(HttpStatusCode.OK, await done.Content.ReadAsStringAsync());

        var finished = await done.Content.ReadFromJsonAsync<JsonElement>();
        finished.GetProperty("status").GetString().Should().Be("Done");
        finished.GetProperty("completion").GetProperty("sheetsAdded").GetInt32().Should().Be(455);

        // Step 5: the counter is at its capacity, a ream has left the warehouse, the alert clears by itself.
        (await KioskAsync(kiosk.KioskId)).PaperStock["A4"].Current.Should().Be(500);

        var item = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/inventory/items")).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == reams);
        item.GetProperty("stock").GetDecimal().Should().Be(9);

        var movements = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/inventory/movements?itemId={reams}");
        var used = movements.GetProperty("items").EnumerateArray().First();
        used.GetProperty("type").GetString().Should().Be("UsedAtKiosk");
        used.GetProperty("quantity").GetDecimal().Should().Be(-1);
        used.GetProperty("taskId").GetGuid().Should().Be(task.Id);
        used.GetProperty("kioskId").GetGuid().Should().Be(kiosk.KioskId);

        await EventuallyAsync(() => ActiveAlertsAsync(kiosk.KioskId), alerts => alerts.Count == 0, "the alert clearing after the refill");

        var cleared = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/supply-alerts?active=false&kioskId={kiosk.KioskId}");
        cleared.GetProperty("items").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("clearedAt").ValueKind.Should().NotBe(JsonValueKind.Null);

        // Finishing it twice is refused: the tray is not filled a second time.
        (await CompleteAsync(operatorClient, task.Id, new { refillMode = "Full" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    // T-258: a kiosk that has just been installed has a counter nobody set. It is
    // not an empty tray: no alert, no task - until the first refill is recorded.
    [DockerFact]
    public async Task A_new_kiosks_counter_nobody_set_raises_nothing_until_the_first_refill_is_recorded()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        // Activated and nothing more: the tray has its capacity, and nobody has recorded a refill.
        using var kiosk = await TestKiosks.ActivatedAsync(_fixture, $"supply-unset-{Guid.NewGuid():N}"[..22]);
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);

        // A capacity, and a nought nobody counted.
        var tray = (await KioskAsync(kiosk.KioskId)).PaperStock["A4"];
        tray.Capacity.Should().BeGreaterThan(0);
        tray.Current.Should().Be(0);
        tray.IsCounted.Should().BeFalse();

        (await EvaluateAsync(kiosk.KioskId)).Should().Be(SupplyEvaluationResult.Nothing, "nought sheets is below every rule, and still nothing is said");
        (await ActiveAlertsAsync(kiosk.KioskId)).Should().BeEmpty();
        (await TasksOfAsync(kiosk.KioskId)).Should().BeEmpty("no task for a tray nobody has counted");

        // The forecast has nothing to say about it either, and opens no task.
        await SendAsync(new RunSupplyForecastCommand());
        (await TasksOfAsync(kiosk.KioskId)).Should().BeEmpty();

        // The panel is told the counter is not set - "Sayğac təyin edin" - in the tab and in the list.
        var supplies = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kiosk.KioskId}/supplies");
        supplies.GetProperty("paper").GetProperty("A4").GetProperty("counted").GetBoolean().Should().BeFalse();
        supplies.GetProperty("forecasts").EnumerateArray().Should().BeEmpty();

        var listed = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/kiosks")).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == kiosk.KioskId);
        listed.GetProperty("paperA4Counted").GetBoolean().Should().BeFalse();

        // The operator records what they put in: 30 sheets is below the Critical threshold, and now it counts.
        (await RefillAsync(operatorClient, kiosk.KioskId, "Exact", 30)).StatusCode.Should().Be(HttpStatusCode.OK);

        var alerts = await EventuallyAsync(
            () => ActiveAlertsAsync(kiosk.KioskId), found => found.Count == 1, "the alert once the counter is set");
        alerts[0].Level.Should().Be(SupplyAlertLevel.Critical);
        alerts[0].Value.Should().Be(30);
        (await TaskAsync(alerts[0].ServiceTaskId!.Value)).AssignedTo.Should().Be(operatorAccount.Id);

        var after = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kiosk.KioskId}/supplies");
        after.GetProperty("paper").GetProperty("A4").GetProperty("counted").GetBoolean().Should().BeTrue();
    }

    // T-264 (the owner, 2026-10-14): a counter nobody has set refuses no order. A day after the
    // kiosk was activated the panel is reminded - an incident of the least severity, once - and
    // it closes when the counter is set.
    [DockerFact]
    public async Task A_kiosk_with_a_counter_nobody_set_takes_orders_and_a_day_later_the_panel_is_reminded_once()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await TestKiosks.ActivatedAsync(_fixture, $"supply-open-{Guid.NewGuid():N}"[..22]);

        (await KioskAsync(kiosk.KioskId)).PaperStock["A4"].IsCounted.Should().BeFalse();

        // An order is taken, paid and printed: nought sheets is "unknown", not "empty".
        await PrintAsync(kiosk, 3);

        var tray = (await KioskAsync(kiosk.KioskId)).PaperStock["A4"];
        tray.Current.Should().Be(0, "there is nothing to count down from");
        tray.IsCounted.Should().BeFalse("printing is not counting");

        // Activated a moment ago: nobody is reminded yet.
        await EvaluateAsync(kiosk.KioskId);
        (await UncountedAsync(kiosk.KioskId)).Should().BeEmpty();

        // A day and an hour later.
        using (var scope = _fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<MongoContext>().KioskDevices.UpdateOneAsync(
                Builders<NeoPrint.Domain.Devices.KioskDevice>.Filter.Eq(device => device.Id, kiosk.DeviceId),
                Builders<NeoPrint.Domain.Devices.KioskDevice>.Update.Set(device => device.ActivatedAt, DateTime.UtcNow.AddHours(-25)));
        }

        await EvaluateAsync(kiosk.KioskId);

        var reminder = (await UncountedAsync(kiosk.KioskId)).Should().ContainSingle().Subject;
        reminder.Status.Should().Be(IncidentStatus.Open);
        reminder.Severity.Should().Be(IncidentSeverity.Medium, "the least there is: below what is e-mailed by default");
        reminder.KioskId.Should().Be(kiosk.KioskId);
        NeoPrint.Application.Localization.Messages.WriteStored(reminder.Details, "az").Should().Contain(kiosk.KioskCode).And.Contain("A4");

        // The sweep looks again and says nothing new.
        await SendAsync(new EvaluateAllSuppliesCommand());
        (await UncountedAsync(kiosk.KioskId)).Should().ContainSingle();

        // Somebody closes it without counting the tray: they are not told again every five minutes.
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/incidents/{reminder.Id}/resolve", new { note = "Sabah sayılacaq" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await EvaluateAsync(kiosk.KioskId);
        (await UncountedAsync(kiosk.KioskId)).Should().ContainSingle().Which.Status.Should().Be(IncidentStatus.Resolved);
    }

    [DockerFact]
    public async Task The_reminder_about_an_unset_counter_closes_when_the_counter_is_set()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await TestKiosks.ActivatedAsync(_fixture, $"supply-count-{Guid.NewGuid():N}"[..22]);

        using (var scope = _fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<MongoContext>().KioskDevices.UpdateOneAsync(
                Builders<NeoPrint.Domain.Devices.KioskDevice>.Filter.Eq(device => device.Id, kiosk.DeviceId),
                Builders<NeoPrint.Domain.Devices.KioskDevice>.Update.Set(device => device.ActivatedAt, DateTime.UtcNow.AddHours(-25)));
        }

        await EvaluateAsync(kiosk.KioskId);
        (await UncountedAsync(kiosk.KioskId)).Should().ContainSingle().Which.Status.Should().Be(IncidentStatus.Open);

        // Every tray the kiosk has is counted - full, so no alert comes of it.
        foreach (var (paper, stock) in (await KioskAsync(kiosk.KioskId)).PaperStock.Where(tray => tray.Value.Capacity > 0))
        {
            (await SendAsync(admin, HttpMethod.Post, $"/api/admin/kiosks/{kiosk.KioskId}/paper/refill", new { paper, mode = "Full", sheets = 0 }))
                .StatusCode.Should().Be(HttpStatusCode.OK, $"{paper} holds {stock.Capacity}");
        }

        var closed = await EventuallyAsync(
            () => UncountedAsync(kiosk.KioskId), found => found.All(incident => incident.Status == IncidentStatus.Resolved), "the reminder closing by itself");
        closed.Should().ContainSingle();
        NeoPrint.Application.Localization.Messages.WriteStored(closed[0].Resolution, "az").Should().Contain("təyin edildi");
    }

    // T-263: found on the development stack - the task of a kiosk whose device had been taken
    // away ten hours before was still waiting for its operator. The five-minute sweep only
    // visited kiosks that are served, and the branch that ends a kiosk's alerts is for the
    // ones that are not.
    [DockerFact]
    public async Task A_kiosk_that_loses_its_device_has_its_alert_and_its_unstarted_task_ended_by_the_sweep()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var gone = await ReadyKioskAsync(_fixture, "supply-gone");
        using var started = await ReadyKioskAsync(_fixture, "supply-gone-started");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(gone.KioskId, started.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);

        foreach (var kiosk in new[] { gone, started })
        {
            (await RefillAsync(admin, kiosk.KioskId, "Exact", 20)).StatusCode.Should().Be(HttpStatusCode.OK);
            await EventuallyAsync(() => ActiveAlertsAsync(kiosk.KioskId), alerts => alerts.Count == 1, "the Critical alert");
        }

        var waiting = (await ActiveAlertsAsync(gone.KioskId))[0].ServiceTaskId!.Value;
        var underWay = (await ActiveAlertsAsync(started.KioskId))[0].ServiceTaskId!.Value;
        (await operatorClient.PostAsync($"/api/admin/service-tasks/{underWay}/start", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Both kiosks lose their devices: no supply movement will ever come from them again.
        foreach (var kiosk in new[] { gone, started })
        {
            var revoke = await admin.PostAsJsonAsync($"/api/admin/devices/{kiosk.DeviceId}/revoke", new { reason = "Taken away" });
            revoke.IsSuccessStatusCode.Should().BeTrue(await revoke.Content.ReadAsStringAsync());
        }

        // The five-minute sweep.
        await SendAsync(new EvaluateAllSuppliesCommand());

        (await ActiveAlertsAsync(gone.KioskId)).Should().BeEmpty("a kiosk without a device has nothing to refill");
        (await ActiveAlertsAsync(started.KioskId)).Should().BeEmpty();

        var ended = await TaskAsync(waiting);
        ended.Status.Should().Be(ServiceTaskStatus.Cancelled, "nobody had started it, and there is nothing left to do");
        NeoPrint.Application.Localization.Messages.WriteStored(ended.CancelReason, "az").Should().Contain("cihaz", "it says why - and not that the level recovered");

        (await TaskAsync(underWay)).Status.Should().Be(ServiceTaskStatus.InProgress, "one an operator is at stays theirs to finish");

        // Looking again changes nothing.
        await SendAsync(new EvaluateAllSuppliesCommand());
        (await TaskAsync(waiting)).Status.Should().Be(ServiceTaskStatus.Cancelled);
    }

    // T-260: the kiosk has no operator. The task waits in the pool, and those who hand tasks out are told.
    [DockerFact]
    public async Task A_task_the_system_can_give_to_nobody_waits_in_the_pool_and_those_who_hand_tasks_out_are_told()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-nobody");
        var (elsewhere, elsewhereClient) = await OperatorAsync(KioskScope.Only(Guid.NewGuid()));
        using var _client = elsewhereClient;
        await using var _others = await OnlyTheseOperatorsAsync(elsewhere.Id);
        var emails = _fixture.Services.GetRequiredService<CapturedEmails>();
        var superAdmin = NeoPrintApiFixture.SeedAdminEmail;

        (await RefillAsync(admin, kiosk.KioskId, "Exact", 40)).StatusCode.Should().Be(HttpStatusCode.OK);

        var alerts = await EventuallyAsync(
            () => ActiveAlertsAsync(kiosk.KioskId), found => found.Count == 1, "the Critical alert");
        var task = await TaskAsync(alerts[0].ServiceTaskId!.Value);

        task.Status.Should().Be(ServiceTaskStatus.Open, "the pool: nobody looks after this kiosk");
        task.AssignedTo.Should().BeNull("it is not given to the SuperAdmin, who is not an operator");

        var told = emails.Sent.Where(mail => mail.Subject.Contains(kiosk.KioskCode, StringComparison.Ordinal)
                                             && mail.Subject.Contains("təyin edilməyib", StringComparison.Ordinal)).ToList();
        told.Should().Contain(mail => string.Equals(mail.To, superAdmin, StringComparison.OrdinalIgnoreCase), "the SuperAdmin hands tasks out and sees every kiosk");
        told.Should().NotContain(mail => string.Equals(mail.To, elsewhere.Email, StringComparison.OrdinalIgnoreCase), "an operator of another kiosk is not asked");
        told.First().HtmlBody.Should().Contain("operator tapılmadı");

        // Said once: looking again, and the level falling further, send no second notice.
        (await EvaluateAsync(kiosk.KioskId)).Should().Be(SupplyEvaluationResult.Nothing);
        emails.Sent.Count(mail => mail.Subject.Contains(kiosk.KioskCode, StringComparison.Ordinal)
                                  && mail.Subject.Contains("təyin edilməyib", StringComparison.Ordinal)
                                  && string.Equals(mail.To, superAdmin, StringComparison.OrdinalIgnoreCase))
            .Should().Be(1);

        // The administrator gives it to an operator they have put on the kiosk: the operator is told as usual.
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _operatorClient = operatorClient;
        var assigned = await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{task.Id}/assign", new { assignTo = operatorAccount.Id });
        assigned.StatusCode.Should().Be(HttpStatusCode.OK, await assigned.Content.ReadAsStringAsync());
        emails.Latest(operatorAccount.Email)!.Subject.Should().Contain("yeni tapşırıq");
    }

    [DockerFact]
    public async Task A_level_that_recovers_without_the_task_clears_the_alert_and_the_task_nobody_started()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-recover");

        (await RefillAsync(admin, kiosk.KioskId, "Exact", 120)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EvaluateAsync(kiosk.KioskId)).Raised.Should().BeLessThanOrEqualTo(1);

        var alert = (await ActiveAlertsAsync(kiosk.KioskId)).Should().ContainSingle().Subject;
        var taskId = alert.ServiceTaskId!.Value;

        // An administrator fills the tray from the panel; nobody touched the task.
        (await RefillAsync(admin, kiosk.KioskId, "Full", 0)).StatusCode.Should().Be(HttpStatusCode.OK);
        await EvaluateAsync(kiosk.KioskId);

        (await ActiveAlertsAsync(kiosk.KioskId)).Should().BeEmpty();

        var task = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/service-tasks/{taskId}");
        task.GetProperty("status").GetString().Should().Be("Cancelled");
        task.GetProperty("cancelReason").GetString().Should().Contain("həddən yuxarı", "the stored reason is written for the reader");
    }

    // -----------------------------------------------------------------------
    // Rules
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task A_rule_for_a_kiosk_replaces_the_global_one_there_and_nowhere_else()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var special = await ReadyKioskAsync(_fixture, "supply-rule-own");
        using var ordinary = await ReadyKioskAsync(_fixture, "supply-rule-global");

        (await RefillAsync(admin, special.KioskId, "Exact", 150)).EnsureSuccessStatusCode();
        (await RefillAsync(admin, ordinary.KioskId, "Exact", 150)).EnsureSuccessStatusCode();

        // A small kiosk: 150 sheets is plenty there.
        var created = await SendAsync(admin, HttpMethod.Post, "/api/admin/supply-rules", Rule("Kiçik kiosk", "PaperA4", "Sheets", 100, 20, kioskIds: [special.KioskId]));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var ruleId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        try
        {
            await EvaluateAsync(special.KioskId);
            await EvaluateAsync(ordinary.KioskId);

            (await ActiveAlertsAsync(special.KioskId)).Should().BeEmpty("its own rule warns below 100");
            (await ActiveAlertsAsync(ordinary.KioskId)).Should().ContainSingle("the global rule warns below 200");

            // Below its own threshold it alerts too, by its own rule.
            (await RefillAsync(admin, special.KioskId, "Exact", 90)).EnsureSuccessStatusCode();
            await EvaluateAsync(special.KioskId);

            (await ActiveAlertsAsync(special.KioskId)).Should().ContainSingle().Which.RuleId.Should().Be(ruleId);
        }
        finally
        {
            (await admin.DeleteAsync($"/api/admin/supply-rules/{ruleId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        // Its rule gone, the kiosk is judged by the global one again: 90 is below 200 - still an alert, by that rule.
        var after = (await ActiveAlertsAsync(special.KioskId)).Should().ContainSingle().Subject;
        after.Level.Should().Be(SupplyAlertLevel.Warning);

        var audits = await AuditActionsAsync(ruleId);
        audits.Should().Contain(["supplyRules.create", "supplyRules.delete"]);
    }

    [DockerFact]
    public async Task A_rule_that_could_never_fire_is_refused_and_only_those_with_the_right_may_write_one()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        var (_, operatorClient) = await OperatorAsync(KioskScope.Everything());
        using var _client = operatorClient;

        async Task<HttpStatusCode> CreateAsync(object rule) => (await SendAsync(admin, HttpMethod.Post, "/api/admin/supply-rules", rule)).StatusCode;

        (await CreateAsync(Rule("Tərsinə", "PaperA4", "Sheets", 50, 200))).Should().Be(HttpStatusCode.BadRequest, "the warning threshold is below the critical one");
        (await CreateAsync(Rule(" ", "PaperA4", "Sheets", 200, 50))).Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(Rule("Toner vərəqlə", "Toner", "Sheets", 200, 50))).Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(Rule("Çox faiz", "Toner", "Percent", 150, 3))).Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(Rule("Bilinməyən", "Ink", "Percent", 15, 3))).Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(Rule("Kanalsız", "PaperA4", "Sheets", 200, 50, channels: []))).Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(Rule("Olmayan kiosk", "PaperA4", "Sheets", 200, 50, kioskIds: [Guid.NewGuid()]))).Should().Be(HttpStatusCode.NotFound);

        // An operator reads the rules and writes none.
        (await operatorClient.GetAsync("/api/admin/supply-rules")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(operatorClient, HttpMethod.Post, "/api/admin/supply-rules", Rule("Operatorun", "PaperA4", "Sheets", 200, 50)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var seeded = await admin.GetFromJsonAsync<JsonElement>("/api/admin/supply-rules");
        seeded.EnumerateArray().Should().Contain(rule => rule.GetProperty("resource").GetString() == "PaperA4" && rule.GetProperty("isGlobal").GetBoolean())
            .And.Contain(rule => rule.GetProperty("resource").GetString() == "Toner");
    }

    // -----------------------------------------------------------------------
    // Toner
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task A_toner_the_printer_reports_low_alerts_and_a_changed_cartridge_clears_it()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-toner");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);
        var cartridges = await ItemAsync(admin, InventoryItemType.Toner, stock: 3, minStock: 1, models: ["Color LaserJet Pro M454"]);

        await TonerAsync(kiosk, 40);
        (await EvaluateAsync(kiosk.KioskId)).Should().Be(SupplyEvaluationResult.Nothing);

        await TonerAsync(kiosk, 12);
        (await EvaluateAsync(kiosk.KioskId)).Raised.Should().Be(1);

        var alert = (await ActiveAlertsAsync(kiosk.KioskId)).Should().ContainSingle().Subject;
        alert.Resource.Should().Be(SupplyResource.Toner);
        alert.Variant.Should().Be("Black Cartridge", "a colour given as a code says nothing; the supply's name does");
        alert.Unit.Should().Be(SupplyUnit.Percent);
        alert.Level.Should().Be(SupplyAlertLevel.Warning);

        var task = await TaskAsync(alert.ServiceTaskId!.Value);
        task.Type.Should().Be(ServiceTaskType.ReplaceToner);
        task.AssignedTo.Should().Be(operatorAccount.Id);

        await TonerAsync(kiosk, 2);
        (await EvaluateAsync(kiosk.KioskId)).Changed.Should().Be(1);
        (await TaskAsync(task.Id)).Priority.Should().Be(TaskPriority.Critical);

        // "Toner dəyişdirildi": the panel offers what fits the printer.
        var fitting = await operatorClient.GetFromJsonAsync<JsonElement>(
            $"/api/admin/inventory/items?type=Toner&printerModel={Uri.EscapeDataString("Color LaserJet Pro M454dn")}");
        fitting.EnumerateArray().Should().Contain(item => item.GetProperty("id").GetGuid() == cartridges);

        (await operatorClient.GetFromJsonAsync<JsonElement>("/api/admin/inventory/items?type=Toner&printerModel=Canon"))
            .EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetGuid() == cartridges);

        (await operatorClient.PostAsync($"/api/admin/service-tasks/{task.Id}/start", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CompleteAsync(operatorClient, task.Id, new { inventoryItemId = cartridges, quantity = 1 })).StatusCode.Should().Be(HttpStatusCode.OK);

        // The change is written down next to the paper movements ...
        var supplies = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kiosk.KioskId}/supplies");
        supplies.GetProperty("events").EnumerateArray()
            .Should().Contain(row => row.GetProperty("type").GetString() == "Replaced" && row.GetProperty("resource").GetString() == "Toner:Black Cartridge");

        // ... and the alert stays until the printer itself reports the new cartridge.
        (await ActiveAlertsAsync(kiosk.KioskId)).Should().ContainSingle("the level is the printer's to report");

        await TonerAsync(kiosk, 100);
        (await EvaluateAsync(kiosk.KioskId)).Cleared.Should().Be(1);
        (await ActiveAlertsAsync(kiosk.KioskId)).Should().BeEmpty();

        supplies = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kiosk.KioskId}/supplies");
        supplies.GetProperty("levels").EnumerateArray()
            .Should().Contain(level => level.GetProperty("resource").GetString() == "Toner" && level.GetProperty("percent").GetInt32() == 100);
    }

    // -----------------------------------------------------------------------
    // Service tasks
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task A_task_goes_to_the_operator_with_the_least_to_do_and_waits_in_the_pool_when_there_is_none()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var first = await ReadyKioskAsync(_fixture, "supply-assign-1");
        using var second = await ReadyKioskAsync(_fixture, "supply-assign-2");
        using var nobodys = await ReadyKioskAsync(_fixture, "supply-assign-3");

        var (busy, busyClient) = await OperatorAsync(KioskScope.Only(first.KioskId, second.KioskId));
        var (free, freeClient) = await OperatorAsync(KioskScope.Only(second.KioskId));
        using var _busyClient = busyClient;
        using var _freeClient = freeClient;
        await using var _others = await OnlyTheseOperatorsAsync(busy.Id, free.Id);

        // The first kiosk has one operator: the task is theirs.
        var one = await CreateTaskAsync(admin, first.KioskId, "Cleaning");
        one.GetProperty("status").GetString().Should().Be("Assigned");
        one.GetProperty("assignedTo").GetGuid().Should().Be(busy.Id);
        one.GetProperty("source").GetString().Should().Be("Manual");

        // The second has two; the one with nothing to do gets it.
        var two = await CreateTaskAsync(admin, second.KioskId, "PrinterRepair", priority: "High");
        two.GetProperty("assignedTo").GetGuid().Should().Be(free.Id);

        // Nobody looks after the third: the pool. The SuperAdmin sees every kiosk and is not an operator.
        var three = await CreateTaskAsync(admin, nobodys.KioskId, "Other");
        three.GetProperty("status").GetString().Should().Be("Open");
        three.TryGetProperty("assignedTo", out _).Should().BeFalse("nobody's");

        // An administrator hands a task on, and can only give it to somebody who may do it there.
        var taskOne = one.GetProperty("id").GetGuid();
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskOne}/assign", new { assignTo = free.Id }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "the first kiosk is outside that operator's scope");

        var taskTwo = two.GetProperty("id").GetGuid();
        var handedOn = await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskTwo}/assign", new { assignTo = busy.Id });
        handedOn.StatusCode.Should().Be(HttpStatusCode.OK, await handedOn.Content.ReadAsStringAsync());
        (await handedOn.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("assignedTo").GetGuid().Should().Be(busy.Id);

        // The one it was taken from cannot start it any more; the pool's task is for whoever sees its kiosk.
        (await freeClient.PostAsync($"/api/admin/service-tasks/{taskTwo}/start", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await freeClient.PostAsync($"/api/admin/service-tasks/{three.GetProperty("id").GetGuid()}/start", null))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "the third kiosk is not theirs to see");

        // An operator neither opens, nor assigns, nor cancels.
        (await SendAsync(busyClient, HttpMethod.Post, "/api/admin/service-tasks", new { kioskId = first.KioskId, type = "Cleaning" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(busyClient, HttpMethod.Post, $"/api/admin/service-tasks/{taskOne}/cancel", new { reason = "istəmirəm" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // An administrator rewrites a task that is still to be done; an operator does not.
        var edited = await SendAsync(admin, HttpMethod.Put, $"/api/admin/service-tasks/{taskOne}", new { priority = "Low", notes = "Tələsik deyil", dueAt = DateTime.UtcNow.AddDays(2) });
        edited.StatusCode.Should().Be(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        (await edited.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("priority").GetString().Should().Be("Low");
        (await SendAsync(admin, HttpMethod.Put, $"/api/admin/service-tasks/{taskOne}", new { priority = "Urgent" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(busyClient, HttpMethod.Put, $"/api/admin/service-tasks/{taskOne}", new { priority = "High" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Cancelling needs a reason, and says who did it.
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskOne}/cancel", new { reason = " " }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var cancelled = await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskOne}/cancel", new { reason = "Kiosk köçürülür" });
        (await cancelled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Cancelled");
        (await AuditActionsAsync(taskOne)).Should().Contain(["serviceTasks.create", "serviceTasks.update", "serviceTasks.cancel"]);
        (await SendAsync(admin, HttpMethod.Put, $"/api/admin/service-tasks/{taskOne}", new { priority = "High" })).StatusCode.Should().Be(HttpStatusCode.Conflict, "a cancelled task is over");

        // The list an operator sees is their kiosks'.
        var seen = await freeClient.GetFromJsonAsync<JsonElement>("/api/admin/service-tasks?pageSize=100");
        seen.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("kioskId").GetGuid())
            .Should().OnlyContain(id => id == second.KioskId);
    }

    [DockerFact]
    public async Task A_critical_task_nobody_starts_is_put_before_the_administrators_once()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-escalate");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);

        var task = await CreateTaskAsync(admin, kiosk.KioskId, "PrinterRepair", priority: "Critical");
        var taskId = task.GetProperty("id").GetGuid();

        // Not yet: it has only just become Critical.
        await SendAsync(new EscalateOverdueServiceTasksCommand());
        (await OverdueAsync(taskId)).Should().BeEmpty();

        // Two hours later, still not started (the default wait is one hour).
        using (var scope = _fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<MongoContext>().ServiceTasks.UpdateOneAsync(
                Builders<ServiceTask>.Filter.Eq(t => t.Id, taskId),
                Builders<ServiceTask>.Update.Set(t => t.CriticalSince, DateTime.UtcNow.AddHours(-2)));
        }

        (await SendAsync(new EscalateOverdueServiceTasksCommand())).Should().BeGreaterThanOrEqualTo(1);

        var incident = (await OverdueAsync(taskId)).Should().ContainSingle().Subject;
        incident.Severity.Should().Be(IncidentSeverity.High);
        incident.KioskId.Should().Be(kiosk.KioskId);
        incident.Open.Should().BeTrue();
        (await TaskAsync(taskId)).EscalatedAt.Should().NotBeNull();

        // The next run does not say it again.
        await SendAsync(new EscalateOverdueServiceTasksCommand());
        (await OverdueAsync(taskId)).Should().ContainSingle();

        // Started: the incident is over.
        (await operatorClient.PostAsync($"/api/admin/service-tasks/{taskId}/start", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await OverdueAsync(taskId)).Should().ContainSingle().Which.Open.Should().BeFalse();
    }

    // -----------------------------------------------------------------------
    // Forecast
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task A_tray_that_will_run_out_soon_gets_its_task_before_any_threshold_is_crossed()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "supply-forecast");

        // 500 sheets in the tray, 800 a day for two weeks: well above the 200
        // of the rule, and empty in fifteen hours - inside the day the forecast looks ahead.
        using (var scope = _fixture.Services.CreateScope())
        {
            var now = DateTime.UtcNow;
            await scope.ServiceProvider.GetRequiredService<MongoContext>().SupplyEvents.InsertManyAsync(
                Enumerable.Range(0, SupplyForecaster.Days).Select(day => new SupplyEvent
                {
                    KioskId = kiosk.KioskId,
                    Resource = "PaperA4",
                    Type = SupplyEventType.JobPrinted,
                    Delta = -800,
                    Before = 1300,
                    After = 500,
                    At = now.AddDays(-day).AddMinutes(-1),
                    DedupKey = $"forecast-test:{Guid.NewGuid():N}",
                }));
        }

        var supplies = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kiosk.KioskId}/supplies");
        var forecast = supplies.GetProperty("forecasts").EnumerateArray().Single(row => row.GetProperty("resource").GetString() == "PaperA4");

        forecast.GetProperty("perDay").GetDecimal().Should().BeApproximately(800, 60);
        forecast.GetProperty("runsOutAt").GetDateTime().Should().BeCloseTo(DateTime.UtcNow.AddHours(15), TimeSpan.FromHours(3));
        supplies.GetProperty("alerts").GetArrayLength().Should().Be(0, "no threshold is crossed");

        (await SendAsync(new RunSupplyForecastCommand())).Should().BeGreaterThanOrEqualTo(1);

        var tasks = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/service-tasks?kioskId={kiosk.KioskId}");
        var task = tasks.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;

        task.GetProperty("type").GetString().Should().Be("RefillPaper");
        task.GetProperty("source").GetString().Should().Be("Forecast");
        task.GetProperty("priority").GetString().Should().Be("Normal");
        task.GetProperty("notes").GetString().Should().Contain("A4 kağız").And.Contain("proqnoza görə");
        task.GetProperty("dueAt").ValueKind.Should().NotBe(JsonValueKind.Null);

        // An hour later the forecast is the same: still one task.
        await SendAsync(new RunSupplyForecastCommand());
        (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/service-tasks?kioskId={kiosk.KioskId}"))
            .GetProperty("total").GetInt64().Should().Be(1);

        // And when the tray then falls below its rule, the alert takes the same task and makes it urgent.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 40)).EnsureSuccessStatusCode();
        await EvaluateAsync(kiosk.KioskId);

        var alert = (await ActiveAlertsAsync(kiosk.KioskId)).Should().ContainSingle().Subject;
        alert.ServiceTaskId.Should().Be(task.GetProperty("id").GetGuid());
        (await TaskAsync(alert.ServiceTaskId!.Value)).Priority.Should().Be(TaskPriority.Critical);
    }

    // -----------------------------------------------------------------------
    // The warehouse
    // -----------------------------------------------------------------------

    // -----------------------------------------------------------------------
    // The operator panel (plan section 8B, T-211)
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task An_operator_sees_a_card_for_each_of_their_kiosks_the_ones_that_need_somebody_first()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var fine = await ReadyKioskAsync(_fixture, "operator-fine");
        using var low = await ReadyKioskAsync(_fixture, "operator-low");
        using var fresh = await TestKiosks.ActivatedAsync(_fixture, $"operator-new-{Guid.NewGuid():N}"[..22]);
        using var theirs = await ReadyKioskAsync(_fixture, "operator-theirs");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(fine.KioskId, low.KioskId, fresh.KioskId));
        using var _client = operatorClient;
        await using var _others = await OnlyTheseOperatorsAsync(operatorAccount.Id);

        // The kiosk that needs nothing has both its trays counted: an A3 tray nobody has counted asks for its counter too.
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/kiosks/{fine.KioskId}/paper/refill", new { paper = "A3", mode = "Full", sheets = 0 }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // One kiosk is nearly out of paper: a Critical alert and a task for its operator.
        (await RefillAsync(admin, low.KioskId, "Exact", 20)).StatusCode.Should().Be(HttpStatusCode.OK);
        await EventuallyAsync(() => ActiveAlertsAsync(low.KioskId), alerts => alerts.Count == 1, "the alert of the kiosk that is low");

        var cards = (await operatorClient.GetFromJsonAsync<JsonElement>("/api/admin/operator/kiosks")).EnumerateArray().ToList();

        cards.Select(card => card.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([fine.KioskId, low.KioskId, fresh.KioskId], "the kiosks in the account's scope and no other");
        var order = string.Join(", ", cards.Select(card => $"{card.GetProperty("status").GetString()}:{card.GetProperty("attention").GetInt32()}:{card.GetProperty("openIncidents").GetInt32()}:{card.GetProperty("openTasks").GetInt32()}"));
        cards[0].GetProperty("id").GetGuid().Should().Be(low.KioskId, "the one with a Critical alert is first ({0})", order);
        cards[^1].GetProperty("id").GetGuid().Should().Be(fine.KioskId, "the one that needs nothing is last ({0}; fine={1})", order, fine.KioskCode + "/" + string.Join(",", cards.Select(card => card.GetProperty("code").GetString())));

        var lowCard = cards[0];
        lowCard.GetProperty("alerts").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("level").GetString().Should().Be("Critical");
        lowCard.GetProperty("openTasks").GetInt32().Should().Be(1);
        lowCard.GetProperty("paper").GetProperty("A4").GetProperty("current").GetInt32().Should().Be(20);
        lowCard.GetProperty("attention").GetInt32().Should().BeGreaterThan(cards[1].GetProperty("attention").GetInt32());

        // The newly installed one asks for its counter, without an alert (T-258).
        var freshCard = cards.Single(card => card.GetProperty("id").GetGuid() == fresh.KioskId);
        freshCard.GetProperty("paper").GetProperty("A4").GetProperty("counted").GetBoolean().Should().BeFalse();
        freshCard.GetProperty("alerts").EnumerateArray().Should().BeEmpty();
        freshCard.GetProperty("attention").GetInt32().Should().BeGreaterThan(0);

        cards[^1].GetProperty("attention").GetInt32().Should().Be(0);

        // The short detail: the card, and what is open for the kiosk.
        var detail = await operatorClient.GetFromJsonAsync<JsonElement>($"/api/admin/operator/kiosks/{low.KioskId}");
        detail.GetProperty("kiosk").GetProperty("code").GetString().Should().Be(low.KioskCode);
        detail.GetProperty("tasks").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("assignedTo").GetGuid().Should().Be(operatorAccount.Id);

        // Another kiosk is not theirs to look at, and the panel is not for an account without its permission.
        (await operatorClient.GetAsync($"/api/admin/operator/kiosks/{theirs.KioskId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var (_, plainClient) = await AccountAsync(KioskScope.Everything(), Permissions.KiosksView, Permissions.SuppliesView);
        using var _plain = plainClient;
        (await plainClient.GetAsync("/api/admin/operator/kiosks")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [DockerFact]
    public async Task A_card_leaves_out_what_the_account_may_not_read()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "operator-partial");
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 20)).StatusCode.Should().Be(HttpStatusCode.OK);
        await EventuallyAsync(() => ActiveAlertsAsync(kiosk.KioskId), alerts => alerts.Count == 1, "the alert");

        // The panel and the kiosks, and nothing else: no supplies, no tasks, no incidents, no orders.
        var (_, client) = await AccountAsync(KioskScope.Only(kiosk.KioskId), Permissions.OperatorPanel, Permissions.KiosksView);
        using var _client = client;

        var card = (await client.GetFromJsonAsync<JsonElement>("/api/admin/operator/kiosks")).EnumerateArray().Single();

        card.GetProperty("status").GetString().Should().NotBeNullOrEmpty("the kiosk itself is theirs to see");
        card.GetProperty("alerts").EnumerateArray().Should().BeEmpty("supplies.view is not theirs");
        card.GetProperty("paper").EnumerateObject().Should().BeEmpty();
        card.GetProperty("openTasks").GetInt32().Should().Be(0, "service.tasks.view is not theirs");
        card.GetProperty("openIncidents").GetInt32().Should().Be(0);
        card.GetProperty("queueLength").GetInt32().Should().Be(0);
    }

    [DockerFact]
    public async Task A_refill_and_a_changed_cartridge_take_what_they_used_from_the_warehouse()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "operator-refill");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        var reams = await ItemAsync(admin, InventoryItemType.PaperA4Ream, stock: 4, minStock: 0, sheetsPerUnit: 500);
        var toner = await ItemAsync(admin, InventoryItemType.Toner, stock: 2, minStock: 0);

        (await RefillAsync(admin, kiosk.KioskId, "Exact", 100)).StatusCode.Should().Be(HttpStatusCode.OK);

        // "Kağız doldur": two reams, both written off the warehouse in the same step.
        var refill = await SendAsync(operatorClient, HttpMethod.Post, $"/api/admin/kiosks/{kiosk.KioskId}/paper/refill",
            new { paper = "A4", mode = "Full", sheets = 0, inventoryItemId = reams, quantity = 2 });
        refill.StatusCode.Should().Be(HttpStatusCode.OK, await refill.Content.ReadAsStringAsync());
        (await StockAsync(admin, reams)).Should().Be(2);

        // More than the shelf holds: neither the tray nor the shelf moves.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 100)).StatusCode.Should().Be(HttpStatusCode.OK);
        var tooMany = await SendAsync(operatorClient, HttpMethod.Post, $"/api/admin/kiosks/{kiosk.KioskId}/paper/refill",
            new { paper = "A4", mode = "Full", sheets = 0, inventoryItemId = reams, quantity = 5 });
        tooMany.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await StockAsync(admin, reams)).Should().Be(2);
        (await KioskAsync(kiosk.KioskId)).PaperStock["A4"].Current.Should().Be(100, "the refill was one transaction with the warehouse");

        // "Toner dəyişdirildi": written among the kiosk's movements, one cartridge off the shelf.
        var replaced = await SendAsync(operatorClient, HttpMethod.Post, $"/api/admin/kiosks/{kiosk.KioskId}/supplies/replaced",
            new { resource = "Toner", variant = "Black Cartridge", inventoryItemId = toner, quantity = 1, note = "Köhnəsi bitmişdi" });
        replaced.StatusCode.Should().Be(HttpStatusCode.OK, await replaced.Content.ReadAsStringAsync());

        var events = (await replaced.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("events").EnumerateArray().ToList();
        events[0].GetProperty("type").GetString().Should().Be("Replaced");
        events[0].GetProperty("resource").GetString().Should().Be("Toner:Black Cartridge");
        events[0].GetProperty("by").GetGuid().Should().Be(operatorAccount.Id);
        (await StockAsync(admin, toner)).Should().Be(1);
        (await AuditActionsAsync(kiosk.KioskId)).Should().Contain("supplies.replaced");

        // Paper is filled, not replaced.
        (await SendAsync(operatorClient, HttpMethod.Post, $"/api/admin/kiosks/{kiosk.KioskId}/supplies/replaced", new { resource = "PaperA4" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [DockerFact]
    public async Task A_refill_without_a_count_takes_the_reams_its_sheets_come_to_and_a_shelf_under_its_minimum_says_so_at_once()
    {
        if (Skip) { return; }

        // T-520: the reams that leave the warehouse follow from the sheets that went in.
        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "refill-reams");
        var (operatorAccount, operatorClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _client = operatorClient;
        var reams = await ItemAsync(admin, InventoryItemType.PaperA4Ream, stock: 5, minStock: 4, sheetsPerUnit: 500);
        var paper = $"/api/admin/kiosks/{kiosk.KioskId}/paper/refill";

        // 120 sheets in the tray, "Tam doldur" of a 500 tray: 380 sheets - one ream opened.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 120)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(admin, HttpMethod.Post, paper, new { paper = "A4", mode = "Full", sheets = 0, inventoryItemId = reams }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await StockAsync(admin, reams)).Should().Be(4);
        (await LowStockAsync(reams)).Should().NotContain(incident => incident.Open, "four is not below the minimum of four");

        // A full tray filled again grows by nothing: nothing leaves the shelf.
        (await SendAsync(admin, HttpMethod.Post, paper, new { paper = "A4", mode = "Full", sheets = 0, inventoryItemId = reams }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await StockAsync(admin, reams)).Should().Be(4);

        // A task finished with a refill and no count: the same sum. 499 of 500 is one sheet - still a ream opened,
        // and the shelf falls under its minimum: the incident is open without waiting for the hourly sweep.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 499)).StatusCode.Should().Be(HttpStatusCode.OK);
        var task = await CreateTaskAsync(admin, kiosk.KioskId, "RefillPaper");
        var taskId = task.GetProperty("id").GetGuid();

        // Handed to this test's operator: the automatic choice may fall on another test's operator running alongside.
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskId}/assign", new { assignTo = operatorAccount.Id }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await operatorClient.PostAsync($"/api/admin/service-tasks/{taskId}/start", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var done = await CompleteAsync(operatorClient, taskId, new { refillMode = "Full", inventoryItemId = reams });
        done.StatusCode.Should().Be(HttpStatusCode.OK, await done.Content.ReadAsStringAsync());
        (await done.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("completion").GetProperty("quantity").GetDecimal().Should().Be(1);
        (await StockAsync(admin, reams)).Should().Be(3);
        (await LowStockAsync(reams)).Should().ContainSingle(incident => incident.Open, "three is below four - at once, not at the hourly sweep");

        // The count the operator says wins over the sum: 200 sheets would be one ream, they took two.
        (await RefillAsync(admin, kiosk.KioskId, "Exact", 0)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(admin, HttpMethod.Post, paper, new { paper = "A4", mode = "Add", sheets = 200, inventoryItemId = reams, quantity = 2 }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await StockAsync(admin, reams)).Should().Be(1, "the operator said two");
    }

    [DockerFact]
    public async Task An_operator_takes_a_task_from_the_pool_and_stock_from_the_shelf_in_their_own_name()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        using var kiosk = await ReadyKioskAsync(_fixture, "operator-accept");
        var (first, firstClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        var (_, secondClient) = await OperatorAsync(KioskScope.Only(kiosk.KioskId));
        using var _first = firstClient;
        using var _second = secondClient;
        await using var _others = await OnlyTheseOperatorsAsync(first.Id);

        // A task put back into the pool by the administrator.
        var created = await CreateTaskAsync(admin, kiosk.KioskId, "Cleaning");
        var taskId = created.GetProperty("id").GetGuid();
        (await SendAsync(admin, HttpMethod.Post, $"/api/admin/service-tasks/{taskId}/assign", new { assignTo = (Guid?)null }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // "Qəbul et": theirs now, and not started yet.
        var accepted = await firstClient.PostAsync($"/api/admin/service-tasks/{taskId}/accept", null);
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        var mine = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        mine.GetProperty("status").GetString().Should().Be("Assigned");
        mine.GetProperty("assignedTo").GetGuid().Should().Be(first.Id);

        // Again changes nothing; somebody else's is refused.
        (await firstClient.PostAsync($"/api/admin/service-tasks/{taskId}/accept", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await secondClient.PostAsync($"/api/admin/service-tasks/{taskId}/accept", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AuditActionsAsync(taskId)).Should().Contain("serviceTasks.accept");

        // "Özümə götürürəm": three reams off the shelf, in the operator's name.
        var reams = await ItemAsync(admin, InventoryItemType.PaperA4Ream, stock: 5, minStock: 0, sheetsPerUnit: 500);
        var taken = await SendAsync(firstClient, HttpMethod.Post, $"/api/admin/inventory/items/{reams}/take", new { quantity = 3, note = "Maşına" });
        taken.StatusCode.Should().Be(HttpStatusCode.OK, await taken.Content.ReadAsStringAsync());
        (await StockAsync(admin, reams)).Should().Be(2);

        var movement = (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/inventory/movements?itemId={reams}"))
            .GetProperty("items").EnumerateArray().First();
        movement.GetProperty("type").GetString().Should().Be("IssueToOperator");
        movement.GetProperty("by").GetGuid().Should().Be(first.Id);

        // Not more than there is, and not by an account without the operator panel.
        (await SendAsync(firstClient, HttpMethod.Post, $"/api/admin/inventory/items/{reams}/take", new { quantity = 3 }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var (_, plainClient) = await AccountAsync(KioskScope.Everything(), Permissions.InventoryView);
        using var _plain = plainClient;
        (await SendAsync(plainClient, HttpMethod.Post, $"/api/admin/inventory/items/{reams}/take", new { quantity = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [DockerFact]
    public async Task The_warehouse_counts_by_movements_refuses_what_it_does_not_have_and_says_when_it_runs_low()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);
        var (_, operatorClient) = await OperatorAsync(KioskScope.Everything());
        using var _client = operatorClient;

        var sku = $"TEST-{Guid.NewGuid():N}"[..20];
        var created = await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/items", Item(sku, "Paper A3, 500", "PaperA3Ream", minStock: 4));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var itemId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // The same code twice is one item too many.
        (await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/items", Item(sku, "Another", "PaperA3Ream")))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/items", Item("", "No code", "PaperA3Ream")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/items", Item($"X-{Guid.NewGuid():N}"[..12], "Bad type", "Staples")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        async Task<HttpResponseMessage> MoveAsync(HttpClient client, string type, decimal quantity)
            => await SendAsync(client, HttpMethod.Post, "/api/admin/inventory/movements", new { itemId, type, quantity, note = "test" });

        // New, with nothing on the shelf: below its minimum from the start.
        await SendAsync(new CheckInventoryLowStockCommand());
        (await LowStockAsync(itemId)).Should().ContainSingle().Which.Open.Should().BeTrue();

        (await MoveAsync(admin, "Purchase", 10)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LowStockAsync(itemId)).Should().ContainSingle().Which.Open.Should().BeFalse("ten is above the minimum of four");

        (await MoveAsync(admin, "UsedAtKiosk", 11)).StatusCode.Should().Be(HttpStatusCode.Conflict, "there are ten");
        (await MoveAsync(admin, "Purchase", 0)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MoveAsync(admin, "Purchase", -2)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MoveAsync(admin, "Stolen", 1)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await MoveAsync(admin, "IssueToOperator", 5)).StatusCode.Should().Be(HttpStatusCode.OK);
        var low = await MoveAsync(admin, "WriteOff", 2);
        var item = await low.Content.ReadFromJsonAsync<JsonElement>();

        item.GetProperty("stock").GetDecimal().Should().Be(3);
        item.GetProperty("isLow").GetBoolean().Should().BeTrue();

        // Said at once, not an hour later - and once, as a High incident about no kiosk.
        var incidents = await LowStockAsync(itemId);
        incidents.Count(incident => incident.Open).Should().Be(1);
        incidents.Single(incident => incident.Open).Severity.Should().Be(IncidentSeverity.High);
        incidents.Single(incident => incident.Open).KioskId.Should().BeNull();

        await SendAsync(new CheckInventoryLowStockCommand());
        (await LowStockAsync(itemId)).Count(incident => incident.Open).Should().Be(1);

        // A recount finds two more than the book says.
        (await MoveAsync(admin, "Adjustment", 2)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LowStockAsync(itemId)).Should().NotContain(incident => incident.Open, "five is not below four");

        var movements = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/inventory/movements?itemId={itemId}");
        movements.GetProperty("total").GetInt64().Should().Be(4);
        movements.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("quantity").GetDecimal())
            .Should().Equal(2, -2, -5, 10);

        // An operator reads the warehouse and moves nothing by hand.
        (await operatorClient.GetAsync("/api/admin/inventory/items")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await MoveAsync(operatorClient, "Purchase", 1)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [DockerFact]
    public async Task An_item_is_made_with_what_is_on_the_shelf_as_its_first_purchase_and_a_unit_that_is_a_word()
    {
        if (Skip) { return; }

        using var admin = await TestKiosks.SuperAdminAsync(_fixture);

        // T-323: the quantity was typed into the unit and the table read "0 20".
        var numeric = new { sku = $"U-{Guid.NewGuid():N}"[..16], name = "Twenty", type = "PaperA4Ream", compatiblePrinterModels = Array.Empty<string>(), unit = "20", sheetsPerUnit = 500, minStock = 1, location = "Anbar", isActive = true };
        var refused = await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/items", numeric);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("rəqəm yox");

        var sku = $"I-{Guid.NewGuid():N}"[..16];
        var created = await SendAsync(
            admin,
            HttpMethod.Post,
            "/api/admin/inventory/items",
            new { sku, name = "A4, 500", type = "PaperA4Ream", compatiblePrinterModels = Array.Empty<string>(), unit = "bağlama", sheetsPerUnit = 500, minStock = 1, location = "Anbar", isActive = true, initialStock = 20 });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());

        var item = await created.Content.ReadFromJsonAsync<JsonElement>();
        var itemId = item.GetProperty("id").GetGuid();
        item.GetProperty("stock").GetDecimal().Should().Be(20);
        item.GetProperty("unit").GetString().Should().Be(InventoryUnits.Ream, "a known unit is kept as its code and read in the reader's language");
        item.GetProperty("isLow").GetBoolean().Should().BeFalse();

        var movement = (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/inventory/movements?itemId={itemId}")).GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        movement.GetProperty("type").GetString().Should().Be("Purchase");
        movement.GetProperty("quantity").GetDecimal().Should().Be(20);
        movement.GetProperty("note").GetString().Should().Be(Messages.Write(new UserMessage(InventoryHandlers.InitialStockNote), "az"), "the note the system wrote reads in the reader's language");

        using var scope = _fixture.Services.CreateScope();
        var actions = await scope.ServiceProvider.GetRequiredService<MongoContext>().AuditLogs
            .Find(entry => entry.EntityId == itemId.ToString()).Project(entry => entry.Action).ToListAsync();
        actions.Should().BeEquivalentTo(["inventory.items.create", "inventory.movements.create"]);

        // Below the minimum from the first moment: said at once.
        var empty = await SendAsync(
            admin,
            HttpMethod.Post,
            "/api/admin/inventory/items",
            new { sku = $"E-{Guid.NewGuid():N}"[..16], name = "Toner", type = "Toner", compatiblePrinterModels = Array.Empty<string>(), unit = "ədəd", sheetsPerUnit = (int?)null, minStock = 1, location = "", isActive = true, initialStock = 0 });
        var emptyId = (await empty.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await LowStockAsync(emptyId)).Should().ContainSingle().Which.Open.Should().BeTrue();
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static object Rule(
        string name, string resource, string unit, decimal warning, decimal critical, Guid[]? kioskIds = null, string[]? channels = null)
        => new
        {
            name,
            kioskIds = kioskIds ?? [],
            resource,
            resourceVariant = (string?)null,
            unit,
            warningThreshold = warning,
            criticalThreshold = critical,
            channels = channels ?? ["AdminPanel", "OperatorPanel"],
            createServiceTask = true,
            taskPriority = "High",
            isActive = true,
        };

    private static object Item(string sku, string name, string type, decimal minStock = 0, int? sheetsPerUnit = 500, string[]? models = null)
        => new { sku, name, type, compatiblePrinterModels = models ?? [], unit = "bağlama", sheetsPerUnit, minStock, location = "Anbar", isActive = true };

    private async Task<Guid> ItemAsync(
        HttpClient admin, InventoryItemType type, decimal stock, decimal minStock, int? sheetsPerUnit = null, string[]? models = null)
    {
        var created = await SendAsync(
            admin, HttpMethod.Post, "/api/admin/inventory/items", Item($"T-{Guid.NewGuid():N}"[..18], $"Test {type}", type.ToString(), minStock, sheetsPerUnit, models));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        (await SendAsync(admin, HttpMethod.Post, "/api/admin/inventory/movements", new { itemId = id, type = "Purchase", quantity = stock }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        return id;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> RefillAsync(HttpClient admin, Guid kioskId, string mode, int sheets)
        => SendAsync(admin, HttpMethod.Post, $"/api/admin/kiosks/{kioskId}/paper/refill", new { paper = "A4", mode, sheets });

    private static Task<HttpResponseMessage> CompleteAsync(HttpClient client, Guid taskId, object body)
        => SendAsync(client, HttpMethod.Post, $"/api/admin/service-tasks/{taskId}/complete", body);

    private static async Task<JsonElement> CreateTaskAsync(HttpClient admin, Guid kioskId, string type, string? priority = null)
    {
        var created = await SendAsync(admin, HttpMethod.Post, "/api/admin/service-tasks", new { kioskId, type, priority, notes = "Test tapşırığı" });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());

        return await created.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>A paid order that prints this many sheets: the tray's counter falls by them.</summary>
    private async Task PrintAsync(TestKiosk kiosk, int sheets)
    {
        var (jobId, _, _) = await PaidBankJobAsync(_fixture, kiosk, pages: sheets);

        await ReportAsync(kiosk.Client, jobId, "Printing");
        await ReportAsync(kiosk.Client, jobId, "Completed", sides: sheets, sheets: sheets);
    }

    /// <summary>The kiosk's selected printer says how much black toner it has.</summary>
    private static async Task TonerAsync(TestKiosk kiosk, int percent)
    {
        var response = await kiosk.Client.PostAsJsonAsync("/api/kiosks/me/printers/telemetry", new
        {
            printers = new[]
            {
                new
                {
                    name = "Test printer",
                    manufacturer = "HP",
                    model = "Color LaserJet Pro M454dn",
                    state = "idle",
                    stateReasons = Array.Empty<string>(),
                    online = true,
                    supplies = new object[]
                    {
                        new { name = "Black Cartridge", type = "toner", color = "#000000", levelPercent = percent },
                        new { name = "Imaging Drum", type = "drum" },
                    },
                    trays = new[] { new { name = "Tray 1", media = "A4", levelPercent = 60 } },
                    lifetimePages = 48_213L,
                    spoolerJobs = Array.Empty<object>(),
                },
            },
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private async Task<TResult> SendAsync<TResult>(IRequest<TResult> request)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private Task<SupplyEvaluationResult> EvaluateAsync(Guid kioskId) => SendAsync(new EvaluateKioskSuppliesCommand(kioskId));

    private async Task<List<SupplyAlert>> ActiveAlertsAsync(Guid kioskId)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().SupplyAlerts
            .Find(alert => alert.KioskId == kioskId && alert.Active).ToListAsync();
    }

    private static async Task<decimal> StockAsync(HttpClient admin, Guid itemId)
        => (await admin.GetFromJsonAsync<JsonElement>("/api/admin/inventory/items?includeInactive=true")).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == itemId)
            .GetProperty("stock").GetDecimal();

    private async Task<List<ServiceTask>> TasksOfAsync(Guid kioskId)
    {
        using var scope = _fixture.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<MongoContext>().ServiceTasks.Find(task => task.KioskId == kioskId).ToListAsync();
    }

    private async Task<ServiceTask> TaskAsync(Guid id)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().ServiceTasks.Find(task => task.Id == id).SingleAsync();
    }

    private async Task<Kiosk> KioskAsync(Guid id)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().Kiosks.Find(kiosk => kiosk.Id == id).SingleAsync();
    }

    private async Task<List<Incident>> UncountedAsync(Guid kioskId)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().Incidents
            .Find(incident => incident.DedupKey == SupplyEvaluationHandlers.UncountedKey(kioskId)).ToListAsync();
    }

    private async Task<List<Incident>> OverdueAsync(Guid taskId)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().Incidents
            .Find(incident => incident.DedupKey == ServiceTaskHandlers.OverdueKey(taskId)).ToListAsync();
    }

    private async Task<List<Incident>> LowStockAsync(Guid itemId)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MongoContext>().Incidents
            .Find(incident => incident.DedupKey == InventoryHandlers.LowStockKey(itemId)).ToListAsync();
    }

    private async Task<List<string>> AuditActionsAsync(Guid entityId)
    {
        using var scope = _fixture.Services.CreateScope();
        var id = entityId.ToString();

        return await scope.ServiceProvider.GetRequiredService<MongoContext>().AuditLogs
            .Find(entry => entry.EntityId == id).Project(entry => entry.Action).ToListAsync();
    }

    private static string Token(HttpClient client) => client.DefaultRequestHeaders.Authorization!.Parameter!;

    /// <summary>An operator: an account that sees these kiosks, finishes tasks and does not hand them out - signed in.</summary>
    private Task<(AdminUser Account, HttpClient Client)> OperatorAsync(KioskScope kioskScope)
        => AccountAsync(kioskScope, OperatorPermissions);

    /// <summary>An account with one new role of exactly these permissions and this kiosk scope, signed in.</summary>
    private async Task<(AdminUser Account, HttpClient Client)> AccountAsync(KioskScope kioskScope, params string[] permissions)
    {
        using var superAdmin = await TestKiosks.SuperAdminAsync(_fixture);
        var role = await superAdmin.PostAsJsonAsync("/api/admin/roles", new
        {
            name = $"Supply operator {Guid.NewGuid():N}",
            description = "Created by the integration tests.",
            permissions,
        });
        role.StatusCode.Should().Be(HttpStatusCode.OK, await role.Content.ReadAsStringAsync());

        using var scope = _fixture.Services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<AdminUser>>();

        var account = new AdminUser
        {
            Email = $"supply.{Guid.NewGuid():N}@neoprint.test",
            FullName = "Supply operator",
            RoleIds = [(await role.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()],
            KioskScope = kioskScope,
            IsActive = true,
        };
        account.PasswordHash = hasher.HashPassword(account, OperatorPassword);

        await scope.ServiceProvider.GetRequiredService<MongoContext>().AdminUsers.InsertOneAsync(account);

        var client = _fixture.CreateApiClient();
        var login = await client.PostAsJsonAsync("/api/auth/admin/login", new { email = account.Email, password = OperatorPassword });
        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString());

        return (account, client);
    }

    /// <summary>
    /// For the length of a test, these are the only operators there are: every
    /// other account that could be given a task - the development operator,
    /// the ones other tests made - is switched off, and switched on again at
    /// the end. Who gets a task is then the test's to say.
    /// </summary>
    private async Task<IAsyncDisposable> OnlyTheseOperatorsAsync(params Guid[] keep)
    {
        using var scope = _fixture.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<MongoContext>();
        var desk = scope.ServiceProvider.GetRequiredService<ServiceTaskDesk>();
        var others = new List<Guid>();

        foreach (var admin in await context.AdminUsers.Find(admin => admin.IsActive).ToListAsync())
        {
            // Asked about a kiosk that does not exist: only an account that sees every kiosk can do it there,
            // and for the scoped ones of other tests their own kiosks are not this test's.
            if (!keep.Contains(admin.Id) && await desk.CanDoAsync(admin.Id, Guid.Empty, CancellationToken.None))
            {
                others.Add(admin.Id);
            }
        }

        await SetActiveAsync(context, others, active: false);

        return new Restore(async () =>
        {
            using var again = _fixture.Services.CreateScope();
            await SetActiveAsync(again.ServiceProvider.GetRequiredService<MongoContext>(), others, active: true);
        });
    }

    private static Task SetActiveAsync(MongoContext context, List<Guid> admins, bool active)
        => admins.Count == 0
            ? Task.CompletedTask
            : context.AdminUsers.UpdateManyAsync(
                Builders<AdminUser>.Filter.In(admin => admin.Id, admins), Builders<AdminUser>.Update.Set(admin => admin.IsActive, active));

    private sealed class Restore(Func<Task> restore) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await restore();
    }
}
