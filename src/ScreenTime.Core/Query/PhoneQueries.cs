using System.Text.RegularExpressions;
using ScreenTime.Core.Data;
using ScreenTime.Core.Naming;
using ScreenTime.Core.View;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Query;

/// <summary>
/// Every read for one phone, in the PC pages' own models. A port of the web
/// dashboard's <c>android-queries.ts</c>.
/// </summary>
/// <remarks>
/// <para><b>Three rules, all silent when broken.</b></para>
/// <list type="number">
/// <item><b>Every query names the device.</b> Without it two phones show one
/// phone's numbers.</item>
/// <item><b>The headline is screen-on time</b> (<c>android_screen</c>,
/// <c>kind = 'screen_on'</c>), never a sum over the app rows: measured on the
/// web dashboard, app sessions cover 0.56-0.87 of screen-on, 0.77x on average,
/// because the lock screen, the launcher between apps and system screens hold
/// time no app claims. The OPPOSITE of the PC, where the app spans are the
/// total. Do not reconcile them.</item>
/// <item><b>The two tables overlap, and so do the two screen kinds</b>
/// (unlocked is inside screen-on). Never sum across them; always filter kind.</item>
/// </list>
/// <para><b>One exception, per phone:</b> below Android 9 there are no screen
/// or unlock events at all, so the headline is the UNION of its app sessions
/// per local hour, launcher included - a union so an overlap counts once and
/// no hour holds more than an hour.</para>
/// <para>Dates are the PHONE's local dates, written at ingest from its own
/// offset; nothing here recomputes them in this PC's zone.</para>
/// </remarks>
public sealed partial class PhoneQueries(string databasePath, string deviceId, string? coloursPath = null) : IDeviceQueries
{
    public string DatabasePath { get; } = databasePath;

    public bool DatabaseExists => File.Exists(DatabasePath);

    public string DeviceId { get; } = deviceId;

    public string? Phone => DeviceId;

    private const int ScreenEventsSdk = 28;

    // ---- Helpers --------------------------------------------------------------------------------

    private T With<T>(Func<SqliteConnection, T> fn)
    {
        using var db = UsageDb.OpenRead(DatabasePath);
        return fn(db);
    }

