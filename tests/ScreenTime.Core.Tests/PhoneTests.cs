using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenTime.Core.Data;
using ScreenTime.Core.Naming;
using ScreenTime.Core.Phones;
using ScreenTime.Core.Query;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Tests;

/// <summary>The phones: an upload's checks and writes, and the cloud inbox.</summary>
public sealed class PhoneTests
{
    private const string Device = "00000000-test-phone";

    /// <summary>23:40 on 2026-11-30 at +06:00, so a span from here crosses the phone's midnight.</summary>
    private static readonly long T0 = new DateTimeOffset(2026, 11, 30, 17, 40, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static PhonePayload Payload(object body) => PhoneIngest.Validate(JsonDocument.Parse(JsonSerializer.Serialize(body)).RootElement);

    private static object Body(long sessionEnd, long screenEnd, bool inFlight = true, object? extraSession = null) => new
    {
        device = new { deviceId = Device, label = "Test Phone", androidRelease = "16", sdkInt = 36 },
        tzOffsetMinutes = 360,
        coverageEndMs = screenEnd,
        apps = new object[] { new { packageName = "com.example.reader", label = "Reader" } },
        sessions = extraSession is null
            ? new object[] { new { start = T0, end = sessionEnd, packageName = "com.example.reader" } }
            : new object[] { new { start = T0, end = sessionEnd, packageName = "com.example.reader" }, extraSession },
        screen = new object[] { new { start = T0 - 60_000, end = screenEnd, kind = "screen_on", inFlight } },
    };

    private static List<(string Date, int Hour, long Ms)> Rows(SqliteConnection db, string table)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT local_date, local_hour, duration_ms FROM {table} ORDER BY start_utc";
        using var r = cmd.ExecuteReader();
        var list = new List<(string, int, long)>();
        while (r.Read()) list.Add((r.GetString(0), r.GetInt32(1), r.GetInt64(2)));
        return list;
    }

