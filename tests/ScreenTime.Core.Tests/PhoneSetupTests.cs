using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ScreenTime.Core.Phones;
using ScreenTime.Core.Data;

namespace ScreenTime.Core.Tests;

public sealed class PhoneSetupTests : IDisposable
{
    private const string Url = "https://example.supabase.co/functions/v1/inbox/screen-time";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ScreenTimeNative-setup-" + Guid.NewGuid().ToString("N"));
    private string Data => Path.Combine(_dir, "data");
    private string Keys => Path.Combine(_dir, "keys");

    private InboxSettings Create() => InboxSetup.Create(Url + "/", Keys, Data, allowSystemDrive: true);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static HttpClient Client(string? token)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        if (token is not null) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static string At(PairingServer s, string path = PairingServer.PathOnServer) => $"http://127.0.0.1:{s.Port}{path}";

    [Fact]
    public void ANewKeyAndItsTokensOpenWhatAPhoneSeals()
    {
        var cfg = Create();
        Assert.Equal(Url, cfg.Url);
        var (drain, ingest) = Inbox.LoadTokens(cfg);
        Assert.Equal((64, 64), (drain.Length, ingest.Length));
        Assert.NotEqual(drain, ingest);
        using var key = Inbox.LoadKey(cfg.KeyPath!);
        var sealed_ = Inbox.Seal("hello"u8.ToArray(), Inbox.PublicKeyB64(key), ingest);
        Assert.Equal("hello", Encoding.UTF8.GetString(Inbox.Open(sealed_, key, ingest)));
    }

    [Fact]
    public void AnExistingKeyIsNeverReplaced()
    {
        var before = File.ReadAllText(Create().KeyPath!);
        Assert.Throws<InvalidOperationException>(() => Create());
        Assert.Equal(before, File.ReadAllText(Path.Combine(Keys, InboxSetup.KeyFile)));
    }

