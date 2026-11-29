using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using MongoDB.Driver;

using NeoPrint.Application.Abstractions;
using NeoPrint.Domain.Common;
using NeoPrint.Domain.Kiosks;
using NeoPrint.Infrastructure.Persistence;

namespace NeoPrint.Api.IntegrationTests;

/// <summary>
/// What a kiosk fetches once it is activated, and how it reports in
/// (plan sections 7.9, 7.11, 6).
/// </summary>
/// <remarks>
/// The kiosk application is a universal build, so everything that makes it this
/// kiosk comes from the configuration endpoint. These use the same requests the
/// application makes, signing the challenge with a key pair generated here.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class KioskConfigTests
{
    private readonly NeoPrintApiFixture _fixture;

    public KioskConfigTests(NeoPrintApiFixture fixture) => _fixture = fixture;

    private bool Skip => _fixture.Skipped;

    /// <summary>A device with its own key pair, as the kiosk application has.</summary>
    private sealed class FakeDevice : IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

        public string Sign(string nonce)
            => Convert.ToBase64String(_key.SignData(
                System.Text.Encoding.UTF8.GetBytes(nonce),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

        public object Fingerprint(string hostname) => new
        {
            hostname,
            os = "Linux",
            osVersion = "6.1",
            machineId = Guid.NewGuid().ToString("n"),
            macAddresses = new[] { "aa:bb:cc:dd:ee:ff" },
            cpu = "Test CPU",
            ramGb = 8,
            screenResolution = "1920x1080",
        };

        public void Dispose() => _key.Dispose();
    }

    private static object NewKiosk(string name, string? printer = null) => new
    {
        name,
        lat = 40.3793,
        lng = 49.8486,
        address = "Bakı",
        defaultLanguage = "az",
        paperCapacityA4 = 500,
        paperCapacityA3 = 250,
        adminPin = "135790",
    };

    private async Task<HttpClient> SuperAdminAsync()
    {
        var client = _fixture.CreateApiClient();

        var login = await client.PostAsJsonAsync("/api/auth/admin/login", new
        {
            email = NeoPrintApiFixture.SeedAdminEmail,
            password = NeoPrintApiFixture.SeedAdminPassword,
        });

        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());

        var body = await login.Content.ReadFromJsonAsync<JsonElement>();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", body.GetProperty("accessToken").GetString());

        return client;
    }

    /// <summary>Registers a device, activates it, and returns a kiosk client.</summary>
    private async Task<(HttpClient Kiosk, Guid DeviceId, Guid KioskId, string KioskCode)>
        ActivatedKioskAsync(string hostname, string? printerName = null)
    {
        using var anonymous = _fixture.CreateApiClient();
        using var device = new FakeDevice();

        var printers = printerName is null
            ? Array.Empty<object>()
            :
            [
                new
                {
                    name = printerName,
                    driverName = "Test driver",
                    isOnline = true,
                    color = true,
                    duplex = true,
                    a3 = false,
                },
            ];

        var register = await anonymous.PostAsJsonAsync("/api/devices/register", new
        {
            publicKey = device.PublicKey,
            fingerprint = device.Fingerprint(hostname),
            platform = "Linux",
            appVersion = "0.1.0",
            agentVersion = "0.1.0",
            printers,
        });

        register.StatusCode.Should().Be(HttpStatusCode.OK, await register.Content.ReadAsStringAsync());

        var deviceId = (await register.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("deviceId").GetGuid();

        using var admin = await SuperAdminAsync();

        var activate = await admin.PostAsJsonAsync($"/api/admin/devices/{deviceId}/activate", new
        {
            newKiosk = NewKiosk($"Config test {hostname}"),
            selectedPrinterName = printerName,
        });

        activate.StatusCode.Should().Be(HttpStatusCode.OK, await activate.Content.ReadAsStringAsync());

        var activated = await activate.Content.ReadFromJsonAsync<JsonElement>();

        // The device signs a challenge for its kiosk token, as the application
        // does on start.
        var challenge = await anonymous.PostAsJsonAsync("/api/devices/challenge", new { deviceId });
        var nonce = (await challenge.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("nonce").GetString()!;

        var token = await anonymous.PostAsJsonAsync("/api/devices/token", new
        {
            deviceId,
            nonce,
            signature = device.Sign(nonce),
        });

        var issued = await token.Content.ReadFromJsonAsync<JsonElement>();
        issued.GetProperty("tokenType").GetString().Should().Be("kiosk");

        var kiosk = _fixture.CreateApiClient();
        kiosk.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issued.GetProperty("accessToken").GetString());

        return (
            kiosk,
            deviceId,
            activated.GetProperty("kioskId").GetGuid(),
            activated.GetProperty("kioskCode").GetString()!);
    }

    // -----------------------------------------------------------------------
    // Configuration
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task An_activated_kiosk_fetches_its_own_configuration()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, kioskCode) = await ActivatedKioskAsync("config-basic", "HP LaserJet");
        using var _client = kiosk;

        var config = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");

        config.GetProperty("kioskId").GetGuid().Should().Be(kioskId);
        config.GetProperty("code").GetString().Should().Be(kioskCode);
        config.GetProperty("defaultLanguage").GetString().Should().Be("az");
        config.GetProperty("selectedPrinter").GetString().Should().Be("HP LaserJet");

        // Limits fall back to the platform defaults when the kiosk has none
        // (plan section 2.2).
        config.GetProperty("maxFileSizeMb").GetInt32().Should().Be(50);
        config.GetProperty("maxPages").GetInt32().Should().Be(200);
        config.GetProperty("queueDisplayLimit").GetInt32().Should().Be(5);

        // The paper counters the activation set up.
        config.GetProperty("paperStock").GetProperty("A4").GetProperty("capacity").GetInt32()
            .Should().Be(500);

        // And what the kiosk needs to decide it may keep working offline
        // (plan section 7.3).
        config.GetProperty("cacheTtlHours").GetInt32().Should().Be(24);
        config.GetProperty("heartbeatSeconds").GetInt32().Should().Be(15);
    }

    [DockerFact]
    public async Task The_configuration_carries_the_admin_pin_only_as_a_hash()
    {
        if (Skip) { return; }

        var (kiosk, _, _, _) = await ActivatedKioskAsync("config-pin", "HP LaserJet");
        using var _client = kiosk;

        var raw = await kiosk.GetStringAsync("/api/kiosks/me/config");

        // The PIN itself never leaves the server; the kiosk compares against
        // the hash (plan sections 7.1, 2.13).
        raw.Should().NotContain("135790");

        var config = JsonSerializer.Deserialize<JsonElement>(raw);
        var hash = config.GetProperty("adminPinHash").GetString();

        hash.Should().NotBeNullOrWhiteSpace();
        hash.Should().NotContain("135790");
    }

    [DockerFact]
    public async Task The_configuration_carries_no_backend_secret()
    {
        if (Skip) { return; }

        var (kiosk, _, _, _) = await ActivatedKioskAsync("config-secrets", "HP LaserJet");
        using var _client = kiosk;

        var raw = await kiosk.GetStringAsync("/api/kiosks/me/config");

        // A kiosk is an untrusted edge device: no signing key, no storage
        // credential, no SMTP password (docs/SECURITY_THREAT_MODEL.md).
        //
        // A secret would arrive as a field of that name, so the names are
        // what is searched - at every depth. Searching the whole text for
        // three letters fails by chance: the salt of the PIN hash is random
        // base64, and one day it reads "...jwT0aYTW..." (T-250).
        using var document = JsonDocument.Parse(raw);
        var names = PropertyNames(document.RootElement).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        names.Should().NotBeEmpty();

        foreach (var forbidden in new[] { "signingKey", "jwt", "secret", "roleId", "kek", "smtp", "redis", "mongo", "amqp", "password", "privateKey" })
        {
            names.Should().NotContain(
                name => name.Contains(forbidden, StringComparison.OrdinalIgnoreCase), $"the configuration has no field about \"{forbidden}\"");
        }

        // And no connection string as a value, whatever its field is called.
        foreach (var scheme in new[] { "mongodb://", "mongodb+srv://", "redis://", "amqp://", "amqps://", "smtp://" })
        {
            raw.Should().NotContainEquivalentOf(scheme);
        }
    }

    /// <summary>Every property name in a JSON document, at any depth.</summary>
    private static IEnumerable<string> PropertyNames(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    yield return property.Name;

                    foreach (var inner in PropertyNames(property.Value))
                    {
                        yield return inner;
                    }
                }

                break;

            case JsonValueKind.Array:
                foreach (var inner in element.EnumerateArray().SelectMany(PropertyNames))
                {
                    yield return inner;
                }

                break;
        }
    }

    [DockerFact]
    public async Task The_configuration_says_which_features_are_on_for_this_kiosk()
    {
        if (Skip) { return; }

        var (kiosk, _, _, _) = await ActivatedKioskAsync("config-features", "HP LaserJet");
        using var _client = kiosk;

        var config = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");

        // Evaluated for this kiosk rather than sent as raw flag definitions,
        // so the kiosk does not have to know the rollout rules.
        config.GetProperty("features").EnumerateObject().Should().NotBeEmpty();

        foreach (var feature in config.GetProperty("features").EnumerateObject())
        {
            feature.Value.ValueKind.Should().BeOneOf(JsonValueKind.True, JsonValueKind.False);
        }
    }

    [DockerFact]
    public async Task The_camera_reaches_only_a_kiosk_it_is_turned_on_for_with_a_key_the_kiosk_cannot_open()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("config-camera", "HP LaserJet");
        using var _client = kiosk;
        using var admin = await SuperAdminAsync();

        // Off by default (T-482): no camera section, so the kiosk records nothing.
        var off = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");
        off.GetProperty("features").GetProperty("kiosk_camera").GetBoolean().Should().BeFalse();
        (off.TryGetProperty("camera", out var none) && none.ValueKind != JsonValueKind.Null).Should().BeFalse();

        // Turned on for this kiosk alone.
        var flag = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/features"))
            .EnumerateArray().Single(item => item.GetProperty("key").GetString() == "kiosk_camera");
        var on = await admin.PutAsJsonAsync("/api/admin/features/kiosk_camera", new
        {
            defaultEnabled = false,
            rolloutPercent = flag.GetProperty("rolloutPercent").GetInt32(),
            kioskOverrides = new Dictionary<string, bool> { [kioskId.ToString()] = true },
            userAllowlist = Array.Empty<Guid>(),
        });
        on.StatusCode.Should().Be(HttpStatusCode.OK, await on.Content.ReadAsStringAsync());

        try
        {
            var config = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");
            var camera = config.GetProperty("camera");

            camera.GetProperty("mode").GetString().Should().Be("Activity");
            camera.GetProperty("retentionDays").GetInt32().Should().Be(2);
            camera.GetProperty("maxDiskGb").GetInt32().Should().Be(20);
            camera.GetProperty("resolution").GetString().Should().Be("1280x720");
            camera.GetProperty("fps").GetInt32().Should().Be(10);
            camera.GetProperty("quality").GetString().Should().Be("Medium");

            // The same key on every read; the kiosk seals with it.
            var keyId = camera.GetProperty("keyId").GetString()!;
            (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("camera").GetProperty("keyId").GetString()
                .Should().Be(keyId);

            using var publicKey = RSA.Create();
            publicKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(camera.GetProperty("publicKey").GetString()!), out _);

            var video = RandomNumberGenerator.GetBytes(50_000);
            using var sealedSegment = new MemoryStream();
            await NeoPrint.Crypto.CameraSegmentCipher.EncryptAsync(new MemoryStream(video), sealedSegment, keyId, publicKey);

            // Only the backend opens it, with the private key it keeps.
            using var scope = _fixture.Services.CreateScope();
            var keys = scope.ServiceProvider.GetRequiredService<NeoPrint.Application.Kiosks.ICameraKeys>();
            using var privateKey = await keys.OpenPrivateKeyAsync(keyId);
            privateKey.Should().NotBeNull();

            sealedSegment.Position = 0;
            using var opened = new MemoryStream();
            await NeoPrint.Crypto.CameraSegmentCipher.DecryptAsync(sealedSegment, opened, _ => privateKey);
            opened.ToArray().Should().Equal(video);

            // And what is kept is the private key sealed, not the key itself.
            var stored = await scope.ServiceProvider.GetRequiredService<MongoContext>().CameraKeys
                .Find(key => key.KeyId == keyId).SingleAsync();
            stored.KekId.Should().NotBeNullOrEmpty();
            var pkcs8 = privateKey!.ExportPkcs8PrivateKey();
            stored.EncryptedPrivateKey.AsSpan().IndexOf(pkcs8.AsSpan(0, 64)).Should().Be(-1);
        }
        finally
        {
            await admin.PutAsJsonAsync("/api/admin/features/kiosk_camera", new
            {
                defaultEnabled = false,
                rolloutPercent = flag.GetProperty("rolloutPercent").GetInt32(),
                kioskOverrides = new Dictionary<string, bool>(),
                userAllowlist = Array.Empty<Guid>(),
            });
        }
    }

    [DockerFact]
    public async Task A_kiosks_camera_minutes_reach_the_file_server_the_panel_chose_once_each_and_go_when_their_time_is_up()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("camera-archive", "HP LaserJet");
        using var _client = kiosk;
        using var admin = await SuperAdminAsync();

        async Task<HttpStatusCode> SaveAsync(string key, string value)
            => (await admin.PutAsJsonAsync("/api/admin/settings", new { values = new Dictionary<string, string> { [key] = value } })).StatusCode;

        var providers = await admin.GetFromJsonAsync<JsonElement>("/api/admin/storage/providers");
        var primary = providers.EnumerateArray().Single(p => p.GetProperty("role").GetString() == "Primary").GetProperty("id").GetString()!;

        var flag = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/features"))
            .EnumerateArray().Single(item => item.GetProperty("key").GetString() == "kiosk_camera");
        async Task FlagAsync(Dictionary<string, bool> overrides) => (await admin.PutAsJsonAsync("/api/admin/features/kiosk_camera", new
        {
            defaultEnabled = false,
            rolloutPercent = flag.GetProperty("rolloutPercent").GetInt32(),
            kioskOverrides = overrides,
            userAllowlist = Array.Empty<Guid>(),
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        await FlagAsync(new Dictionary<string, bool> { [kioskId.ToString()] = true });
        (await SaveAsync("Camera.ArchiveProvider", "not-a-provider")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.ArchiveRetentionDays", "366")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.ArchiveProvider", primary)).Should().Be(HttpStatusCode.OK);

        try
        {
            var camera = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("camera");
            camera.GetProperty("archive").GetBoolean().Should().BeTrue("the panel chose a file server for every kiosk");

            using var publicKey = RSA.Create();
            publicKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(camera.GetProperty("publicKey").GetString()!), out _);
            using var sealedMinute = new MemoryStream();
            await NeoPrint.Crypto.CameraSegmentCipher.EncryptAsync(
                new MemoryStream(RandomNumberGenerator.GetBytes(20_000)), sealedMinute, camera.GetProperty("keyId").GetString()!, publicKey);
            var bytes = sealedMinute.ToArray();

            var start = DateTime.UtcNow.AddMinutes(-3);
            start = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute, 0, DateTimeKind.Utc);
            var url = $"/api/kiosks/me/camera/segments?start={start:yyyy-MM-ddTHH:mm:ssZ}&seconds=60";

            var first = await kiosk.PostAsync(url, new ByteArrayContent(bytes));
            first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
            (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("alreadyStored").GetBoolean().Should().BeFalse();

            // Sent again - a lost answer, a restart: nothing written twice.
            var again = await kiosk.PostAsync(url, new ByteArrayContent(bytes));
            (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("alreadyStored").GetBoolean().Should().BeTrue();

            using var scope = _fixture.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<MongoContext>();
            var stored = await context.CameraSegments.Find(segment => segment.KioskId == kioskId).ToListAsync();
            stored.Should().ContainSingle();
            stored[0].ProviderId.Should().Be(Guid.Parse(primary));
            stored[0].ExpiresAt.Should().Be(start.AddDays(30));

            // On the server exactly as the kiosk sealed it.
            var store = scope.ServiceProvider.GetRequiredService<NeoPrint.Application.Kiosks.ICameraArchiveStore>();
            await using (var read = await store.OpenReadAsync(stored[0].ProviderId, stored[0].Key))
            using (var copy = new MemoryStream())
            {
                await read.CopyToAsync(copy);
                copy.ToArray().Should().Equal(bytes);
            }

            // Something that is not a sealed minute is not kept.
            var later = await kiosk.PostAsync(
                $"/api/kiosks/me/camera/segments?start={start.AddMinutes(1):yyyy-MM-ddTHH:mm:ssZ}&seconds=60", new ByteArrayContent("hello"u8.ToArray()));
            later.StatusCode.Should().Be(HttpStatusCode.Conflict);

            // This one kiosk keeps its minutes to itself.
            (await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/camera-archive", new { target = "elsewhere" })).StatusCode
                .Should().Be(HttpStatusCode.BadRequest);
            var off = await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/camera-archive", new { target = "off" });
            off.StatusCode.Should().Be(HttpStatusCode.OK, await off.Content.ReadAsStringAsync());
            (await off.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cameraArchive").GetString().Should().Be("off");
            (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("camera").GetProperty("archive").GetBoolean()
                .Should().BeFalse();
            var refused = await kiosk.PostAsync(
                $"/api/kiosks/me/camera/segments?start={start.AddMinutes(2):yyyy-MM-ddTHH:mm:ssZ}&seconds=60", new ByteArrayContent(bytes));
            refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("camera.archiveOff");

            // Its time up: gone from the server and from the list.
            await context.CameraSegments.UpdateOneAsync(
                segment => segment.Id == stored[0].Id, Builders<CameraSegment>.Update.Set(segment => segment.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            (await sender.Send(new NeoPrint.Application.Kiosks.PurgeExpiredCameraSegmentsCommand())).Should().BeGreaterThanOrEqualTo(1);
            (await context.CameraSegments.Find(segment => segment.KioskId == kioskId).AnyAsync()).Should().BeFalse();
            var gone = async () => { await using var _ = await store.OpenReadAsync(stored[0].ProviderId, stored[0].Key); };
            await gone.Should().ThrowAsync<Exception>();
        }
        finally
        {
            await SaveAsync("Camera.ArchiveProvider", "");
            await FlagAsync([]);
        }
    }

    [DockerFact]
    public async Task The_camera_settings_keep_to_their_limits()
    {
        if (Skip) { return; }

        using var admin = await SuperAdminAsync();

        async Task<HttpStatusCode> SaveAsync(string key, string value)
            => (await admin.PutAsJsonAsync("/api/admin/settings", new { values = new Dictionary<string, string> { [key] = value } })).StatusCode;

        // Two days by default, a month at most (the owner's limits).
        (await SaveAsync("Camera.RetentionDays", "32")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.RetentionDays", "0")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.Mode", "Sometimes")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.Resolution", "4000x3000")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.Fps", "60")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.Quality", "Ultra")).Should().Be(HttpStatusCode.BadRequest);
        (await SaveAsync("Camera.Quality", "Low")).Should().Be(HttpStatusCode.OK);
        (await SaveAsync("Camera.Quality", "Medium")).Should().Be(HttpStatusCode.OK);

        (await SaveAsync("Camera.RetentionDays", "31")).Should().Be(HttpStatusCode.OK);
        (await SaveAsync("Camera.Mode", "Continuous")).Should().Be(HttpStatusCode.OK);

        // Back to the defaults: the settings are shared by the collection.
        (await SaveAsync("Camera.RetentionDays", "2")).Should().Be(HttpStatusCode.OK);
        (await SaveAsync("Camera.Mode", "Activity")).Should().Be(HttpStatusCode.OK);
    }

    [DockerFact]
    public async Task A_kiosk_with_no_printer_yet_is_still_configured()
    {
        if (Skip) { return; }

        var (kiosk, _, _, _) = await ActivatedKioskAsync("config-no-printer");
        using var _client = kiosk;

        var config = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");

        // NotConfigured is a working state: the kiosk shows screen 14 and waits
        // for an admin to pick a printer (plan section 7.3).
        config.GetProperty("status").GetString().Should().Be("NotConfigured");

        // The API omits a null rather than writing it, so "no printer" is the
        // property being absent.
        config.TryGetProperty("selectedPrinter", out var printer)
            .Should().BeFalse("there is no printer to name yet");

        config.GetProperty("effectiveCapabilities").GetProperty("color").GetBoolean()
            .Should().BeFalse("with no printer chosen, nothing is on offer");
    }

    [DockerFact]
    public async Task A_provisioning_token_cannot_read_a_configuration()
    {
        if (Skip) { return; }

        using var anonymous = _fixture.CreateApiClient();
        using var device = new FakeDevice();

        var register = await anonymous.PostAsJsonAsync("/api/devices/register", new
        {
            publicKey = device.PublicKey,
            fingerprint = device.Fingerprint("config-pending"),
            platform = "Linux",
            appVersion = "0.1.0",
        });

        var deviceId = (await register.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("deviceId").GetGuid();

        var challenge = await anonymous.PostAsJsonAsync("/api/devices/challenge", new { deviceId });
        var nonce = (await challenge.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("nonce").GetString()!;

        var token = await anonymous.PostAsJsonAsync("/api/devices/token", new
        {
            deviceId,
            nonce,
            signature = device.Sign(nonce),
        });

        var issued = await token.Content.ReadFromJsonAsync<JsonElement>();
        issued.GetProperty("tokenType").GetString().Should().Be("provisioning");

        using var pending = _fixture.CreateApiClient();
        pending.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issued.GetProperty("accessToken").GetString());

        // A device awaiting activation has no kiosk, so there is nothing to
        // configure it with.
        (await pending.GetAsync("/api/kiosks/me/config")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [DockerFact]
    public async Task A_detached_device_can_no_longer_read_the_configuration()
    {
        if (Skip) { return; }

        var (kiosk, deviceId, _, _) = await ActivatedKioskAsync("config-detach", "HP LaserJet");
        using var _client = kiosk;

        (await kiosk.GetAsync("/api/kiosks/me/config")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var admin = await SuperAdminAsync();
        await admin.PostAsJsonAsync(
            $"/api/admin/devices/{deviceId}/revoke", new { reason = "Avadanlıq dəyişdirildi" });

        // Which is what sends the kiosk back to its activation screen.
        (await kiosk.GetAsync("/api/kiosks/me/config")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    // -----------------------------------------------------------------------
    // Heartbeat
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task A_heartbeat_records_that_the_kiosk_is_alive()
    {
        if (Skip) { return; }

        var (kiosk, deviceId, kioskId, _) = await ActivatedKioskAsync("heartbeat-basic", "HP LaserJet");
        using var _client = kiosk;

        var response = await kiosk.PostAsJsonAsync("/api/kiosks/heartbeat", new
        {
            appVersion = "0.1.1",
            agentVersion = "0.1.1",
            printerOnline = true,
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        body.GetProperty("status").GetString().Should().Be("Online");

        // The interval comes from the settings, so it can be changed from the
        // panel without redeploying the kiosk.
        body.GetProperty("nextInSeconds").GetInt32().Should().Be(15);

        using var scope = _fixture.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<MongoContext>();

        var stored = await context.Kiosks.Find(candidate => candidate.Id == kioskId).FirstAsync();
        stored.LastHeartbeatAt.Should().NotBeNull();

        // The reported version reaches both records, which is how the panel
        // shows what a kiosk is running.
        stored.AppVersion.Should().Be("0.1.1");

        var storedDevice = await context.KioskDevices
            .Find(candidate => candidate.Id == deviceId)
            .FirstAsync();

        storedDevice.AgentVersion.Should().Be("0.1.1");
    }

    [DockerFact]
    public async Task A_heartbeat_brings_an_offline_kiosk_back_without_an_operator()
    {
        if (Skip) { return; }

        var (kiosk, deviceId, kioskId, _) = await ActivatedKioskAsync("heartbeat-recover", "HP LaserJet");
        using var _client = kiosk;

        // What the heartbeat monitor does when a kiosk stops reporting.
        using (var scope = _fixture.Services.CreateScope())
        {
            var kiosks = scope.ServiceProvider.GetRequiredService<IKioskRepository>();
            var stored = await kiosks.FindByIdAsync(kioskId);

            stored!.MoveTo(
                KioskStatus.Offline,
                ActorContext.System("Heartbeat stopped"),
                DateTime.UtcNow);

            await kiosks.UpdateAsync(stored);
        }

        var response = await kiosk.PostAsJsonAsync("/api/kiosks/heartbeat", new
        {
            appVersion = "0.1.0",
            agentVersion = "0.1.0",
            printerOnline = true,
        });

        (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("status").GetString().Should().Be("Online");

        // And the recovery is recorded with the kiosk as the actor, not a
        // person (docs/STATE_MACHINES.md).
        using var check = _fixture.Services.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<MongoContext>();

        var transitions = await context.StateTransitions
            .Find(transition => transition.EntityId == kioskId && transition.ToStatus == "Online")
            .ToListAsync();

        transitions.Should().NotBeEmpty();
        transitions[^1].ActorType.Should().Be(ActorType.Kiosk);
        transitions[^1].DeviceId.Should().Be(deviceId);
    }

    [DockerFact]
    public async Task A_heartbeat_brings_back_an_offline_kiosk_that_has_no_printer_yet()
    {
        if (Skip) { return; }

        // T-324: a kiosk being set up, or updated, goes quiet before a printer is chosen.
        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("heartbeat-unconfigured");
        using var _client = kiosk;

        using (var scope = _fixture.Services.CreateScope())
        {
            var kiosks = scope.ServiceProvider.GetRequiredService<IKioskRepository>();
            var stored = await kiosks.FindByIdAsync(kioskId);
            stored!.Status.Should().Be(KioskStatus.NotConfigured);
            stored.MoveTo(KioskStatus.Offline, ActorContext.System("Heartbeat stopped"), DateTime.UtcNow);
            await kiosks.UpdateAsync(stored);
        }

        var response = await kiosk.PostAsJsonAsync("/api/kiosks/heartbeat", new { appVersion = "0.1.0", agentVersion = "0.1.0", printerOnline = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("NotConfigured");
    }

    [DockerFact]
    public async Task A_heartbeat_does_not_undo_a_pause_somebody_decided_on()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("heartbeat-paused", "HP LaserJet");
        using var _client = kiosk;

        using (var scope = _fixture.Services.CreateScope())
        {
            var kiosks = scope.ServiceProvider.GetRequiredService<IKioskRepository>();
            var stored = await kiosks.FindByIdAsync(kioskId);

            stored!.MoveTo(
                KioskStatus.Paused,
                ActorContext.Admin(Guid.NewGuid(), "Stocktake"),
                DateTime.UtcNow);

            await kiosks.UpdateAsync(stored);
        }

        var response = await kiosk.PostAsJsonAsync("/api/kiosks/heartbeat", new
        {
            appVersion = "0.1.0",
            agentVersion = "0.1.0",
            printerOnline = true,
        });

        // Paused is a decision somebody made; only the kiosk going quiet is
        // undone by it coming back.
        (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("status").GetString().Should().Be("Paused");
    }

    // -----------------------------------------------------------------------
    // Welcome screen words and picture (T-387)
    // -----------------------------------------------------------------------

    private static readonly byte[] OnePixelPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41, 0x54, 0x78, 0x9C, 0x63, 0xF8, 0xFF, 0xFF, 0x3F,
        0x00, 0x05, 0xFE, 0x02, 0xFE, 0xA7, 0x35, 0x81, 0x84, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E,
        0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    private static MultipartFormDataContent ImageForm(byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "image", "hero.jpg");
        return form;
    }

    [DockerFact]
    public async Task The_welcome_screen_says_what_the_panel_set_the_kiosks_own_words_before_the_defaults()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("config-branding", "HP LaserJet");
        using var admin = await SuperAdminAsync();

        try
        {
            // The default for every kiosk: a title in all three languages, a hotline in one.
            var defaults = await admin.PutAsJsonAsync("/api/admin/kiosk-branding", new
            {
                values = new Dictionary<string, Dictionary<string, string?>>
                {
                    ["heroTitle"] = new() { ["az"] = "Hər şey çap olunur", ["en"] = "Everything prints", ["ru"] = "Всё печатается" },
                    ["hotline"] = new() { ["az"] = "Kömək: *1234" },
                },
            });
            defaults.StatusCode.Should().Be(HttpStatusCode.OK, await defaults.Content.ReadAsStringAsync());

            // This kiosk's own title in Azerbaijani only; English falls back to the default.
            var own = await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding", new
            {
                values = new Dictionary<string, Dictionary<string, string?>>
                {
                    ["heroTitle"] = new() { ["az"] = "  Metroda çap  ", ["en"] = "" },
                },
            });
            own.StatusCode.Should().Be(HttpStatusCode.OK, await own.Content.ReadAsStringAsync());
            var view = await own.Content.ReadFromJsonAsync<JsonElement>();
            view.GetProperty("texts").GetProperty("heroTitle").GetProperty("az").GetString().Should().Be("Metroda çap");
            view.GetProperty("defaults").GetProperty("heroTitle").GetProperty("en").GetString().Should().Be("Everything prints");

            var image = await admin.PutAsync("/api/admin/kiosk-branding/image", ImageForm(OnePixelPng));
            image.StatusCode.Should().Be(HttpStatusCode.OK, await image.Content.ReadAsStringAsync());

            var branding = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("branding");
            var title = branding.GetProperty("texts").GetProperty("heroTitle");
            title.GetProperty("az").GetString().Should().Be("Metroda çap");
            title.GetProperty("en").GetString().Should().Be("Everything prints");
            title.GetProperty("ru").GetString().Should().Be("Всё печатается");
            branding.GetProperty("texts").GetProperty("hotline").TryGetProperty("en", out _).Should().BeFalse("nothing was written in English");
            branding.GetProperty("texts").TryGetProperty("usbTitle", out _).Should().BeFalse("the kiosk keeps its own words");
            branding.GetProperty("imageVersion").GetInt64().Should().BePositive();

            // The picture, as stored and unsniffed, to the kiosk only.
            var served = await kiosk.GetAsync("/api/kiosks/me/branding/image");
            served.StatusCode.Should().Be(HttpStatusCode.OK);
            served.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
            served.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
            (await served.Content.ReadAsByteArrayAsync()).Should().Equal(OnePixelPng);
            using var anonymous = _fixture.CreateApiClient();
            (await anonymous.GetAsync("/api/kiosks/me/branding/image")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            // A key the kiosk does not know, or a text too long, changes nothing.
            var wrong = await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding", new
            {
                values = new Dictionary<string, Dictionary<string, string?>>
                {
                    ["heroTitle"] = new() { ["az"] = new string('a', 161) },
                    ["secret"] = new() { ["az"] = "x" },
                },
            });
            wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/kiosks/{kioskId}/branding"))
                .GetProperty("texts").GetProperty("heroTitle").GetProperty("az").GetString().Should().Be("Metroda çap");
        }
        finally
        {
            // The default reaches every kiosk: leave it as it was.
            await admin.PutAsJsonAsync("/api/admin/kiosk-branding", new { values = new Dictionary<string, object>() });
            await admin.DeleteAsync("/api/admin/kiosk-branding/image");
        }

        (await kiosk.GetAsync("/api/kiosks/me/branding/image")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [DockerFact]
    public async Task The_screen_is_arranged_as_the_panel_dragged_it_the_kiosks_own_before_the_default()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("config-layout", "HP LaserJet");
        using var admin = await SuperAdminAsync();

        try
        {
            // Nothing set: the kiosk keeps its built-in arrangement.
            var config = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config");
            // Null is left out of the answer; the kiosk reads both as none.
            (config.GetProperty("branding").TryGetProperty("layout", out var none) && none.ValueKind != JsonValueKind.Null)
                .Should().BeFalse();

            // The default: the phone first, the picture on the left, two features.
            var defaults = await admin.PutAsJsonAsync("/api/admin/kiosk-branding/layout", new
            {
                layout = new { cards = new[] { "phone", "usb" }, features = new[] { "featureFast", "featureSafe" }, imageLeft = true },
            });
            defaults.StatusCode.Should().Be(HttpStatusCode.OK, await defaults.Content.ReadAsStringAsync());

            var layout = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("branding").GetProperty("layout");
            layout.GetProperty("cards").EnumerateArray().Select(c => c.GetString()).Should().Equal("phone", "usb");
            layout.GetProperty("features").EnumerateArray().Select(f => f.GetString()).Should().Equal("featureFast", "featureSafe");
            layout.GetProperty("imageLeft").GetBoolean().Should().BeTrue();

            // This kiosk's own wins; the panel sees the default beside it.
            var own = await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding/layout", new
            {
                // As a panel from before T-461 sends it, with the "Çap kodu" card: kept without it.
                layout = new { cards = new[] { "usb", "code", "phone" }, features = Array.Empty<string>(), imageLeft = false },
            });
            own.StatusCode.Should().Be(HttpStatusCode.OK, await own.Content.ReadAsStringAsync());
            var view = await own.Content.ReadFromJsonAsync<JsonElement>();
            view.GetProperty("layout").GetProperty("cards").EnumerateArray().Select(c => c.GetString()).Should().Equal("usb", "phone");
            view.GetProperty("defaultLayout").GetProperty("imageLeft").GetBoolean().Should().BeTrue();
            layout = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("branding").GetProperty("layout");
            layout.GetProperty("cards")[0].GetString().Should().Be("usb");
            layout.GetProperty("features").GetArrayLength().Should().Be(0);

            // A way in dropped changes nothing.
            var wrong = await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding/layout", new
            {
                layout = new { cards = new[] { "usb" }, features = Array.Empty<string>(), imageLeft = false },
            });
            wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Dropped: the kiosk follows the default again.
            (await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding/layout", new { layout = (object?)null }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            layout = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("branding").GetProperty("layout");
            layout.GetProperty("cards")[0].GetString().Should().Be("phone");
        }
        finally
        {
            await admin.PutAsJsonAsync("/api/admin/kiosk-branding/layout", new { layout = (object?)null });
            await admin.PutAsJsonAsync($"/api/admin/kiosks/{kioskId}/branding/layout", new { layout = (object?)null });
        }
    }

    // -----------------------------------------------------------------------
    // An operator at the kiosk, by the kiosk's QR (T-392)
    // -----------------------------------------------------------------------

    [DockerFact]
    public async Task An_operator_reads_the_kiosks_qr_and_its_menu_acts_in_their_name()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, kioskCode) = await ActivatedKioskAsync("operator-login", "HP LaserJet");
        var (other, _, _, _) = await ActivatedKioskAsync("operator-login-other", "HP LaserJet");
        using var admin = await SuperAdminAsync();

        var started = await kiosk.PostAsync("/api/kiosks/me/operator-logins", null);
        started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
        var login = await started.Content.ReadFromJsonAsync<JsonElement>();
        var id = login.GetProperty("id").GetGuid();
        var qr = login.GetProperty("qr").GetString()!;
        qr.Should().StartWith("neoprint://kiosk-login/");

        // Not yet confirmed: the menu does nothing.
        (await kiosk.GetFromJsonAsync<JsonElement>($"/api/kiosks/me/operator-logins/{id}"))
            .GetProperty("status").GetString().Should().Be("Pending");
        var early = await kiosk.PostAsJsonAsync($"/api/kiosks/me/operator-logins/{id}/actions", new { action = "SetQueueLimit", limit = 3 });
        early.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Another kiosk cannot use this one's login.
        (await other.GetAsync($"/api/kiosks/me/operator-logins/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var approved = await admin.PostAsJsonAsync("/api/admin/operator/kiosk-logins/approve", new { code = qr });
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        (await approved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("kioskCode").GetString().Should().Be(kioskCode);

        // A QR is read once.
        (await admin.PostAsJsonAsync("/api/admin/operator/kiosk-logins/approve", new { code = qr })).StatusCode
            .Should().Be(HttpStatusCode.Conflict);

        var view = await kiosk.GetFromJsonAsync<JsonElement>($"/api/kiosks/me/operator-logins/{id}");
        view.GetProperty("status").GetString().Should().Be("Approved");
        view.GetProperty("operatorName").GetString().Should().NotBeNullOrWhiteSpace();
        view.GetProperty("canChangeQueue").GetBoolean().Should().BeTrue();

        var queue = await kiosk.PostAsJsonAsync($"/api/kiosks/me/operator-logins/{id}/actions", new { action = "SetQueueLimit", limit = 3 });
        queue.StatusCode.Should().Be(HttpStatusCode.NoContent, await queue.Content.ReadAsStringAsync());
        (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("queueDisplayLimit").GetInt32().Should().Be(3);

        var wrong = await kiosk.PostAsJsonAsync($"/api/kiosks/me/operator-logins/{id}/actions", new { action = "SetQueueLimit", limit = 4 });
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // In the operator's name, in the audit log.
        using (var scope = _fixture.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<MongoContext>();
            var entries = await context.AuditLogs
                .Find(entry => entry.EntityId == kioskId.ToString() && (entry.Action == "kiosks.queue-limit" || entry.Action == "kiosks.operator-login"))
                .ToListAsync();
            entries.Select(entry => entry.Action).Should().Contain(["kiosks.operator-login", "kiosks.queue-limit"]);
            entries.Should().OnlyContain(entry => entry.AdminUserId != null);
        }

        // Closed: nothing more in the operator's name.
        (await kiosk.PostAsync($"/api/kiosks/me/operator-logins/{id}/end", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await kiosk.PostAsJsonAsync($"/api/kiosks/me/operator-logins/{id}/actions", new { action = "SetQueueLimit", limit = 5 }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [DockerFact]
    public async Task A_heartbeat_needs_a_kiosk_token()
    {
        if (Skip) { return; }

        using var anonymous = _fixture.CreateApiClient();

        var response = await anonymous.PostAsJsonAsync("/api/kiosks/heartbeat", new
        {
            appVersion = "0.1.0",
            agentVersion = "0.1.0",
            printerOnline = true,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [DockerFact]
    public async Task A_phone_sends_files_through_the_kiosk_s_qr_once_and_the_kiosk_takes_them()
    {
        if (Skip) { return; }

        var (kiosk, _, _, _) = await ActivatedKioskAsync("phone-upload", "HP LaserJet");
        using var _client = kiosk;
        using var phone = _fixture.CreateApiClient();

        // The kiosk shows a QR: a one-off key in a link, the limits.
        var started = await kiosk.PostAsync("/api/kiosks/me/phone-uploads", null);
        started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
        var session = await started.Content.ReadFromJsonAsync<JsonElement>();
        var token = session.GetProperty("token").GetString()!;
        var id = session.GetProperty("id").GetGuid();
        session.GetProperty("url").GetString().Should().EndWith($"/u/{token}");
        session.GetProperty("maxFiles").GetInt32().Should().Be(5);
        token.Length.Should().BeInRange(20, 40);

        // The page the QR opens: a shell and its script, served by the API itself.
        var shell = await phone.GetAsync($"/u/{token}");
        shell.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await shell.Content.ReadAsStringAsync()).Should().Contain("/u/assets/phone-upload.js");
        (await phone.GetStringAsync("/u/assets/phone-upload.js")).Should().Contain("/api/phone-uploads/");

        // The scan (T-505): its script is served; without OpenCV.js on the server
        // (only the image carries it) the page does not offer it at all.
        (await phone.GetStringAsync("/u/assets/phone-scan.js")).Should().Contain("NeoPrintScan");
        (await phone.GetAsync("/u/assets/" + NeoPrint.Api.PublicPages.PublicPhoneUploadPageController.OpenCvFileName)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await (await phone.GetAsync($"/u/{token}")).Content.ReadAsStringAsync()).Should().NotContain("data-scan");

        var page = $"/api/phone-uploads/{token}";
        (await phone.GetFromJsonAsync<JsonElement>(page)).GetProperty("status").GetString().Should().Be("Open");
        (await phone.GetAsync($"/api/phone-uploads/{new string('x', 22)}")).StatusCode.Should().Be(HttpStatusCode.Conflict, "an unknown key opens nothing");

        async Task<HttpResponseMessage> UploadAsync(string name, byte[] bytes)
        {
            using var form = new MultipartFormDataContent();
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(content, "file", name);
            return await phone.PostAsync($"{page}/files", form);
        }

        // Only what a kiosk prints; nothing empty; nothing sent with no file.
        (await UploadAsync("virus.exe", [1, 2, 3])).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await phone.PostAsync($"{page}/send", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        byte[] pdf = [.. "%PDF-1.4\n%test\n"u8.ToArray(), .. new byte[64]];
        var first = await UploadAsync("C:\\fakepath\\hesabat.pdf", pdf);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var file = await first.Content.ReadFromJsonAsync<JsonElement>();
        file.GetProperty("name").GetString().Should().Be("hesabat.pdf", "the path the browser adds is not kept");
        var second = (await (await UploadAsync("bilet.pdf", pdf)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await phone.DeleteAsync($"{page}/files/{second}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await phone.GetFromJsonAsync<JsonElement>(page)).GetProperty("files").GetArrayLength().Should().Be(1);

        // "Çapa göndər": the link stops working.
        (await phone.PostAsync($"{page}/send", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await phone.GetAsync(page)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await UploadAsync("sonra.pdf", pdf)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // The kiosk takes the file, then closes: the files go.
        var sent = await kiosk.GetFromJsonAsync<JsonElement>($"/api/kiosks/me/phone-uploads/{id}");
        sent.GetProperty("status").GetString().Should().Be("Sent");
        var fileId = sent.GetProperty("files")[0].GetProperty("id").GetGuid();
        (await kiosk.GetByteArrayAsync($"/api/kiosks/me/phone-uploads/{id}/files/{fileId}")).Should().Equal(pdf);
        (await kiosk.DeleteAsync($"/api/kiosks/me/phone-uploads/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await kiosk.GetAsync($"/api/kiosks/me/phone-uploads/{id}/files/{fileId}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // A new QR closes what an earlier one left open.
        var older = (await (await kiosk.PostAsync("/api/kiosks/me/phone-uploads", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        (await kiosk.PostAsync("/api/kiosks/me/phone-uploads", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await phone.GetAsync($"/api/phone-uploads/{older}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [DockerFact]
    public async Task The_panel_asks_a_kiosk_for_recorded_minutes_and_plays_them_and_watches_live_while_it_asks()
    {
        if (Skip) { return; }

        var (kiosk, _, kioskId, _) = await ActivatedKioskAsync("camera-viewing", "HP LaserJet");
        using var _client = kiosk;
        using var admin = await SuperAdminAsync();

        var flag = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/features"))
            .EnumerateArray().Single(item => item.GetProperty("key").GetString() == "kiosk_camera");
        async Task FlagAsync(Dictionary<string, bool> overrides) => (await admin.PutAsJsonAsync("/api/admin/features/kiosk_camera", new
        {
            defaultEnabled = false,
            rolloutPercent = flag.GetProperty("rolloutPercent").GetInt32(),
            kioskOverrides = overrides,
            userAllowlist = Array.Empty<Guid>(),
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var camera = $"/api/admin/kiosks/{kioskId}/camera";
        var now = DateTime.UtcNow;
        var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Utc).AddMinutes(-5);
        var span = new { from = start, to = start.AddMinutes(4) };

        // The camera turned off: nothing to ask for or watch.
        (await admin.PostAsJsonAsync($"{camera}/footage/requests", span)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.PostAsync($"{camera}/live", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await FlagAsync(new Dictionary<string, bool> { [kioskId.ToString()] = true });
        try
        {
            string Query(DateTime from, DateTime to) => $"from={from:yyyy-MM-ddTHH:mm:ssZ}&to={to:yyyy-MM-ddTHH:mm:ssZ}";

            var empty = await admin.GetFromJsonAsync<JsonElement>($"{camera}/footage?{Query(span.from, span.to)}");
            empty.GetProperty("cameraOn").GetBoolean().Should().BeTrue();
            empty.GetProperty("minutes").GetArrayLength().Should().Be(0);

            // More than an hour at once is refused.
            (await admin.PostAsJsonAsync($"{camera}/footage/requests", new { from = start.AddHours(-2), to = start }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var asked = await admin.PostAsJsonAsync($"{camera}/footage/requests", span);
            asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
            var requestId = (await asked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

            // Asked twice: the same request.
            (await (await admin.PostAsJsonAsync($"{camera}/footage/requests", span)).Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("id").GetGuid().Should().Be(requestId);

            var pending = await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/camera/requests");
            pending.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Should().Contain(requestId);

            // The kiosk seals a minute as it records one.
            var config = (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/config")).GetProperty("camera");
            using var publicKey = RSA.Create();
            publicKey.ImportSubjectPublicKeyInfo(Convert.FromBase64String(config.GetProperty("publicKey").GetString()!), out _);
            var video = RandomNumberGenerator.GetBytes(30_000);
            using var sealedMinute = new MemoryStream();
            await NeoPrint.Crypto.CameraSegmentCipher.EncryptAsync(
                new MemoryStream(video), sealedMinute, config.GetProperty("keyId").GetString()!, publicKey);
            var bytes = sealedMinute.ToArray();

            string Minute(DateTime at) => $"/api/kiosks/me/camera/requests/{requestId}/minutes?start={at:yyyy-MM-ddTHH:mm:ssZ}&seconds=60";

            var sent = await kiosk.PostAsync(Minute(start.AddMinutes(1)), new ByteArrayContent(bytes));
            sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());

            // A minute outside the span asked for is not taken.
            (await kiosk.PostAsync(Minute(start.AddHours(-3)), new ByteArrayContent(bytes))).StatusCode.Should().Be(HttpStatusCode.Conflict);

            var done = await kiosk.PostAsJsonAsync($"/api/kiosks/me/camera/requests/{requestId}/done", new { minutes = 1 });
            (await done.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Delivered");
            (await kiosk.GetFromJsonAsync<JsonElement>("/api/kiosks/me/camera/requests"))
                .EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetGuid() == requestId);

            var footage = await admin.GetFromJsonAsync<JsonElement>($"{camera}/footage?{Query(span.from, span.to)}");
            footage.GetProperty("request").GetProperty("delivered").GetInt32().Should().Be(1);

            // A span the request only partly held is not answered by it (T-509): its rest may still be fetched.
            var later = await admin.GetFromJsonAsync<JsonElement>($"{camera}/footage?{Query(span.from.AddMinutes(2), span.to.AddMinutes(10))}");
            (later.TryGetProperty("request", out var partly) && partly.ValueKind != JsonValueKind.Null).Should().BeFalse();
            var inside = await admin.GetFromJsonAsync<JsonElement>($"{camera}/footage?{Query(span.from.AddMinutes(1), span.to.AddMinutes(-1))}");
            inside.GetProperty("request").GetProperty("id").GetGuid().Should().Be(requestId);

            var minute = footage.GetProperty("minutes").EnumerateArray().Single();
            minute.GetProperty("fetched").GetBoolean().Should().BeTrue();
            minute.GetProperty("expiresAt").GetDateTime().Should().BeCloseTo(DateTime.UtcNow.AddDays(1), TimeSpan.FromMinutes(5));

            // Opened for the panel: the video as the kiosk recorded it.
            var played = await admin.GetAsync($"{camera}/footage/{minute.GetProperty("id").GetGuid()}");
            played.StatusCode.Should().Be(HttpStatusCode.OK);
            played.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
            (await played.Content.ReadAsByteArrayAsync()).Should().Equal(video);

            // Live: nobody watches, nothing is kept.
            byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9];
            async Task<bool> FrameAsync(byte[] body)
            {
                var response = await kiosk.PostAsync("/api/kiosks/me/camera/live", new ByteArrayContent(body));
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("live").GetBoolean();
            }

            (await FrameAsync(jpeg)).Should().BeFalse();
            (await admin.GetAsync($"{camera}/live/frame")).StatusCode.Should().Be(HttpStatusCode.NoContent);

            (await admin.PostAsync($"{camera}/live", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await FrameAsync(jpeg)).Should().BeTrue();
            var frame = await admin.GetAsync($"{camera}/live/frame");
            frame.StatusCode.Should().Be(HttpStatusCode.OK);
            frame.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
            (await frame.Content.ReadAsByteArrayAsync()).Should().Equal(jpeg);

            // The panel's last frame is not sent again (T-501).
            var at = Uri.EscapeDataString(frame.Headers.GetValues("X-Frame-At").Single());
            (await admin.GetAsync($"{camera}/live/frame?after={at}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await admin.GetAsync($"{camera}/live/frame?after={Uri.EscapeDataString("2020-01-01T00:00:00Z")}")).StatusCode.Should().Be(HttpStatusCode.OK);

            // Only a JPEG reaches the panel.
            (await kiosk.PostAsync("/api/kiosks/me/camera/live", new ByteArrayContent("<svg/>"u8.ToArray())))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);

            // The live video (T-507): the stream's header once, then a fragment a second.
            static byte[] Box(string type, int size)
            {
                var box = new byte[size];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box, (uint)size);
                System.Text.Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
                box[^1] = (byte)size;
                return box;
            }

            var stream = Guid.NewGuid();
            byte[] header = [.. Box("ftyp", 24), .. Box("moov", 40)];
            byte[] Fragment(int size) => [.. Box("moof", size), .. Box("mdat", 16)];
            async Task<JsonElement> VideoAsync(long? sequence, byte[] body)
            {
                var url = $"/api/kiosks/me/camera/live/video?stream={stream}" + (sequence is { } n ? $"&sequence={n}" : "");
                var response = await kiosk.PostAsync(url, new ByteArrayContent(body));
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
                return await response.Content.ReadFromJsonAsync<JsonElement>();
            }

            // A fragment before its header: the kiosk is asked for the header.
            (await VideoAsync(1, Fragment(20))).GetProperty("needHeader").GetBoolean().Should().BeTrue();
            (await admin.GetAsync($"{camera}/live/video")).StatusCode.Should().Be(HttpStatusCode.NoContent);

            (await VideoAsync(null, header)).GetProperty("live").GetBoolean().Should().BeTrue();
            (await VideoAsync(1, Fragment(20))).GetProperty("needHeader").GetBoolean().Should().BeFalse();
            await VideoAsync(2, Fragment(21));

            // Starting: the header and the newest fragment, which begins with a key frame.
            var first = await admin.GetAsync($"{camera}/live/video");
            first.StatusCode.Should().Be(HttpStatusCode.OK);
            first.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
            first.Headers.GetValues("X-Live-Header").Single().Should().Be("1");
            first.Headers.GetValues("X-Live-Stream").Single().Should().Be(stream.ToString());
            first.Headers.GetValues("X-Live-Sequence").Single().Should().Be("2");
            (await first.Content.ReadAsByteArrayAsync()).Should().Equal([.. header, .. Fragment(21)]);

            // Then only what is newer.
            (await admin.GetAsync($"{camera}/live/video?stream={stream}&after=2")).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await VideoAsync(3, Fragment(22));
            var next = await admin.GetAsync($"{camera}/live/video?stream={stream}&after=2");
            next.Headers.GetValues("X-Live-Header").Single().Should().Be("0");
            (await next.Content.ReadAsByteArrayAsync()).Should().Equal(Fragment(22));

            // Another stream (FFmpeg started again): the header comes with it.
            (await admin.GetAsync($"{camera}/live/video?stream={Guid.NewGuid()}&after=3")).Headers.GetValues("X-Live-Header").Single().Should().Be("1");

            // Only MP4 boxes reach the panel's player.
            (await kiosk.PostAsync($"/api/kiosks/me/camera/live/video?stream={stream}", new ByteArrayContent(jpeg)))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await kiosk.PostAsync($"/api/kiosks/me/camera/live/video?stream={stream}&sequence=4", new ByteArrayContent(header)))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);

            (await admin.DeleteAsync($"{camera}/live")).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await FrameAsync(jpeg)).Should().BeFalse("nobody watches any more");
            (await VideoAsync(5, Fragment(20))).GetProperty("live").GetBoolean().Should().BeFalse("nobody watches the video either");

            // Every look is on the record.
            using var scope = _fixture.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<MongoContext>();
            var actions = await context.AuditLogs.Find(entry => entry.EntityId == kioskId.ToString()).Project(entry => entry.Action).ToListAsync();
            actions.Should().Contain(["camera.footage.request", "camera.footage.view", "camera.live.view"]);
        }
        finally
        {
            await FlagAsync([]);
        }
    }
}
