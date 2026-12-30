using ScreenTime.Core.Data;
using ScreenTime.Core.Naming;
using ScreenTime.Core.View;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Query;

/// <summary>
/// Every read the app performs.
/// </summary>
/// <remarks>
/// <para><b>The rule that governs this file:</b> active time is
/// <c>SUM(duration_ms) WHERE kind = 'app'</c>. The sampler partitions tracked
/// time - exactly one span is open at any instant - so the app rows ARE the
/// total by construction, and the By App table sums to the Overview's figure.
/// <c>gap</c> and <c>locked</c> are never active time; <c>unknown</c> is never
/// folded into either.</para>
/// <para><b>A day holding only <c>gap</c> is not a day with data.</b> The
/// sampler writes a gap across every sleep and shutdown, so counting such days
/// would divide averages by days nobody used the machine and draw them as
/// recorded quiet days.</para>
/// <para><b>Ranges are anchored on the newest day with data</b>, not on today:
/// a laptop left off for a week shows its last real week, not seven empty
/// columns. Sync Status is what surfaces the staleness.</para>
/// <para>Names are resolved in code (<see cref="AppNames"/>), so grouping by
/// app happens here rather than in SQL.</para>
/// </remarks>
public sealed class UsageQueries(string databasePath, string? coloursPath = null) : IDeviceQueries
{
    /// <summary>This PC: its prefs are the tables without a device column.</summary>
    public string? Phone => null;

    public string DatabasePath { get; } = databasePath;

    public bool DatabaseExists => File.Exists(DatabasePath);

    /// <summary>A detail page shows behaviour over time; under a minute in all is a stray focus event.</summary>
    public static bool EarnsDetailPage(long ms) => ms >= 60_000;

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

    /// <summary>
    /// A resolved app with the user's merge and rename laid over it, the name
    /// it would have without the rename, and the app it was before any merge
    /// (<see cref="SourceKey"/>, equal to <see cref="Key"/> when not merged).
    /// </summary>
    public sealed record Named(string Key, string Name, string BaseName, bool System, string SourceKey, string SourceName);

    /// <summary>
    /// <see cref="AppNames.Resolve"/> with the user's merges and renames
    /// applied (Naming/AppPrefs.cs, Naming/Renames.cs). Every query that
    /// groups or names an app goes through this - never AppNames.Resolve
    /// directly - so a merge or a rename reaches tables, charts, legends, opens
    /// and the detail page from one place. A merged app takes its target's
    /// key, name and system flag; <see cref="Named.SourceKey"/> keeps its own.
    /// </summary>
    private static Func<string, Named> Resolver(SqliteConnection db)
    {
        var renames = Renames.Read(db);
        var merges = AppPrefs.ReadMerges(db);
        // A target is named by its key alone, so its resolved form is looked
        // up from a path that resolves to it - read only once a merge needs it.
        Dictionary<string, ResolvedApp>? apps = null;
        ResolvedApp? AppOf(string key)
        {
            if (apps is null)
            {
                apps = [];
                foreach (var p in Rows(db, "SELECT DISTINCT app_path FROM windows_segments WHERE kind = 'app'", r => r.GetString(0)))
                {
                    var x = AppNames.Resolve(p);
                    apps.TryAdd(x.Key, x);
                }
            }
            return apps.GetValueOrDefault(key);
        }
        var cache = new Dictionary<string, Named>();
        return path =>
        {
            if (cache.TryGetValue(path, out var hit)) return hit;
            var r = AppNames.Resolve(path);
            var app = merges.TryGetValue(r.Key, out var into) && AppOf(into) is { } target ? target : r;
            var named = new Named(app.Key, renames.GetValueOrDefault(app.Key) ?? app.Name, app.Name, app.System,
                r.Key, renames.GetValueOrDefault(r.Key) ?? r.Name);
            cache[path] = named;
            return named;
        };
    }

    /// <summary>The app a merged app now belongs to, or null when it is not merged.</summary>
    public string? MergedInto(string key) => With(db => AppPrefs.ReadMerges(db).GetValueOrDefault(key));