    [Fact]
    public void TheKeyIsRefusedInTheSyncedFolderAndOnTheWindowsDrive()
    {
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, Path.Combine(Data, "keys"), Data, allowSystemDrive: true));
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, Data, Data, allowSystemDrive: true));
        var system = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "nowhere-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, system, Data));
        Assert.False(Directory.Exists(system));
    }

    [Theory]
    [InlineData("http://example.supabase.co/functions/v1/inbox/screen-time")]
    [InlineData("https://example.supabase.co")]
    [InlineData("https://example.supabase.co/functions/v1/inbox")]
    [InlineData("https://example.supabase.co/inbox/screen-time?x=1")]
    [InlineData("not an address")]
    public void AnAddressThatCannotBeAnInboxIsRefused(string url) => Assert.NotNull(InboxSetup.UrlProblem(url));

    [Fact]
    public void TheSqlCarriesDigestsAndNeitherToken()
    {
        // Digests as the inbox function compares them: SHA-256 of the bearer.
        var sql = InboxSetup.Sql("drain", "ingest");
        static string Sha(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
        Assert.Contains($"('screen-time', 'drain',  '{Sha("drain")}')", sql);
        Assert.Contains($"('screen-time', 'upload', '{Sha(Inbox.UploadBearer("ingest"))}')", sql);
        Assert.DoesNotContain("'ingest'", sql);
    }

    [Fact]
    public async Task APhoneWithTheTokenIsGivenTheInboxAndThisPcsKey()
    {
        var cfg = Create();
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        var seen = new TaskCompletionSource<PairingResult>();
        server.Answered += r => seen.TrySetResult(r);
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        using var doc = JsonDocument.Parse(await http.GetStringAsync(At(server), TestContext.Current.CancellationToken));
        var inbox = doc.RootElement.GetProperty("inbox");
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(Url, inbox.GetProperty("url").GetString());
        Assert.Equal(server.Fingerprint, inbox.GetProperty("fingerprint").GetString());
        Assert.Equal(server.Fingerprint, Inbox.Fingerprint(inbox.GetProperty("publicKey").GetString()!));
        Assert.Equal(PairingResult.Paired, await seen.Task);
    }

    [Fact]
    public async Task NothingIsGivenWithoutTheTokenAndGuessingLocksIt()
    {
        var cfg = Create();
        var cancel = TestContext.Current.CancellationToken;
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using (var none = Client(null)) Assert.Equal(HttpStatusCode.Unauthorized, (await none.GetAsync(At(server), cancel)).StatusCode);
        using var wrong = Client("guess");
        for (var i = 0; i < 19; i++)
        {
            var res = await wrong.GetAsync(At(server), cancel);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            Assert.DoesNotContain("publicKey", await res.Content.ReadAsStringAsync(cancel));
        }
        // Locked, for the right token too: checking it would let a correct guess through.
        using var right = Client(Inbox.LoadTokens(cfg).Ingest);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await right.GetAsync(At(server), cancel)).StatusCode);
    }

    [Fact]
    public async Task ItServesOnePathAndTakesNoUploads()
    {
        var cfg = Create();
        var cancel = TestContext.Current.CancellationToken;
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(At(server, "/"), cancel)).StatusCode);
        // The phone's connection test posts an empty object and reads a 400 as "token accepted".
        var post = await http.PostAsync(At(server), new ByteArrayContent(new byte[200_000]), cancel);
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }

    [Fact]
    public async Task ItStopsWithTheWindowAndMovesOffATakenPort()
    {
        var cfg = Create();
        var first = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using var second = PairingServer.Start(cfg, first.Port, IPAddress.Loopback);
        Assert.NotEqual(first.Port, second.Port);
        var url = At(first);
        first.Dispose();
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(url, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.2", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:db8::1", false)]
    public void OnlyPrivateAddressesAreAnswered(string address, bool expected) =>
        Assert.Equal(expected, PairingServer.IsPrivate(IPAddress.Parse(address)));

    // ---- A reinstalled app ---------------------------------------------------------------

    private static readonly long T0 = new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private const long Min = 60_000;

    /// <summary>One app span and one screen span per (start, length), in minutes from T0.</summary>
    private static void Upload(TestDb t, string id, string model, params (long At, long Length)[] spans) =>
        PhoneIngest.Ingest(t.Conn, PhoneIngest.Validate(JsonSerializer.SerializeToElement(new
        {
            device = new { deviceId = id, label = "Test Phone", model, sdkInt = 36 },
            tzOffsetMinutes = 0,
            apps = new[] { new { packageName = "com.example.a", label = "Alpha" } },
            sessions = spans.Select(s => new { start = T0 + s.At * Min, end = T0 + (s.At + s.Length) * Min, packageName = "com.example.a" }),
            screen = spans.Select(s => new { start = T0 + s.At * Min, end = T0 + (s.At + s.Length) * Min, kind = "screen_on" }),
        })));

    private static object? One(TestDb t, string sql) => UsageDb.Scalar(t.Conn, sql);

    [Fact]
    public void AReinstalledPhoneKeepsItsHistoryAndCountsNothingTwice()
    {
        using var t = new TestDb();
        Upload(t, "old-id", "M", (0, 10), (20, 5));
        // The reinstalled app reads the second span again, a minute off, so no key matches.
        Upload(t, "new-id", "M", (21, 5), (40, 7));
        Assert.Equal("test-phone-2", One(t, "SELECT slug FROM android_devices WHERE device_id = 'new-id'"));
        foreach (var (id, name) in new[] { ("old-id", "Old"), ("new-id", "New") })
            UsageDb.Exec(t.Conn, "INSERT INTO android_renames VALUES ($d, 'com.example.a', $n, '')", ("$d", id), ("$n", name));
        UsageDb.Exec(t.Conn, "INSERT INTO android_hidden VALUES ('old-id', 'com.example.b', '')");
        PhoneIngest.LogRun(t.Conn, "old-id", "android-inbox", UsageDb.NowIso(), new SyncResult { Status = "success" });

        var plan = PhoneMerge.Plan(t.Conn, "test-phone", "test-phone-2");
        Assert.Equal(("old-id", "new-id"), (plan.From.Id, plan.Into.Id));
        Assert.All(plan.Tables.Where(x => x.Table is "android_segments" or "android_screen"), x => Assert.Equal((1L, 1L), (x.Moves, x.Drops)));
        var day = Assert.Single(plan.SharedDays);
        Assert.Equal((15 * Min, 12 * Min), (day.OldMs, day.NewMs));

        PhoneMerge.Merge(t.Conn, plan);

        foreach (var table in new[] { "android_segments", "android_screen" })
        {
            Assert.Equal(22 * Min, One(t, $"SELECT SUM(duration_ms) FROM {table} WHERE device_id = 'new-id'"));
            Assert.Equal(0L, One(t, $"SELECT COUNT(*) FROM {table} WHERE device_id = 'old-id'"));
        }
        // One phone, at the old slug, so its logos and colours still match.
        Assert.Equal("new-id|test-phone", One(t, "SELECT group_concat(device_id || '|' || slug) FROM android_devices"));
        Assert.Equal("New", One(t, "SELECT group_concat(name) FROM android_renames"));
        Assert.Equal("new-id", One(t, "SELECT device_id FROM android_hidden"));
        Assert.Equal("new-id", One(t, "SELECT device_id FROM android_sync_log"));
        // The next upload keeps it there.
        Upload(t, "new-id", "M", (60, 1));
        Assert.Equal("test-phone", One(t, "SELECT slug FROM android_devices"));
    }

    [Fact]
    public void ACarriedOverMergeNeverMakesAChain()
    {
        using var t = new TestDb();
        Upload(t, "old-id", "M", (0, 1));
        Upload(t, "new-id", "M", (5, 1));
        foreach (var (d, a, into) in new[] { ("new-id", "a", "b"), ("old-id", "b", "c"), ("old-id", "d", "a"), ("old-id", "e", "f") })
            UsageDb.Exec(t.Conn, "INSERT INTO android_merges VALUES ($d, $a, $i, '')", ("$d", d), ("$a", a), ("$i", into));
        PhoneMerge.Merge(t.Conn, PhoneMerge.Plan(t.Conn, "old-id", "new-id"));
        Assert.Equal("a>b,e>f", One(t, "SELECT group_concat(app_key || '>' || into_key) FROM (SELECT * FROM android_merges WHERE device_id = 'new-id' ORDER BY app_key)"));
        Assert.Equal(2L, One(t, "SELECT COUNT(*) FROM android_merges"));
    }

    [Fact]
    public void TwoDifferentPhonesAreNeverMerged()
    {
        using var t = new TestDb();
        Upload(t, "old-id", "M", (0, 1));
        Upload(t, "new-id", "N", (5, 1));
        Assert.Throws<InvalidOperationException>(() => PhoneMerge.Plan(t.Conn, "old-id", "new-id"));
        Assert.Throws<InvalidOperationException>(() => PhoneMerge.Plan(t.Conn, "old-id", "old-id"));
        Assert.Throws<InvalidOperationException>(() => PhoneMerge.Plan(t.Conn, "old-id", "nobody"));
    }
}
