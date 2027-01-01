using System.Globalization;
using ScreenTime.Core.Data;

namespace ScreenTime.Cli;

/// <summary>
/// An invented history for screenshots: an invented laptop ("My Laptop") and
/// phone ("My Phone"), generic apps, made-up days. A screenshot of the real app is a screenshot of
/// somebody's day.
/// </summary>
/// <remarks>
/// Not a mock: spans go through the real hour split and the real insert
/// (<see cref="Time.Segments"/>, <see cref="UsageDb.InsertSegments"/>), and
/// runs through the real run log. It reproduces what the pages must handle:
/// sleep as <c>gap</c>, the lock screen between work blocks, a sliver of
/// <c>unknown</c>, a store app under a versioned WindowsApps folder, a week
/// the sampler was not running, and one failed ingest. Deterministic for a
/// given day; <c>SCREENTIME_DEMO_NOW</c> pins the clock, so a capture just
/// after midnight does not draw a "today" four minutes long.
/// </remarks>
public static class DemoCommand
{
    private const string Marker = ".screen-time-demo";
    private const int HistoryDays = 120, PhoneDays = 90;
    private const double Minute = 60_000, Hour = 60 * Minute;

    private const string Pf = @"C:\Program Files";

    private static readonly (string Path, double Weight)[] Apps =
    [
        (@"C:\Users\demo\AppData\Local\Programs\Microsoft VS Code\Code.exe", 30),
        ($@"{Pf}\Google\Chrome\Application\chrome.exe", 24),
        ($@"{Pf}\WindowsApps\Microsoft.WindowsTerminal_1.21.2361.0_x64__8wekyb3d8bbwe\WindowsTerminal.exe", 12),
        (@"C:\Users\demo\AppData\Roaming\Spotify\Spotify.exe", 6),
        (@"C:\Windows\explorer.exe", 6),
        (@"C:\Users\demo\AppData\Local\Discord\app-1.0.9170\Discord.exe", 5),
        ($@"{Pf}\Microsoft Office\root\Office16\WINWORD.EXE", 5),
        ($@"{Pf}\Mozilla Firefox\firefox.exe", 4),
        (@"C:\Windows\System32\notepad.exe", 3),
        ($@"{Pf}\VideoLAN\VLC\vlc.exe", 3),
        ($@"{Pf}\WindowsApps\Microsoft.WindowsTerminal_1.20.11781.0_x64__8wekyb3d8bbwe\WindowsTerminal.exe", 1),
        (@"C:\Windows\System32\Taskmgr.exe", 0.6),
        (@"C:\Windows\ImmersiveControlPanel\SystemSettings.exe", 0.5),
    ];

    private static uint _seed;