    /// <summary>
    /// Every app key BEFORE the user's merges: what a hide or a merge may
    /// name. <see cref="AppNamesByKey"/> folds merged apps into their targets.
    /// </summary>
    public HashSet<string> AppKeys() => With(db =>
        Rows(db, "SELECT DISTINCT app_path FROM windows_segments WHERE kind = 'app'", r => AppNames.Resolve(r.GetString(0)).Key).ToHashSet());

    private static string? Newest(SqliteConnection db) => Scalar(db, "SELECT MAX(local_date) FROM windows_segments WHERE kind <> 'gap'") as string;

    private static string From(string newest, Scope scope) => Days.Add(newest, -(Math.Min(scope.Days, Scope.AllDays) - 1));

    /// <summary>Distinguishes an empty database from an empty range.</summary>
    public long RowCount() => With(db => (long)(Scalar(db, "SELECT COUNT(*) FROM windows_segments") ?? 0L));

    /// <summary>The newest day with data and its active time: the tray's figure.</summary>
    public (string? Date, long Ms) Latest() => With(db =>
    {
        var newest = Newest(db);
        return newest is null ? (null, 0L) : (newest, (long)(Scalar(db, "SELECT COALESCE(SUM(duration_ms), 0) FROM windows_segments WHERE kind = 'app' AND local_date = $p0", newest) ?? 0L));
    });

    private static KindTotals Kinds(SqliteConnection db, string from, string to)
    {
        long active = 0, locked = 0, unknown = 0, gap = 0;
        foreach (var (kind, ms) in Rows(db, "SELECT kind, SUM(duration_ms) FROM windows_segments WHERE local_date >= $p0 AND local_date <= $p1 GROUP BY kind", r => (r.GetString(0), L(r, 1)), from, to))
        {
            switch (kind)
            {
                case "app": active += ms; break;
                case "locked": locked += ms; break;
                case "gap": gap += ms; break;
                default: unknown += ms; break;
            }
        }
        return new KindTotals(active, locked, unknown, gap);
    }

    private static int DaysWithData(SqliteConnection db, string from, string to) =>
        (int)(long)(Scalar(db, "SELECT COUNT(DISTINCT local_date) FROM windows_segments WHERE kind <> 'gap' AND local_date >= $p0 AND local_date <= $p1", from, to) ?? 0L);