    [Fact]
    public void ASpanIsSplitAtThePhonesOwnMidnight()
    {
        using var t = new TestDb();
        var r = PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 40 * 60_000, T0 + 45 * 60_000)));
        Assert.Equal("test-phone", r.Slug);
        Assert.Equal(4, r.Written);
        Assert.Equal(0, r.Rejected);
        // Local, at +06:00 - never this PC's zone.
        Assert.Equal([("2026-11-30", 23, 20 * 60_000L), ("2026-12-01", 0, 20 * 60_000L)], Rows(t.Conn, "android_segments"));
        Assert.Equal([("2026-11-30", 23, 21 * 60_000L), ("2026-12-01", 0, 25 * 60_000L)], Rows(t.Conn, "android_screen"));
        Assert.Equal(PhoneIngest.Iso(T0 + 45 * 60_000), r.AcceptedThrough);
    }

    [Fact]
    public void AnOpenSpanGrowsAndALateStaleUploadNeverShrinksIt()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 10 * 60_000, T0 + 10 * 60_000)));
        PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 15 * 60_000, T0 + 18 * 60_000, inFlight: false)));
        // The first reading arrives again, late.
        PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 10 * 60_000, T0 + 10 * 60_000)));
        Assert.Equal([("2026-11-30", 23, 15 * 60_000L)], Rows(t.Conn, "android_segments"));
        Assert.Equal([("2026-11-30", 23, 19 * 60_000L)], Rows(t.Conn, "android_screen"));
        // Closed by a real event once, it stays closed.
        Assert.Equal(0L, UsageDb.Scalar(t.Conn, "SELECT in_flight FROM android_screen"));
    }

    [Fact]
    public void ABadRowIsCountedAndTheRestLands()
    {
        using var t = new TestDb();
        // Longer than a day: a phone whose clock jumped.
        var r = PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 60_000, T0 + 60_000,
            extraSession: new { start = T0, end = T0 + 25 * 3_600_000L, packageName = "com.example.bad" })));
        Assert.Equal(1, r.Rejected);
        Assert.Single(Rows(t.Conn, "android_segments"));
    }

    [Theory]
    [InlineData("""{"tzOffsetMinutes":360}""", "device.deviceId is required")]
    [InlineData("""{"device":{"deviceId":"x"}}""", "tzOffsetMinutes is required")]
    [InlineData("""{"device":{"deviceId":"x"},"tzOffsetMinutes":2000}""", "tzOffsetMinutes is required")]
    [InlineData("""{"device":{"deviceId":"x","sdkInt":1.5},"tzOffsetMinutes":0}""", "device.sdkInt must be a whole number")]
    [InlineData("""{"device":{"deviceId":"x"},"tzOffsetMinutes":0,"sessions":{}}""", "sessions must be an array")]
    public void AMalformedUploadIsRefusedWhole(string json, string reason)
    {
        var ex = Assert.Throws<PhoneIngest.InvalidPayloadException>(() => PhoneIngest.Validate(JsonDocument.Parse(json).RootElement));
        Assert.Equal("payload rejected: " + reason, ex.Message);
    }

    [Fact]
    public void TwoPhonesWithOneNameGetTwoSlugs()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Payload(Body(T0 + 60_000, T0 + 60_000)));
        var other = PhoneIngest.Validate(JsonDocument.Parse("""{"device":{"deviceId":"another","label":"Test Phone"},"tzOffsetMinutes":0}""").RootElement);
        Assert.Equal("test-phone-2", PhoneIngest.Ingest(t.Conn, other).Slug);
        Assert.Equal("pixel-8-pro", PhoneIngest.Slugify("Pixel 8 Pro"));
    }

    // ---- The cloud inbox -------------------------------------------------------------------

    private sealed record Fixture(string KeyPkcs8, string PublicKey, string Fingerprint, string Token, string Bearer, string Envelope);

    private static Fixture Web() => JsonSerializer.Deserialize<Fixture>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "web-envelope.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static ECDiffieHellman KeyOf(Fixture f) => Inbox.KeyFromPem($"-----BEGIN PRIVATE KEY-----\n{f.KeyPkcs8}\n-----END PRIVATE KEY-----");

    [Fact]
    public void AnEnvelopeSealedByTheWebDashboardOpensHere()
    {
        var f = Web();
        using var key = KeyOf(f);
        Assert.Equal(f.PublicKey, Inbox.PublicKeyB64(key));
        Assert.Equal(f.Fingerprint, Inbox.Fingerprint(f.PublicKey));
        Assert.Equal(f.Bearer, Inbox.UploadBearer(f.Token));
        using var doc = Inbox.EnvelopeJson(Convert.FromBase64String(f.Envelope), key, f.Token);
        var payload = PhoneIngest.Validate(doc.RootElement);
        Assert.Equal("00000000-fixture-device", payload.DeviceId);
        Assert.Single(payload.Sessions);
        Assert.Equal(360, payload.TzOffsetMinutes);
    }

    [Fact]
    public void AWrongTokenOrATamperedByteFailsAtTheTag()
    {
        var f = Web();
        using var key = KeyOf(f);
        var envelope = Convert.FromBase64String(f.Envelope);
        Assert.Throws<CryptographicException>(() => Inbox.Open(envelope, key, f.Token + "x"));
        envelope[^20] ^= 1;
        Assert.Throws<CryptographicException>(() => Inbox.Open(envelope, key, f.Token));
    }

    /// <summary>The Edge Function, as far as a drain sees it: one page, then empty; records what was acknowledged.</summary>
    private sealed class FakeInbox(string envelope) : HttpMessageHandler
    {
        public List<string> Acks { get; } = [];
        private bool _served;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            string body;
            if (path.EndsWith("/ack", StringComparison.Ordinal))
            {
                Acks.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
                body = """{"ok":true}""";
            }
            else
            {
                var page = _served ? "[]" : $$"""[{"id":7,"received_at":"2026-11-30T18:30:00.000Z","device_hint":"00000000-fixture-device","envelope":"{{envelope}}"}]""";
                _served = true;
                body = $$"""{"ok":true,"envelopes":{{page}}}""";
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static InboxSettings Settings(TestDb t, Fixture f)
    {
        var keyPath = Path.Combine(t.Dir, "inbox-key.pem");
        File.WriteAllText(keyPath, $"-----BEGIN PRIVATE KEY-----\n{f.KeyPkcs8}\n-----END PRIVATE KEY-----\n");
        File.WriteAllText(Path.Combine(t.Dir, "inbox-tokens.json"), JsonSerializer.Serialize(new { drainToken = "drain", ingestToken = f.Token }));
        return new InboxSettings { Url = "https://inbox.invalid/functions/v1/inbox/screen-time", KeyPath = keyPath };
    }

    [Fact]
    public async Task ADrainLandsBacksUpThenAcknowledges()
    {
        using var t = new TestDb();
        var f = Web();
        var inbox = new FakeInbox(f.Envelope);
        var backup = Path.Combine(t.Dir, "backup.db");
        var r = await Inbox.DrainAsync(t.Conn, Settings(t, f), backup, handler: inbox, cancel: TestContext.Current.CancellationToken);

        Assert.Equal((1, 0, 4L, "ok"), (r.Landed, r.Failed, r.RowsWritten, r.BackupStatus));
        Assert.True(File.Exists(backup));
        Assert.Equal("""{"done":[7],"failed":[]}""", Assert.Single(inbox.Acks));
        // Logged as the phone's run, started when the PHONE sent it.
        Assert.Equal("android-inbox|2026-11-30T18:30:00.000Z|success|ok",
            UsageDb.Scalar(t.Conn, "SELECT source || '|' || started_at || '|' || status || '|' || backup_status FROM android_sync_log"));
        // Not the PC's run log, which is the sampler's health.
        Assert.Equal(0L, UsageDb.Scalar(t.Conn, "SELECT COUNT(*) FROM sync_log"));
    }

    [Fact]
    public async Task AFailedBackupLeavesTheUploadInTheInbox()
    {
        using var t = new TestDb();
        var f = Web();
        var inbox = new FakeInbox(f.Envelope);
        // A folder where the backup file should be: the backup cannot be written.
        var backup = Path.Combine(t.Dir, "blocked");
        Directory.CreateDirectory(backup + ".tmp");
        File.WriteAllText(Path.Combine(backup + ".tmp", "x"), "");
        var r = await Inbox.DrainAsync(t.Conn, Settings(t, f), backup, handler: inbox, cancel: TestContext.Current.CancellationToken);
        Assert.Equal(1, r.Landed);
        Assert.StartsWith("failed", r.BackupStatus);
        Assert.Empty(inbox.Acks);
    }

    // ---- Queries -----------------------------------------------------------------------------

    private static PhonePayload Upload(int sdk, object[] sessions, object[] screen) => Payload(new
    {
        device = new { deviceId = Device, label = "Test Phone", sdkInt = sdk },
        tzOffsetMinutes = 360,
        apps = new object[] { new { packageName = "com.example.a", label = "Alpha" }, new { packageName = "com.example.b", label = "Beta" } },
        sessions,
        screen,
    });

    [Fact]
    public void ThePhoneHeadlineIsScreenOnNotTheSumOfItsApps()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(36,
            [new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a" }],
            [
                new { start = T0 - 5 * 60_000, end = T0 + 15 * 60_000, kind = "screen_on" },
                // One unlock across the phone's midnight is two rows and ONE unlock, on the day it began.
                new { start = T0, end = T0 + 30 * 60_000, kind = "unlocked" },
            ]));
        var o = new PhoneQueries(t.DbPath, Device).Overview(Scope.All);
        Assert.Equal(20 * 60_000L, o.Total);
        Assert.Equal(10 * 60_000L, o.Phone!.InApps);
        Assert.Equal(10 * 60_000L, o.Phone.Unaccounted);
        Assert.Equal(1, o.Phone.UnlocksTotal);
        Assert.Equal(0, o.Phone.UnlocksLatest); // the latest day is 12-01; the unlock began on 11-30
    }

    [Fact]
    public void BelowAndroid9TheHeadlineIsTheUnionOfAppTime()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(27,
            [
                new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a" },
                new { start = T0 + 5 * 60_000, end = T0 + 15 * 60_000, packageName = "com.example.b" },
            ], []));
        var q = new PhoneQueries(t.DbPath, Device);
        var o = q.Overview(Scope.All);
        Assert.False(o.Phone!.ScreenEvents);
        Assert.Equal(15 * 60_000L, o.Total); // overlap counted once, not 20 min
        Assert.Equal(20 * 60_000L, o.Phone.InApps);
        Assert.Equal(15 * 60_000L, q.Sync().InApps);
    }

    [Fact]
    public void OneAppInTwoProfilesAtOnceIsOneSession()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(36,
            [
                new { start = T0, end = T0 + 5 * 60_000, packageName = "com.example.a", userProfile = 0 },
                new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a", userProfile = 10 },
            ],
            [new { start = T0, end = T0 + 10 * 60_000, kind = "screen_on" }]));
        var app = new PhoneQueries(t.DbPath, Device).AppDetailFor("com.example.a", Scope.All)!;
        Assert.Equal(1, app.Opens);
        Assert.Equal(10 * 60_000L, app.LongestMs);
    }

    [Fact]
    public void APhonesRenameAndMergeAreItsOwn()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(36,
            [
                new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a" },
                new { start = T0 + 20 * 60_000, end = T0 + 25 * 60_000, packageName = "com.example.b" },
            ],
            [new { start = T0, end = T0 + 30 * 60_000, kind = "screen_on" }]));
        var q = new PhoneQueries(t.DbPath, Device);
        Assert.Equal(RenameError.None, Renames.Save(t.Conn, "com.example.a", "Reader", q.AppNamesByKey(), "Alpha", Device).Error);
        Assert.Equal(MergeError.None, AppPrefs.SetMerge(t.Conn, "com.example.b", "com.example.a", q.AppKeys(), Device));
        var app = Assert.Single(q.ByApp(Scope.All).Apps);
        Assert.Equal(("Reader", 15 * 60_000L), (app.Name, app.Ms));
        Assert.Equal("com.example.a", q.MergedInto("com.example.b"));
        // Nothing reaches the PC's own tables.
        Assert.Empty(Renames.Read(t.Conn));
        Assert.Empty(AppPrefs.ReadMerges(t.Conn));
        Assert.Equal(["com.example.b"], q.AppDetailFor("com.example.a", Scope.All)!.Members.Select(m => m.Key));
    }

    [Fact]
    public void RecentErrorsAreTheLastWeeksWhicheverPageIsOpen()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(36, [new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a" }], []));
        void Run(string table, string device, double daysAgo, string? error) => UsageDb.Exec(t.Conn,
            table == "sync_log"
                ? "INSERT INTO sync_log(started_at, status, error) VALUES($at, $s, $e)"
                : "INSERT INTO android_sync_log(device_id, source, started_at, status, error) VALUES('" + device + "', 'android-inbox', $at, $s, $e)",
            ("$at", Time.Iso(DateTime.UtcNow.AddDays(-daysAgo))), ("$s", error is null ? "success" : "failed"), ("$e", (object?)error ?? DBNull.Value));
        foreach (var table in new[] { "sync_log", "android_sync_log" })
        {
            Run(table, Device, 40, "old");
            for (var i = 0; i < 6; i++) Run(table, Device, 6 - i * 0.1, $"e{i}");
            for (var i = 0; i < 30; i++) Run(table, Device, 0.1, null);
        }
        Run("android_sync_log", "another-phone", 1, "not this phone's");

        foreach (var errors in new[] { new UsageQueries(t.DbPath, null).Sync(25, 0).Errors, new PhoneQueries(t.DbPath, Device).Sync(25, 25).Errors })
        {
            Assert.Equal(6, errors.Total);
            Assert.Equal(["e5", "e4", "e3", "e2", "e1"], errors.Shown.Select(e => e.Error));
        }
    }

    [Theory]
    [InlineData(20, false)]   // a day is never overdue
    [InlineData(160, false)]  // ten days' reach leaves until 168 h
    [InlineData(170, true)]
    [InlineData(800, false)]  // over a month: put away, not failing
    public void AnOverduePhoneIsWarnedAboutUntilItIsRetired(int hoursAgo, bool warned)
    {
        var now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
        var seen = now.AddHours(-hoursAgo);
        var phone = new PhoneDevice("id", "p", "P", "", "", "16", 36, Time.Iso(seen.AddDays(-10)), Time.Iso(seen), 0) { LastUploadUtc = Time.Iso(seen) };
        Assert.Equal(warned, phone.OverdueHours(now) is not null);
        Assert.Null((phone with { LastUploadUtc = null }).OverdueHours(now));
    }

    [Theory]
    [InlineData(160, 240, false)] // not even late
    [InlineData(200, 240, false)] // late, and the phone still holds it all
    [InlineData(241, 240, true)]  // the oldest unsent hour is gone
    [InlineData(20, 12, false)]   // a day is never overdue, however short the reach
    public void ALatePhoneIsFailingOnceItsReachHasPassed(double hoursSince, double reach, bool losing)
    {
        Assert.Equal(losing, PhoneDevice.Losing(hoursSince, reach));
        Assert.False(PhoneDevice.Losing(hoursSince, null));
    }

    [Fact]
    public void OnlyAppsWithAPageAreLinked()
    {
        using var t = new TestDb();
        PhoneIngest.Ingest(t.Conn, Upload(36,
            [
                new { start = T0, end = T0 + 10 * 60_000, packageName = "com.example.a" },
                new { start = T0 + 20 * 60_000, end = T0 + 20 * 60_000 + 5_000, packageName = "com.example.b" },
            ], [new { start = T0, end = T0 + 30 * 60_000, kind = "screen_on" }]));
        Assert.Equal(["com.example.a"], new PhoneQueries(t.DbPath, Device).Overview(Scope.All).Pages);
    }

    [Theory]
    [InlineData("com.nothing.launcher", true)]
    [InlineData("com.miui.home", true)]
    [InlineData("com.google.android.apps.nexuslauncher", true)]
    [InlineData("com.example.reader", false)]
    public void AHomeScreenIsRecognised(string package, bool home) => Assert.Equal(home, PhoneQueries.IsHome(package));
}