    // mulberry32: a fixed history, not a new one per run.
    private static double Rand()
    {
        unchecked
        {
            _seed += 0x6d2b79f5;
            var t = _seed;
            t = (t ^ (t >> 15)) * (1 | t);
            t = (t + ((t ^ (t >> 7)) * (61 | t))) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    private static double Between(double lo, double hi) => lo + Rand() * (hi - lo);

    private static string Pick()
    {
        var total = Apps.Sum(a => a.Weight);
        var r = Rand() * total;
        foreach (var (path, weight) in Apps)
            if ((r -= weight) <= 0) return path;
        return Apps[^1].Path;
    }

    public static int Run(string[] args)
    {
        var outDir = Path.GetFullPath(args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "demo-data");
        var logosArg = Array.IndexOf(args, "--logos");
        // Without it, this PC's own data folder when it has one.
        var logosFrom = logosArg >= 0 && logosArg + 1 < args.Length ? args[logosArg + 1]
            : Core.AppPaths.DataDir is { } own && Directory.Exists(Core.AppPaths.LogosDir(own)) ? Core.AppPaths.LogosDir(own) : null;
        // --days: a longer history than the README's, on both devices, for a
        // capture that needs the whole six-month heat map filled.
        var daysArg = Array.IndexOf(args, "--days");
        int? days = daysArg >= 0 && daysArg + 1 < args.Length ? int.Parse(args[daysArg + 1], CultureInfo.InvariantCulture) : null;
        if (Directory.Exists(outDir))
        {
            if (Directory.EnumerateFileSystemEntries(outDir).Any() && !File.Exists(Path.Combine(outDir, Marker)))
                throw new InvalidOperationException($"{outDir} is not empty and was not made by demo-data (no {Marker}). Refusing to clear it.");
            Directory.Delete(outDir, recursive: true);
        }
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, Marker), "Synthetic demo data from `screentime demo-data`. Safe to delete.\n");

        _seed = 20261001;
        var now = Environment.GetEnvironmentVariable("SCREENTIME_DEMO_NOW") is { Length: > 0 } pinned
            ? DateTime.Parse(pinned, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal)
            : DateTime.Now;

        var spans = new List<Span>();
        for (var n = (days ?? HistoryDays) - 1; n >= 0; n--)
        {
            var start = now.Date.AddDays(-n);
            // A week the sampler was not running: no rows at all, so the pages
            // show an unrecorded stretch rather than seven quiet days.
            if (n is >= 40 and < 47) continue;
            spans.AddRange(Day(start, start.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday, now));
        }

        using var db = UsageDb.Open(AppPaths(outDir), allowSystemDrive: true);
        var segments = spans.SelectMany(Time.Segments).ToList();
        var inserted = UsageDb.InsertSegments(db, segments);

        // A run history on the sampler's real cadence, a quarter of an hour
        // apart, on the REAL clock so the page reads "collected minutes ago".
        var runNow = DateTime.UtcNow;
        for (var i = 39; i >= 0; i--)
        {
            var at = runNow.AddMinutes(-(i * 15 + Between(1, 4)));
            var took = (long)Between(60, 400);
            var failed = i == 23;
            var id = UsageDb.StartRun(db, Time.Iso(at));
            var stored = failed ? 0 : (long)Between(4, 40);
            UsageDb.FinishRun(db, id, new SyncResult
            {
                Status = failed ? "failed" : "success",
                RowsRead = failed ? 0 : stored + (long)Between(0, 6),
                RowsInserted = stored,
                RowsSkipped = failed ? 0 : (long)Between(0, 6),
                BackupStatus = failed ? null : i % 4 == 0 ? "ok" : null,
                DurationMs = took,
                Error = failed ? "database is locked" : null,
            }, Time.Iso(at.AddMilliseconds(took)));
        }
        UsageDb.Checkpoint(db);

        var phone = Phone(db, now, days ?? PhoneDays);
        UsageDb.Checkpoint(db);

        new Core.DeviceSettings { DeviceLabel = "My Laptop" }.Save(outDir);
        Console.WriteLine($"demo written to {outDir}");
        Console.WriteLine($"  {spans.Count} spans, {inserted} hour-segments over {days ?? HistoryDays} days");
        Console.WriteLine($"  My Phone: {phone.Written} segments ({phone.Slug})");
        if (logosFrom is not null)
        {
            BorrowLogos(logosFrom, Core.AppPaths.LogosDir(outDir));
            BorrowPhoneLogos(logosFrom, Core.AppPaths.PhoneLogosDir(outDir, phone.Slug));
        }
        Console.WriteLine($"  point the app at it:  $env:SCREENTIME_DATA_DIR = '{outDir}'; $env:SCREENTIME_LOCAL_DIR = '{Path.Combine(outDir, "local")}'");
        return 0;
    }

    private static string AppPaths(string dataDir) => Core.AppPaths.DatabasePath(dataDir);

    /// <summary>The phone's apps: package, label, weight. A launcher, so the pages show one left out of opens.</summary>
    private static readonly (string Package, string Label, double Weight)[] PhoneApps =
    [
        ("com.google.android.youtube", "YouTube", 22),
        ("com.whatsapp", "WhatsApp", 18),
        ("com.android.chrome", "Chrome", 14),
        ("com.instagram.android", "Instagram", 12),
        ("com.spotify.music", "Spotify", 7),
        ("com.google.android.gm", "Gmail", 6),
        ("com.google.android.apps.maps", "Maps", 5),
        ("org.telegram.messenger", "Telegram", 5),
        ("com.google.android.apps.photos", "Photos", 3),
        ("com.android.settings", "Settings", 1.5),
        ("com.android.camera", "Camera", 1.5),
    ];

    private const string Launcher = "com.android.launcher3";

    private static string PickPhoneApp()
    {
        var r = Rand() * PhoneApps.Sum(a => a.Weight);
        foreach (var a in PhoneApps)
            if ((r -= a.Weight) <= 0) return a.Package;
        return PhoneApps[^1].Package;
    }