    /// <summary>
    /// Every app span in the window, across EVERY app, keyed by resolved app -
    /// visits are stitched by global adjacency, which one app's rows alone
    /// cannot judge. A span cut at an hour edge is put back together (SessionRows).
    /// </summary>
    private static List<RawSession> Sessions(SqliteConnection db, string from, string to, Func<string, Named> resolve, Dictionary<long, SessionBucket>? starts = null)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT app_path, {SessionRows.Columns} FROM windows_segments WHERE kind = 'app' AND local_date >= $from AND local_date <= $to";
        cmd.Parameters.AddWithValue("$from", from);
        cmd.Parameters.AddWithValue("$to", to);
        return SessionRows.Read(cmd, app => resolve(app).Key, starts);
    }

    // ---- Overview ---------------------------------------------------------------------------

    /// <summary>
    /// The Overview over <paramref name="scope"/> (the app passes All: pages
    /// are not scoped). The two stacks come for EVERY range in the chart's
    /// menu, from one read of all history, each ranking its own top apps -
    /// slicing the all-time stack would draw last week through the year's leaders.
    /// </summary>
    public OverviewData Overview(Scope scope) => With(db =>
    {
        var empty = new Dictionary<int, StackData>();
        var newest = Newest(db);
        if (newest is null) return new OverviewData(null, null, 0, 0, 0, 0, 0, KindTotals.Empty, [], [], empty, empty);
        var from = From(newest, scope);
        var resolve = Resolver(db);
        var first = Scalar(db, "SELECT MIN(local_date) FROM windows_segments WHERE kind <> 'gap'") as string;

        // Everything but the opens comes from this one read of all history: each
        // figure as its own query read the same rows again. Kinds are summed as
        // in Kinds(): gap is never active, and unknown stays its own.
        long active = 0, locked = 0, unknown = 0, gap = 0, latest = 0;
        var perDay = new Dictionary<string, long>();
        var hourly = new Dictionary<int, long>();
        var perApp = new Dictionary<(string Date, string Path), long>();
        foreach (var (d, h, kind, path, ms) in Rows(db, "SELECT local_date, local_hour, kind, app_path, SUM(duration_ms) FROM windows_segments GROUP BY local_date, local_hour, kind, app_path",
                     r => (r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3), L(r, 4))))
        {
            var app = kind == "app";
            if (app) perApp[(d, path)] = perApp.GetValueOrDefault((d, path)) + ms;
            if (kind != "gap") perDay[d] = perDay.GetValueOrDefault(d) + (app ? ms : 0);
            if (app && d == newest) latest += ms;
            if (string.CompareOrdinal(d, from) < 0 || string.CompareOrdinal(d, newest) > 0) continue;
            switch (kind)
            {
                case "app":
                    active += ms;
                    hourly[h] = hourly.GetValueOrDefault(h) + ms;
                    break;
                case "locked": locked += ms; break;
                case "gap": gap += ms; break;
                default: unknown += ms; break;
            }
        }
        var kinds = new KindTotals(active, locked, unknown, gap);
        // A day holding locked or unknown time but no app time is still a
        // RECORDED day, at zero - the sampler was running.
        List<DailyPoint> DailyFrom(string start) => Days.Fill(perDay.Where(x => string.CompareOrdinal(x.Key, start) >= 0).Select(x => (x.Key, x.Value)));
        var days = perDay.Keys.Count(d => string.CompareOrdinal(d, from) >= 0);
        var daily = DailyFrom(from);

        // The two stacked charts, each ranked by its OWN measure: the apps you
        // spend longest in are not the ones you open most. Read over all
        // history; each range takes its slice below.
        var all = From(newest, Scope.All);
        var names = new Dictionary<string, string>();
        var time = new List<StackInput>();
        var appKeys = new HashSet<string>();
        foreach (var ((d, path), ms) in perApp.OrderBy(x => x.Key.Date, StringComparer.Ordinal).ThenBy(x => x.Key.Path, StringComparer.Ordinal))
        {
            var n = resolve(path);
            names[n.Key] = n.Name;
            time.Add(new StackInput(d, n.Key, ms));
            if (string.CompareOrdinal(d, from) >= 0) appKeys.Add(n.Key);
        }
        var starts = new Dictionary<long, SessionBucket>();
        var visits = Visits.Stitch(Sessions(db, all, newest, resolve, starts));
        var opens = Visits.OpensByDay(visits, starts);
        var recorded = (from == all ? daily : DailyFrom(all)).Where(p => p.Ms is not null).Select(p => p.Date).ToList();

        Dictionary<int, StackData> Ranged(List<StackInput> rows) => Scope.Ranges.ToDictionary(d => d, d =>
        {
            var start = From(newest, new Scope(d));
            bool In(string date) => string.CompareOrdinal(date, start) >= 0;
            var (series, points) = Stack.ByApp(rows.Where(r => In(r.Date)), recorded.Where(In));
            return new StackData(series, series.Select(s => s.Id is null ? "Other" : names.GetValueOrDefault(s.Id, s.Id)).ToList(), points);
        });

        return new OverviewData(first, newest, latest, days > 0 ? kinds.Active / days : 0, kinds.Active, days, appKeys.Count, kinds,
            daily, Days.FillHours(hourly), Ranged(time), Ranged(opens)) { Pages = WithPages(time) };
    });

    /// <summary>The keys whose all-time total earns a detail page.</summary>
    internal static HashSet<string> WithPages(IEnumerable<StackInput> time) =>
        [.. time.GroupBy(r => r.Id).Where(g => EarnsDetailPage(g.Sum(r => r.Value))).Select(g => g.Key)];

    /// <summary>Active time per day across all history, for the heat map: days with data only.</summary>
    public List<(string Date, long Total)> HeatmapDays() => With(db =>
        Rows(db, """
            SELECT local_date, SUM(CASE WHEN kind = 'app' THEN duration_ms ELSE 0 END)
              FROM windows_segments WHERE kind <> 'gap' GROUP BY local_date ORDER BY local_date
            """, r => (r.GetString(0), L(r, 1))));

    public Dictionary<string, (string Name, long Total)> TopApps() => With(db =>
    {
        var resolve = Resolver(db);
        var hidden = AppPrefs.ReadHidden(db);
        return TopOf(Rows(db, "SELECT local_date, app_path, SUM(duration_ms) FROM windows_segments WHERE kind = 'app' GROUP BY local_date, app_path",
                r => (D: r.GetString(0), N: resolve(r.GetString(1)), Ms: L(r, 2)))
            .Where(x => x.Ms > 0 && !hidden.Contains(x.N.Key))
            .Select(x => (x.D, x.N.Key, x.N.Name, x.Ms)));
    });

    /// <summary>Each day's biggest thing: its name and its amount. A tie goes to the first name, so a reload never changes it.</summary>
    internal static Dictionary<string, (string Name, long Total)> TopOf(IEnumerable<(string Date, string Key, string Name, long Total)> rows) =>
        rows.GroupBy(x => x.Date).ToDictionary(d => d.Key, d => d.GroupBy(x => x.Key)
            .Select(a => (a.First().Name, Total: a.Sum(x => x.Total)))
            .OrderByDescending(a => a.Total).ThenBy(a => a.Name, StringComparer.Ordinal).First());

    // ---- By App ------------------------------------------------------------------------------

    public ByAppData ByApp(Scope scope) => With(db =>
    {
        var newest = Newest(db);
        if (newest is null) return new ByAppData([], 0);
        var from = From(newest, scope);
        var resolve = Resolver(db);
        var hidden = AppPrefs.ReadHidden(db);

        var apps = new Dictionary<string, AppRow>();
        var days = new Dictionary<string, HashSet<string>>();
        foreach (var (d, path, ms) in Rows(db, "SELECT local_date, app_path, SUM(duration_ms) FROM windows_segments WHERE kind = 'app' AND local_date >= $p0 AND local_date <= $p1 GROUP BY local_date, app_path",
                     r => (r.GetString(0), r.GetString(1), L(r, 2)), from, newest))
        {
            var n = resolve(path);
            if (!apps.TryGetValue(n.Key, out var row))
            {
                apps[n.Key] = row = new AppRow { Key = n.Key, Name = n.Name, BaseName = n.BaseName, System = n.System, Hidden = hidden.Contains(n.Key) };
                days[n.Key] = [];
            }
            row.Ms += ms;
            days[n.Key].Add(d);
        }

        // Opens are VISITS: alt-tabbing away and back is three spans of one app.
        var opens = Visits.Counts(Visits.Stitch(Sessions(db, from, newest, resolve)));
        var total = apps.Values.Sum(a => a.Ms);
        foreach (var a in apps.Values)
        {
            a.Days = days[a.Key].Count;
            a.Opens = opens.GetValueOrDefault(a.Key);
            a.Share = total > 0 ? (double)a.Ms / total * 100 : 0;
            a.Detailed = EarnsDetailPage(a.Ms);
            a.Listed = AppList.IsListed(a.Ms, a.Opens, a.Days);
        }
        var list = apps.Values.Where(a => a.Ms > 0).OrderByDescending(a => a.Ms).ToList();
        // If nothing clears the bar, show everything: an empty table above a
        // button is worse than a table of small numbers.
        if (list.Count > 0 && list.All(a => !a.Listed)) foreach (var a in list) a.Listed = true;
        return new ByAppData(list, DaysWithData(db, from, newest));
    });

    // ---- App detail -----------------------------------------------------------------------------

    /// <summary>One app in the range, or null when it has no time in it (see <see cref="AppExists"/>).</summary>
    public AppDetail? AppDetailFor(string key, Scope scope) => With(db =>
    {
        var newest = Newest(db);
        if (newest is null) return null;
        var from = From(newest, scope);
        var resolve = Resolver(db);

        Named? app = null;
        long ms = 0, all = 0;
        var byDate = new Dictionary<string, long>();
        var byHour = new Dictionary<int, long>();
        var byPath = new Dictionary<string, long>();
        var members = new Dictionary<string, (string Name, long Ms)>();
        foreach (var (path, d, h, dur) in Rows(db, "SELECT app_path, local_date, local_hour, SUM(duration_ms) FROM windows_segments WHERE kind = 'app' AND local_date >= $p0 AND local_date <= $p1 GROUP BY app_path, local_date, local_hour",
                     r => (r.GetString(0), r.GetString(1), r.GetInt32(2), L(r, 3)), from, newest))
        {
            all += dur;
            var n = resolve(path);
            if (n.Key != key) continue;
            // A merged-in app's rows carry the target's key and name, so any
            // row names the page; SourceKey says whose they were.
            app = n;
            ms += dur;
            byDate[d] = byDate.GetValueOrDefault(d) + dur;
            byHour[h] = byHour.GetValueOrDefault(h) + dur;
            byPath[path] = byPath.GetValueOrDefault(path) + dur;
            if (n.SourceKey != key)
            {
                var (name, sum) = members.GetValueOrDefault(n.SourceKey, (n.SourceName, 0L));
                members[n.SourceKey] = (name, sum + dur);
            }
        }
        if (app is null || ms <= 0) return null;

        var starts = new Dictionary<long, SessionBucket>();
        var visits = Visits.Stitch(Sessions(db, from, newest, resolve, starts));
        var (count, median, longest) = Visits.Stats(visits, key);
        var (opensByDate, opensByHour) = Visits.OpenBuckets(visits, key, starts);
        var dates = byDate.Keys.Order(StringComparer.Ordinal).ToList();

        return new AppDetail(app.Key, app.Name, app.BaseName, app.System, ms, count, dates.Count, all > 0 ? (double)ms / all * 100 : 0,
            median, longest,
            dates.Select(d => new DailyPoint(d, byDate[d])).ToList(),
            // Every day with TIME gets an opens column, even with no open of its
            // own: a day carried by a visit begun the night before is a real zero.
            dates.Select(d => new DailyPoint(d, opensByDate.GetValueOrDefault(d))).ToList(),
            Days.FillHours(byHour),
            Days.FillHours(opensByHour.ToDictionary(kv => kv.Key, kv => (long)kv.Value)),
            byPath.OrderByDescending(kv => kv.Value).Select(kv => new AppIdentity(kv.Key, kv.Value)).ToList(),
            newest,
            members.Select(m => new AppMember(m.Key, m.Value.Name, m.Value.Ms)).OrderByDescending(m => m.Ms).ToList());
    });

    /// <summary>Whether anything ever recorded resolves to this key, whatever the range.</summary>
    public bool AppExists(string key) => AppNamesByKey().ContainsKey(key);

    /// <summary>Every app ever seen: as shown, and as it would be without a rename.</summary>
    public Dictionary<string, (string Name, string Base)> AppNamesByKey() => With(db =>
    {
        var resolve = Resolver(db);
        var map = new Dictionary<string, (string, string)>();
        foreach (var path in Rows(db, "SELECT DISTINCT app_path FROM windows_segments WHERE kind = 'app'", r => r.GetString(0)))
        {
            var n = resolve(path);
            map.TryAdd(n.Key, (n.Name, n.BaseName));
        }
        return map;
    });

    /// <summary>The name a raw identity shows, merge and rename applied - the Sync page's "currently in".</summary>
    public string DisplayName(string path)
    {
        var r = AppNames.Resolve(path);
        if (!DatabaseExists) return r.Name;
        try { return With(db => Resolver(db)(path).Name); }
        catch (SqliteException) { return r.Name; }
    }

    // ---- Colours --------------------------------------------------------------------------------

    /// <summary>
    /// Display name to colour. Brands first, then a palette by ALL-TIME rank,
    /// so an app keeps its colour across ranges and pages. A renamed app keeps
    /// its original's colour; the user's own colour wins over everything.
    /// </summary>
    public Dictionary<string, string> ColorMap() => With(db =>
    {
        var resolve = Resolver(db);
        var totals = new Dictionary<string, long>();
        var renamed = new Dictionary<string, string>();
        var shownAs = new Dictionary<string, string>();
        foreach (var (path, ms) in Rows(db, "SELECT app_path, SUM(duration_ms) FROM windows_segments WHERE kind = 'app' GROUP BY app_path", r => (r.GetString(0), L(r, 1))))
        {
            var n = resolve(path);
            totals[n.BaseName] = totals.GetValueOrDefault(n.BaseName) + ms;
            if (n.Name != n.BaseName) renamed[n.Name] = n.BaseName;
            shownAs[n.Key] = n.Name;
        }
        var local = AppColors.ReadLocal(coloursPath);
        var map = AppColors.Assign(totals.OrderByDescending(kv => kv.Value).Select(kv => kv.Key), local);
        foreach (var (name, @base) in renamed)
            map[name] = AppColors.Brand(name, local) ?? map.GetValueOrDefault(@base, AppColors.Other);
        foreach (var (key, color) in ColorOverrides.Read(db))
            if (shownAs.TryGetValue(key, out var name)) map[name] = color;
        return map;
    });

    /// <summary>App key to the colour the user chose for it.</summary>
    public Dictionary<string, string> ColorOverrideMap() => With(ColorOverrides.Read);

    // ---- Sync Status -------------------------------------------------------------------------

    private const string RunColumns = "id, started_at, finished_at, status, rows_read, rows_inserted, rows_skipped, backup_status, duration_ms, error";

    private static SyncRun Run(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), S(r, 2), r.GetString(3), L(r, 4), L(r, 5), L(r, 6), S(r, 7), r.IsDBNull(8) ? null : r.GetInt64(8), S(r, 9));

    private static long Failures(SqliteConnection db) =>
        (long)(Scalar(db, "SELECT COUNT(*) FROM sync_log WHERE status = 'failed' AND id > COALESCE((SELECT MAX(id) FROM sync_log WHERE status = 'success'), 0)") ?? 0L);

    /// <summary>The newest save and how many have failed in a row, without <see cref="Sync"/>'s totals over all history.</summary>
    public SaveHealth Saves() => With(db =>
        new SaveHealth(Rows(db, $"SELECT {RunColumns} FROM sync_log ORDER BY id DESC LIMIT 1", Run).FirstOrDefault(), Failures(db)));

    public SyncData Sync(int limit = 25, int offset = 0) => With(db =>
    {
        var runs = Rows(db, $"SELECT {RunColumns} FROM sync_log ORDER BY id DESC LIMIT $p0 OFFSET $p1", Run, limit, offset);
        var total = (long)(Scalar(db, "SELECT COUNT(*) FROM sync_log") ?? 0L);
        var last = Rows(db, $"SELECT {RunColumns} FROM sync_log WHERE status = 'success' ORDER BY id DESC LIMIT 1", Run).FirstOrDefault();
        double? hours = last?.FinishedAt is { } f && Time.TryParse(f, out var t) ? Math.Max(0, (DateTime.UtcNow - t).TotalHours) : null;
        var failures = Failures(db);

        var span = Rows(db, "SELECT MIN(local_date), MAX(local_date) FROM windows_segments WHERE kind <> 'gap'", r => (S(r, 0), S(r, 1))).First();
        var stored = span.Item1 is null ? KindTotals.Empty : Kinds(db, "0000-00-00", "9999-99-99");
        var days = span.Item1 is null ? 0 : DaysWithData(db, span.Item1, span.Item2!);
        var since = RecentErrors.Since(DateTime.UtcNow);
        var errors = new RecentErrors(
            Rows(db, "SELECT started_at, error FROM sync_log WHERE error IS NOT NULL AND started_at >= $p0 ORDER BY id DESC LIMIT $p1", r => (r.GetString(0), r.GetString(1)), since, RecentErrors.Max),
            (long)(Scalar(db, "SELECT COUNT(*) FROM sync_log WHERE error IS NOT NULL AND started_at >= $p0", since) ?? 0L));
        return new SyncData(runs, total, last, hours, failures, stored, days, span.Item1, span.Item2) { Errors = errors };
    });
}