    private static List<T> Rows<T>(SqliteConnection db, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue($"$p{i}", args[i] ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    private static object? Scalar(SqliteConnection db, string sql, params object?[] args)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue($"$p{i}", args[i] ?? DBNull.Value);
        var v = cmd.ExecuteScalar();
        return v is DBNull ? null : v;
    }

    private static long L(SqliteDataReader r, int i) => r.IsDBNull(i) ? 0 : r.GetInt64(i);

    private static string? S(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    /// <summary>JavaScript's Math.round, which the web's averages use: halves go up.</summary>
    private static long Round(double x) => (long)Math.Floor(x + 0.5);

    private static string From(string newest, Scope scope) => Days.Add(newest, -(Math.Min(scope.Days, Scope.AllDays) - 1));

    // ---- The devices ----------------------------------------------------------------------------

    /// <summary>
    /// Every phone that has reported, the busiest first, each ranked by ITS
    /// OWN headline: a phone below Android 9 has no screen rows, and ranking
    /// it on them would always put it last. Empty when there is no database
    /// or no phone yet.
    /// </summary>
    public static List<PhoneDevice> Devices(string databasePath)
    {
        if (!File.Exists(databasePath)) return [];
        try
        {
            using var db = UsageDb.OpenRead(databasePath);
            return Rows(db, """
                SELECT d.device_id, d.slug, d.label, d.model, d.brand, d.android_release, d.sdk_int, d.events_reach_utc, d.last_seen_utc,
                       (SELECT COALESCE(SUM(duration_ms), 0) FROM android_screen s WHERE s.device_id = d.device_id AND s.kind = 'screen_on'),
                       (SELECT COALESCE(SUM(duration_ms), 0) FROM android_segments g WHERE g.device_id = d.device_id),
                       (SELECT MAX(finished_at) FROM android_sync_log l WHERE l.device_id = d.device_id AND l.status = 'success'),
                       (SELECT MIN(local_date) FROM android_segments g WHERE g.device_id = d.device_id)
                  FROM android_devices d
                """, r =>
                {
                    var sdk = r.GetInt32(6);
                    var screen = sdk == 0 || sdk >= ScreenEventsSdk;
                    return new PhoneDevice(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), sdk,
                        S(r, 7), r.GetString(8), screen ? L(r, 9) : L(r, 10)) { LastUploadUtc = S(r, 11), FirstDay = S(r, 12) };
                })
                .OrderByDescending(d => d.Ms).ThenBy(d => d.Label, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (SqliteException)
        {
            // A database from before schema 3, opened read-only: no phones.
            return [];
        }
    }

    private bool ScreenEvents(SqliteConnection db)
    {
        var sdk = Convert.ToInt32(Scalar(db, "SELECT sdk_int FROM android_devices WHERE device_id = $p0", DeviceId) ?? 0L);
        return sdk == 0 || sdk >= ScreenEventsSdk;
    }

    /// <summary>The newest phone-local day with HEADLINE data, which every range counts back from.</summary>
    private string? Newest(SqliteConnection db, bool screen) =>
        Scalar(db, $"SELECT MAX(local_date) FROM {(screen ? "android_screen" : "android_segments")} WHERE device_id = $p0", DeviceId) as string;

    private string? Oldest(SqliteConnection db, bool screen) =>
        Scalar(db, $"SELECT MIN(local_date) FROM {(screen ? "android_screen" : "android_segments")} WHERE device_id = $p0", DeviceId) as string;

    /// <summary>
    /// The headline per phone-local date and hour: screen-on, or below
    /// Android 9 the union of every app session. Segments are split at hour
    /// edges, so a union per hour is exact.
    /// </summary>
    private List<(string Date, int Hour, long Ms)> Headline(SqliteConnection db, bool screen, string from, string to)
    {
        if (screen)
            return Rows(db, """
                SELECT local_date, local_hour, SUM(duration_ms) FROM android_screen
                 WHERE device_id = $p0 AND kind = 'screen_on' AND local_date >= $p1 AND local_date <= $p2
                 GROUP BY local_date, local_hour
                """, r => (r.GetString(0), r.GetInt32(1), L(r, 2)), DeviceId, from, to);

        var groups = new Dictionary<(string, int), List<(long Start, long End)>>();
        foreach (var (d, h, s, e) in Rows(db, """
            SELECT local_date, local_hour, start_utc, end_utc FROM android_segments
             WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2
            """, r => (r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3)), DeviceId, from, to))
        {
            if (!groups.TryGetValue((d, h), out var list)) groups[(d, h)] = list = [];
            list.Add((SessionRows.Epoch(s), SessionRows.Epoch(e)));
        }
        return groups.Select(g => (g.Key.Item1, g.Key.Item2, UnionMs(g.Value))).Where(x => x.Item3 > 0).ToList();
    }

    /// <summary>Milliseconds covered by at least one interval; overlaps count once.</summary>
    public static long UnionMs(IEnumerable<(long Start, long End)> intervals)
    {
        long total = 0, curStart = long.MinValue, curEnd = long.MinValue;
        foreach (var (s, e) in intervals.Where(i => i.End > i.Start).OrderBy(i => i.Start))
        {
            if (s > curEnd)
            {
                if (curEnd > curStart) total += curEnd - curStart;
                (curStart, curEnd) = (s, e);
            }
            else if (e > curEnd) curEnd = e;
        }
        if (curEnd > curStart) total += curEnd - curStart;
        return total;
    }

    // ---- Names ----------------------------------------------------------------------------------

    private sealed record Named(string Key, string Name, string BaseName, bool System);

    /// <summary>
    /// Package to how it is shown: the user's merge (one level), then the
    /// user's rename over the phone's own label. Every query that groups or
    /// names an app goes through this, as the PC's go through its Resolver.
    /// </summary>
    private Func<string, Named> Resolver(SqliteConnection db)
    {
        var labels = new Dictionary<string, (string Label, bool System)>();
        foreach (var (p, l, sys) in Rows(db, "SELECT package_name, label, is_system FROM android_apps WHERE device_id = $p0",
                     r => (r.GetString(0), r.GetString(1), r.GetInt64(2) == 1), DeviceId))
            labels[p] = (l, sys);
        var renames = Renames.Read(db, DeviceId);
        var merges = AppPrefs.ReadMerges(db, DeviceId);
        var cache = new Dictionary<string, Named>();
        return pkg =>
        {
            if (cache.TryGetValue(pkg, out var hit)) return hit;
            var key = merges.GetValueOrDefault(pkg) ?? pkg;
            var (label, system) = labels.TryGetValue(key, out var l) ? l : (key, false);
            return cache[pkg] = new Named(key, renames.GetValueOrDefault(key) ?? label, label, system);
        };
    }

    [GeneratedRegex(@"(^|\.)[a-z0-9]*launcher\d*$")]
    private static partial Regex Launcher();

    private static readonly HashSet<string> NamedHomes = ["com.miui.home", "com.mi.android.globallauncher", "com.hihonor.android.home", "com.transsion.hilauncher"];

    /// <summary>
    /// A phone's home screen, the web's <c>isHomeSurface</c>. It is passed
    /// through rather than opened, so it would top Most opened by far; its
    /// TIME stays everywhere.
    /// </summary>
    public static bool IsHome(string package)
    {
        var p = package.ToLowerInvariant();
        return NamedHomes.Contains(p) || Launcher().IsMatch(p);
    }

    // ---- Sessions and visits --------------------------------------------------------------------

    /// <summary>
    /// Every session in the window across EVERY app, by merged key: visits are
    /// stitched by global adjacency (View/Visits.cs). A session cut at an hour
    /// edge is put back together here.
    /// </summary>
    private List<RawSession> Sessions(SqliteConnection db, string from, string to, Func<string, Named> resolve, Dictionary<long, SessionBucket>? starts = null)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT package_name, {SessionRows.Columns} FROM android_segments WHERE device_id = $device AND local_date >= $from AND local_date <= $to";
        cmd.Parameters.AddWithValue("$device", DeviceId);
        cmd.Parameters.AddWithValue("$from", from);
        cmd.Parameters.AddWithValue("$to", to);
        return SessionRows.Read(cmd, app => resolve(app).Key, starts);
    }

    /// <summary>
    /// Unlocks per phone-local day, one per unlocked SESSION: a span is stored
    /// split at hour edges, and counting rows would make one long unlock three.
    /// Filed under the day it began, as Digital Wellbeing counts.
    /// </summary>
    private Dictionary<string, int> UnlocksPerDay(SqliteConnection db, string from, string to) =>
        Rows(db, """
            SELECT s.local_date, COUNT(*) FROM (
              SELECT session_start_utc, MIN(local_date) AS local_date FROM android_screen
               WHERE device_id = $p0 AND kind = 'unlocked' GROUP BY session_start_utc) s
             WHERE s.local_date >= $p1 AND s.local_date <= $p2
             GROUP BY s.local_date
            """, r => (r.GetString(0), r.GetInt32(1)), DeviceId, from, to).ToDictionary(x => x.Item1, x => x.Item2);

    // ---- Overview -------------------------------------------------------------------------------

    public OverviewData Overview(Scope scope) => With(db =>
    {
        var empty = new Dictionary<int, StackData>();
        var screen = ScreenEvents(db);
        var newest = Newest(db, screen);
        if (newest is null)
            return new OverviewData(null, null, 0, 0, 0, 0, 0, KindTotals.Empty, [], [], empty, empty)
            { Phone = new PhoneFacts(screen, 0, 0, 0, 0, 0, 0, []) };
        var from = From(newest, scope);
        var first = Oldest(db, screen);
        var resolve = Resolver(db);

        var buckets = Headline(db, screen, from, newest);
        var byDate = new Dictionary<string, long>();
        var byHour = new Dictionary<int, long>();
        foreach (var (d, h, ms) in buckets)
        {
            byDate[d] = byDate.GetValueOrDefault(d) + ms;
            byHour[h] = byHour.GetValueOrDefault(h) + ms;
        }
        var total = byDate.Values.Sum();
        // Days with data: any screen row (or app row below Android 9), the web's count.
        var days = screen
            ? (int)(long)(Scalar(db, "SELECT COUNT(DISTINCT local_date) FROM android_screen WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2", DeviceId, from, newest) ?? 0L)
            : byDate.Count;
        var daily = Days.Fill(byDate.Select(kv => (kv.Key, kv.Value)));

        var (inApps, appCount) = Rows(db, """
            SELECT COALESCE(SUM(duration_ms), 0), COUNT(DISTINCT package_name) FROM android_segments
             WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2
            """, r => (L(r, 0), r.GetInt32(1)), DeviceId, from, newest).First();
        var unlocked = screen
            ? (long)(Scalar(db, "SELECT COALESCE(SUM(duration_ms), 0) FROM android_screen WHERE device_id = $p0 AND kind = 'unlocked' AND local_date >= $p1 AND local_date <= $p2", DeviceId, from, newest) ?? 0L)
            : 0;
        var unlocks = screen ? UnlocksPerDay(db, from, newest) : [];
        var unlocksTotal = unlocks.Values.Sum();

        // The two stacked charts, over all history; each range takes its slice
        // and ranks its own top apps. App rows, so they add up to LESS than
        // screen-on: drawn as what they are, never scaled up to the headline.
        var all = From(newest, Scope.All);
        var names = new Dictionary<string, string>();
        var time = new List<StackInput>();
        foreach (var (d, pkg, ms) in Rows(db, "SELECT local_date, package_name, SUM(duration_ms) FROM android_segments WHERE device_id = $p0 GROUP BY local_date, package_name",
                     r => (r.GetString(0), r.GetString(1), L(r, 2)), DeviceId))
        {
            var n = resolve(pkg);
            names[n.Key] = n.Name;
            time.Add(new StackInput(d, n.Key, ms));
        }
        var starts = new Dictionary<long, SessionBucket>();
        var visits = Visits.Stitch(Sessions(db, all, newest, resolve, starts));
        var opens = Visits.OpensByDay(visits, starts);
        var homes = opens.Select(o => o.Id).Where(IsHome).Distinct().ToList();
        opens = [.. opens.Where(o => !IsHome(o.Id))];
        var recordedAll = from == all ? daily : Days.Fill(Headline(db, screen, all, newest).GroupBy(b => b.Date).Select(g => (g.Key, g.Sum(b => b.Ms))));
        var recorded = recordedAll.Where(p => p.Ms is not null).Select(p => p.Date).ToList();

        Dictionary<int, StackData> Ranged(List<StackInput> rows) => Scope.Ranges.ToDictionary(n => n, n =>
        {
            var start = From(newest, new Scope(n));
            bool In(string date) => string.CompareOrdinal(date, start) >= 0;
            var (series, points) = Stack.ByApp(rows.Where(r => In(r.Date)), recorded.Where(In));
            return new StackData(series, series.Select(s => s.Id is null ? "Other" : names.GetValueOrDefault(s.Id, s.Id)).ToList(), points);
        });

        return new OverviewData(first, newest, byDate.GetValueOrDefault(newest), days > 0 ? Round((double)total / days) : 0, total, days, appCount,
            KindTotals.Empty, daily, Days.FillHours(byHour), Ranged(time), Ranged(opens))
        {
            Phone = new PhoneFacts(screen, unlocked, unlocks.GetValueOrDefault(newest),
                unlocks.Count > 0 ? (int)Round((double)unlocksTotal / unlocks.Count) : 0, unlocksTotal,
                inApps, Math.Max(0, total - inApps), homes.Select(h => names.GetValueOrDefault(h, h)).ToList()),
            Pages = UsageQueries.WithPages(time),
        };
    });

    /// <summary>The headline per day across all history, for the heat map: days with data only.</summary>
    public List<(string Date, long Total)> HeatmapDays() => With(db =>
    {
        var screen = ScreenEvents(db);
        return Headline(db, screen, "0000-00-00", "9999-99-99")
            .GroupBy(b => b.Date).Select(g => (g.Key, g.Sum(b => b.Ms))).OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
    });

    public Dictionary<string, (string Name, long Total)> TopApps() => With(db =>
    {
        var resolve = Resolver(db);
        var hidden = AppPrefs.ReadHidden(db, DeviceId);
        return UsageQueries.TopOf(Rows(db, "SELECT local_date, package_name, SUM(duration_ms) FROM android_segments WHERE device_id = $p0 GROUP BY local_date, package_name",
                r => (D: r.GetString(0), N: resolve(r.GetString(1)), Ms: L(r, 2)), DeviceId)
            .Where(x => x.Ms > 0 && !hidden.Contains(x.N.Key))
            .Select(x => (x.D, x.N.Key, x.N.Name, x.Ms)));
    });

    public long RowCount() => With(db =>
        (long)(Scalar(db, "SELECT (SELECT COUNT(*) FROM android_segments WHERE device_id = $p0) + (SELECT COUNT(*) FROM android_screen WHERE device_id = $p0)", DeviceId) ?? 0L));

    /// <summary>The newest day with data and its headline.</summary>
    public (string? Date, long Ms) Latest() => With(db =>
    {
        var screen = ScreenEvents(db);
        var newest = Newest(db, screen);
        return newest is null ? (null, 0L) : (newest, Headline(db, screen, newest, newest).Sum(b => b.Ms));
    });

    // ---- By App ---------------------------------------------------------------------------------

    public ByAppData ByApp(Scope scope) => With(db =>
    {
        var screen = ScreenEvents(db);
        var newest = Newest(db, screen);
        if (newest is null) return new ByAppData([], 0);
        var from = From(newest, scope);
        var resolve = Resolver(db);
        var hidden = AppPrefs.ReadHidden(db, DeviceId);

        var apps = new Dictionary<string, AppRow>();
        var days = new Dictionary<string, HashSet<string>>();
        foreach (var (d, pkg, ms) in Rows(db, """
            SELECT local_date, package_name, SUM(duration_ms) FROM android_segments
             WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2 GROUP BY local_date, package_name
            """, r => (r.GetString(0), r.GetString(1), L(r, 2)), DeviceId, from, newest))
        {
            var n = resolve(pkg);
            if (!apps.TryGetValue(n.Key, out var row))
            {
                apps[n.Key] = row = new AppRow { Key = n.Key, Name = n.Name, BaseName = n.BaseName, System = n.System, Hidden = hidden.Contains(n.Key), Home = IsHome(n.Key) };
                days[n.Key] = [];
            }
            row.Ms += ms;
            days[n.Key].Add(d);
        }

        // Opens are VISITS: ACTIVITY_RESUMED fires per Activity, so a raw
        // count describes the Android lifecycle rather than the person.
        var opens = Visits.Counts(Visits.Stitch(Sessions(db, from, newest, resolve)));
        var total = apps.Values.Sum(a => a.Ms);
        foreach (var a in apps.Values)
        {
            a.Days = days[a.Key].Count;
            a.Opens = opens.GetValueOrDefault(a.Key);
            a.Share = total > 0 ? (double)a.Ms / total * 100 : 0;
            a.Detailed = UsageQueries.EarnsDetailPage(a.Ms);
            a.Listed = AppList.IsListed(a.Ms, a.Opens, a.Days);
        }
        var list = apps.Values.Where(a => a.Ms > 0).OrderByDescending(a => a.Ms).ToList();
        if (list.Count > 0 && list.All(a => !a.Listed)) foreach (var a in list) a.Listed = true;
        var daysWithData = screen
            ? (int)(long)(Scalar(db, "SELECT COUNT(DISTINCT local_date) FROM android_screen WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2", DeviceId, from, newest) ?? 0L)
            : days.Values.SelectMany(x => x).Distinct().Count();
        return new ByAppData(list, daysWithData);
    });

    // ---- App detail -----------------------------------------------------------------------------

    /// <summary>
    /// One app (its package and every package merged into it), or null when it
    /// has no time. Its <c>Identities</c> are the packages, with their time.
    /// </summary>
    public AppDetail? AppDetailFor(string key, Scope scope) => With(db =>
    {
        var screen = ScreenEvents(db);
        var newest = Newest(db, screen);
        if (newest is null) return null;
        var from = From(newest, scope);
        var resolve = Resolver(db);

        long ms = 0, all = 0;
        var byDate = new Dictionary<string, long>();
        var byHour = new Dictionary<int, long>();
        var byPkg = new Dictionary<string, long>();
        foreach (var (pkg, d, h, dur) in Rows(db, """
            SELECT package_name, local_date, local_hour, SUM(duration_ms) FROM android_segments
             WHERE device_id = $p0 AND local_date >= $p1 AND local_date <= $p2 GROUP BY package_name, local_date, local_hour
            """, r => (r.GetString(0), r.GetString(1), r.GetInt32(2), L(r, 3)), DeviceId, from, newest))
        {
            all += dur;
            if (resolve(pkg).Key != key) continue;
            ms += dur;
            byDate[d] = byDate.GetValueOrDefault(d) + dur;
            byHour[h] = byHour.GetValueOrDefault(h) + dur;
            byPkg[pkg] = byPkg.GetValueOrDefault(pkg) + dur;
        }
        if (ms <= 0) return null;
        var app = resolve(key);

        var starts = new Dictionary<long, SessionBucket>();
        var visits = Visits.Stitch(Sessions(db, from, newest, resolve, starts));
        var (count, median, longest) = Visits.Stats(visits, key);
        var (opensByDate, opensByHour) = Visits.OpenBuckets(visits, key, starts);
        var dates = byDate.Keys.Order(StringComparer.Ordinal).ToList();
        var renames = Renames.Read(db, DeviceId);
        var labels = Rows(db, "SELECT package_name, label FROM android_apps WHERE device_id = $p0", r => (r.GetString(0), r.GetString(1)), DeviceId)
            .ToDictionary(x => x.Item1, x => x.Item2);

        return new AppDetail(app.Key, app.Name, app.BaseName, app.System, ms, count, dates.Count, all > 0 ? (double)ms / all * 100 : 0,
            median, longest,
            dates.Select(d => new DailyPoint(d, byDate[d])).ToList(),
            dates.Select(d => new DailyPoint(d, opensByDate.GetValueOrDefault(d))).ToList(),
            Days.FillHours(byHour),
            Days.FillHours(opensByHour.ToDictionary(kv => kv.Key, kv => (long)kv.Value)),
            byPkg.OrderByDescending(kv => kv.Value).Select(kv => new AppIdentity(kv.Key, kv.Value)).ToList(),
            newest,
            byPkg.Where(kv => kv.Key != key)
                .Select(kv => new AppMember(kv.Key, renames.GetValueOrDefault(kv.Key) ?? labels.GetValueOrDefault(kv.Key) ?? kv.Key, kv.Value))
                .OrderByDescending(m => m.Ms).ToList());
    });

    public bool AppExists(string key) => AppNamesByKey().ContainsKey(key);

    public string? MergedInto(string key) => With(db => AppPrefs.ReadMerges(db, DeviceId).GetValueOrDefault(key));

    /// <summary>Every package BEFORE merges: what a hide or a merge may name.</summary>
    public HashSet<string> AppKeys() => With(db =>
        Rows(db, "SELECT DISTINCT package_name FROM android_segments WHERE device_id = $p0", r => r.GetString(0), DeviceId).ToHashSet());

    /// <summary>
    /// Every app with recorded time, as shown and as the phone labels it. A
    /// merged package is folded away: it shows as its target, so it is
    /// neither renamed nor a name to clash with.
    /// </summary>
    public Dictionary<string, (string Name, string Base)> AppNamesByKey() => With(db =>
    {
        var resolve = Resolver(db);
        var merges = AppPrefs.ReadMerges(db, DeviceId);
        var map = new Dictionary<string, (string, string)>();
        foreach (var pkg in Rows(db, "SELECT DISTINCT package_name FROM android_segments WHERE device_id = $p0", r => r.GetString(0), DeviceId))
        {
            if (merges.ContainsKey(pkg)) continue;
            var n = resolve(pkg);
            map.TryAdd(n.Key, (n.Name, n.BaseName));
        }
        return map;
    });

    // ---- Colours --------------------------------------------------------------------------------

    /// <summary>
    /// Display name to colour, as the PC's: brand (built in, then this phone's
    /// own colours file), then a palette by all-time rank; a renamed app keeps
    /// its original's; the user's own colour wins.
    /// </summary>
    public Dictionary<string, string> ColorMap() => With(db =>
    {
        var resolve = Resolver(db);
        var totals = new Dictionary<string, long>();
        var renamed = new Dictionary<string, string>();
        var shownAs = new Dictionary<string, string>();
        foreach (var (pkg, ms) in Rows(db, "SELECT package_name, SUM(duration_ms) FROM android_segments WHERE device_id = $p0 GROUP BY package_name",
                     r => (r.GetString(0), L(r, 1)), DeviceId))
        {
            var n = resolve(pkg);
            totals[n.BaseName] = totals.GetValueOrDefault(n.BaseName) + ms;
            if (n.Name != n.BaseName) renamed[n.Name] = n.BaseName;
            shownAs[n.Key] = n.Name;
        }
        var local = AppColors.ReadLocal(coloursPath);
        var map = AppColors.Assign(totals.OrderByDescending(kv => kv.Value).Select(kv => kv.Key), local);
        foreach (var (name, @base) in renamed)
            map[name] = AppColors.Brand(name, local) ?? map.GetValueOrDefault(@base, AppColors.Other);
        foreach (var (key, color) in ColorOverrides.Read(db, DeviceId))
            if (shownAs.TryGetValue(key, out var name)) map[name] = color;
        return map;
    });

    public Dictionary<string, string> ColorOverrideMap() => With(db => ColorOverrides.Read(db, DeviceId));

    // ---- Sync Status ----------------------------------------------------------------------------

    /// <summary>Hours since this phone's last upload landed, or null when none has.</summary>
    public double? HoursSinceSuccess() => With(db =>
        Scalar(db, "SELECT MAX(finished_at) FROM android_sync_log WHERE device_id = $p0 AND status = 'success'", DeviceId) is string f
        && Time.TryParse(f, out var t) ? Math.Max(0, (DateTime.UtcNow - t).TotalHours) : (double?)null);

    public PhoneSyncData Sync(int limit = 25, int offset = 0) => With(db =>
    {
        static PhoneRun Run(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), S(r, 3), r.GetString(4), L(r, 5), L(r, 6),
            r.IsDBNull(7) ? null : r.GetInt64(7), S(r, 8), S(r, 9));
        const string Columns = "id, source, started_at, finished_at, status, rows_inserted, rows_skipped, duration_ms, backup_status, error";
        var runs = Rows(db, $"SELECT {Columns} FROM android_sync_log WHERE device_id = $p0 ORDER BY id DESC LIMIT $p1 OFFSET $p2", Run, DeviceId, limit, offset);
        var total = (long)(Scalar(db, "SELECT COUNT(*) FROM android_sync_log WHERE device_id = $p0", DeviceId) ?? 0L);
        var last = Rows(db, $"SELECT {Columns} FROM android_sync_log WHERE device_id = $p0 AND status = 'success' ORDER BY finished_at DESC, id DESC LIMIT 1", Run, DeviceId).FirstOrDefault();
        double? hours = last?.FinishedAt is { } f && Time.TryParse(f, out var t) ? Math.Max(0, (DateTime.UtcNow - t).TotalHours) : null;

        // Measured against WHEN THE PHONE LOOKED, not now: a span between two
        // instants the phone observed. Against now it would creep up for as
        // long as the phone stays silent.
        var device = Rows(db, "SELECT events_reach_utc, last_seen_utc FROM android_devices WHERE device_id = $p0", r => (S(r, 0), r.GetString(1)), DeviceId).FirstOrDefault();
        double? reach = device.Item1 is { } a && Time.TryParse(a, out var ra) && Time.TryParse(device.Item2, out var rb) ? (rb - ra).TotalHours : null;

        var screen = ScreenEvents(db);
        var (on, flight, unlocked) = Rows(db, """
            SELECT COALESCE(SUM(CASE WHEN kind = 'screen_on' THEN duration_ms END), 0),
                   COALESCE(SUM(CASE WHEN kind = 'screen_on' AND in_flight = 1 THEN duration_ms END), 0),
                   COALESCE(SUM(CASE WHEN kind = 'unlocked' THEN duration_ms END), 0)
              FROM android_screen WHERE device_id = $p0
            """, r => (L(r, 0), L(r, 1), L(r, 2)), DeviceId).First();
        var (inApps, apps) = Rows(db, "SELECT COALESCE(SUM(duration_ms), 0), COUNT(DISTINCT package_name) FROM android_segments WHERE device_id = $p0",
            r => (L(r, 0), r.GetInt32(1)), DeviceId).First();
        var first = Oldest(db, screen);
        var newest = Newest(db, screen);
        var days = first is null ? 0 : screen
            ? (int)(long)(Scalar(db, "SELECT COUNT(DISTINCT local_date) FROM android_screen WHERE device_id = $p0", DeviceId) ?? 0L)
            : (int)(long)(Scalar(db, "SELECT COUNT(DISTINCT local_date) FROM android_segments WHERE device_id = $p0", DeviceId) ?? 0L);
        // Below Android 9 "in an app" is the union the Overview's total shows,
        // so the two pages agree to the second.
        if (!screen) inApps = first is null ? 0 : Headline(db, false, first, newest!).Sum(b => b.Ms);
        var since = RecentErrors.Since(DateTime.UtcNow);
        var errors = new RecentErrors(
            Rows(db, "SELECT started_at, error FROM android_sync_log WHERE device_id = $p0 AND error IS NOT NULL AND started_at >= $p1 ORDER BY id DESC LIMIT $p2", r => (r.GetString(0), r.GetString(1)), DeviceId, since, RecentErrors.Max),
            (long)(Scalar(db, "SELECT COUNT(*) FROM android_sync_log WHERE device_id = $p0 AND error IS NOT NULL AND started_at >= $p1", DeviceId, since) ?? 0L));
        return new PhoneSyncData(runs, total, last, hours, reach, on > 0 ? (double)flight / on * 100 : 0, on, unlocked, inApps, days, apps, first, newest) { Errors = errors };
    });
}