    /// <summary>
    /// An invented phone, through the real upload checks and writes
    /// (<see cref="Core.Phones.PhoneIngest"/>), as one upload: about forty
    /// pick-ups a day, each a screen-on span with an unlock inside it and app
    /// sessions inside that, the launcher between apps. Apps are left about a
    /// quarter of screen-on unclaimed, as a real phone measured (0.76x), so the
    /// Overview's last card reads true. Its run log is on the real clock.
    /// </summary>
    private static Core.Phones.PhoneIngestResult Phone(Microsoft.Data.Sqlite.SqliteConnection db, DateTime now, int days)
    {
        var sessions = new List<object>();
        var screen = new List<object>();
        long Ms(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds();
        var nowMs = Ms(now);
        for (var n = days - 1; n >= 0; n--)
        {
            var day = now.Date.AddDays(-n);
            // Off Wi-Fi and out of reach for a few days: nothing recorded.
            if (n is >= 60 and < 63) continue;
            var pickups = (int)Between(25, day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 60 : 45);
            // In time order and never overlapping: a phone has one screen.
            var starts = Enumerable.Range(0, pickups).Select(_ => Between(7, 23.7)).Order().ToList();
            var free = day;
            foreach (var hour in starts)
            {
                var on = day.AddMilliseconds(hour * Hour);
                if (on < free) on = free;
                var length = Rand() < 0.15 ? Between(20, 70) : Between(1, 12);
                var off = on.AddMilliseconds(length * Minute);
                if (off.Date != day.Date) continue;
                free = off.AddSeconds(Between(30, 300));
                var onMs = Ms(on);
                if (onMs >= nowMs) continue;
                var offMs = Math.Min(Ms(off), nowMs);
                var inFlight = Ms(off) > nowMs;
                screen.Add(new { start = onMs, end = offMs, kind = "screen_on", inFlight });
                var unlock = onMs + (long)Between(4_000, 40_000);
                if (unlock >= offMs) continue;
                screen.Add(new { start = unlock, end = offMs, kind = "unlocked", inFlight });

                var t = unlock + (long)Between(1_000, 4_000);
                while (t < offMs - 5_000)
                {
                    var home = (long)Between(2_000, 12_000);
                    sessions.Add(new { start = t, end = Math.Min(t + home, offMs), packageName = Launcher });
                    t += home + (long)Between(500, 2_000);
                    if (t >= offMs) break;
                    var use = (long)(Between(0.3, Rand() < 0.2 ? 25 : 6) * Minute);
                    var end = Math.Min(t + use, offMs - (long)Between(10_000, 90_000));
                    if (end > t) sessions.Add(new { start = t, end, packageName = PickPhoneApp() });
                    // Notifications, the quick settings, the app switcher: time no app claims.
                    t = end + (long)Between(15_000, 140_000);
                }
            }
        }

        var payload = new
        {
            device = new
            {
                deviceId = "00000000-demo-phone",
                label = "My Phone",
                brand = "Demo",
                model = "Phone",
                androidRelease = "16",
                sdkInt = 36,
                eventsReachUtc = Time.Iso(now.ToUniversalTime().AddDays(-10)),
            },
            tzOffsetMinutes = (int)TimeZoneInfo.Local.GetUtcOffset(now).TotalMinutes,
            coverageEndMs = nowMs,
            apps = PhoneApps.Select(a => (object)new { packageName = a.Package, label = a.Label })
                .Append(new { packageName = Launcher, label = "Launcher", isSystem = true }).ToArray(),
            sessions,
            screen,
        };
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(payload));
        var result = Core.Phones.PhoneIngest.Ingest(db, Core.Phones.PhoneIngest.Validate(json.RootElement));

        // Uploads through the inbox, every hour or two, each landing at the
        // next quarter-hour save. Inserted in TIME order: Sync Status lists
        // by id, so walking back from now would list the oldest first.
        var at = DateTime.UtcNow;
        var times = new List<DateTime>();
        for (var i = 0; i < 60; i++) times.Add(at = at.AddMinutes(-Between(50, 130)));
        foreach (var t in Enumerable.Reverse(times))
        {
            var sent = Time.Iso(t);
            var landed = Time.Iso(t.AddMinutes(Between(1, 15)));
            var stored = (long)Between(20, 160);
            if (t == times[9])
            {
                Core.Phones.PhoneIngest.LogRun(db, "00000000-demo-phone", "android-inbox", sent, new SyncResult
                {
                    Status = "failed",
                    DurationMs = 11,
                    Error = "the upload was cut short: unexpected end of data",
                }, landed);
                continue;
            }
            Core.Phones.PhoneIngest.LogRun(db, "00000000-demo-phone", "android-inbox", sent, new SyncResult
            {
                Status = "success",
                RowsRead = stored,
                RowsInserted = stored,
                BackupStatus = "ok",
                DurationMs = (long)Between(8, 30),
            }, landed);
        }
        return result;
    }

    /// <summary>
    /// The phone's logos, borrowed by name from any phone folder under
    /// <paramref name="from"/> (<c>logos\&lt;phone&gt;</c>): only the demo
    /// phone's own apps, as for the laptop.
    /// </summary>
    private static void BorrowPhoneLogos(string from, string to)
    {
        Directory.CreateDirectory(to);
        var names = PhoneApps.Select(a => a.Label).Append("Launcher").ToList();
        var maps = Directory.Exists(from)
            ? Directory.EnumerateDirectories(from).Order(StringComparer.OrdinalIgnoreCase).Select(d => Core.Naming.AppIcons.Map(d)).ToList()
            : [];
        var copied = 0;
        foreach (var name in names)
        {
            foreach (var map in maps)
            {
                if (Core.Naming.AppIcons.Find(map, name) is not { } icon) continue;
                File.Copy(icon.Path, Path.Combine(to, name + Path.GetExtension(icon.Path)), overwrite: true);
                copied++;
                break;
            }
        }
        Console.WriteLine($"  phone logos for {copied} of {names.Count} apps");
    }

    /// <summary>
    /// Copies, from <paramref name="from"/>, the logo of each demo app that has
    /// one there, matched as the app matches them (<see cref="Core.Naming.AppIcons"/>:
    /// case and spaces ignored, aliases followed), so the screenshots show
    /// logos. A logo is a generic mark, not usage; only the demo's own apps'
    /// files are copied, and the demo folder is gitignored, so none ship.
    /// The web Data Usage Tracker's screenshots borrow logos the same way.
    /// </summary>
    private static void BorrowLogos(string from, string to)
    {
        var map = Core.Naming.AppIcons.Map(from);
        Directory.CreateDirectory(to);
        var names = Apps.Select(a => Core.Naming.AppNames.Resolve(a.Path).Name).Distinct().ToList();
        var copied = 0;
        foreach (var name in names)
        {
            if (Core.Naming.AppIcons.Find(map, name) is not { } icon) continue;
            File.Copy(icon.Path, Path.Combine(to, Path.GetFileName(icon.Path)), overwrite: true);
            copied++;
        }
        Console.WriteLine($"  logos for {copied} of {names.Count} apps, from {from}");
    }

    /// <summary>Work blocks on weekdays, a shorter afternoon and evening at weekends; locked between, asleep around.</summary>
    private static List<Span> Day(DateTime start, bool weekend, DateTime now)
    {
        var spans = new List<Span>();
        void Push(DateTime from, DateTime to, string kind, string app = "")
        {
            if (to > now) to = now;
            if (to <= from) return;
            spans.Add(new Span
            {
                Start = Time.Iso(from.ToUniversalTime()),
                End = Time.Iso(to.ToUniversalTime()),
                Ms = (long)(to - from).TotalMilliseconds,
                Kind = kind,
                App = app,
                IdleMs = kind == "app" ? (long)Between(0, 40_000) : 0,
            });
        }

        (double, double)[] blocks = weekend
            ? [(Between(11, 13), Between(14, 16)), (Between(20, 21), Between(22, 23.5))]
            : [(Between(8.5, 9.5), Between(12, 12.8)), (Between(13.3, 14), Between(17.5, 18.8)), (Between(20.5, 21.5), Between(22, 23.2))];
        var last = start;
        foreach (var (from, to) in blocks)
        {
            var a = start.AddMilliseconds(from * Hour);
            var b = start.AddMilliseconds(to * Hour);
            Push(last, a, last == start ? "gap" : "locked");
            var t = a;
            while (t < b)
            {
                // Now and then nothing holds focus for a moment: 'unknown'. The
                // spans still butt end to end - the sampler partitions time.
                var unknown = Rand() < 0.04;
                var next = unknown ? t.AddSeconds(Between(4, 40)) : t.AddMilliseconds(Between(2, weekend ? 45 : 35) * Minute);
                if (next > b) next = b;
                if (unknown) Push(t, next, "unknown");
                else Push(t, next, "app", Pick());
                t = next;
            }
            last = b;
        }
        Push(last, start.AddDays(1), "gap");
        return spans;
    }
}
