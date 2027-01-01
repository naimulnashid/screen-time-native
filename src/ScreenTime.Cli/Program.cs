using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using ScreenTime.Core;
using ScreenTime.Core.Collect;
using ScreenTime.Core.Data;
using ScreenTime.Core.Naming;
using ScreenTime.Core.Phones;
using ScreenTime.Core.Query;
using ScreenTime.Core.Sample;
using ScreenTime.Core.View;

namespace ScreenTime.Cli;

/// <summary>
/// <c>screentime</c>: the sampler and the ingest by hand, the diagnostics,
/// the import and the demo data. Everything the app does to the database can
/// be done and checked from here.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length == 0) return Usage();
        var rest = args[1..];
        try
        {
            return args[0] switch
            {
                "sample" => Sample(rest),
                "ingest" => IngestCommand(rest),
                "status" => Status(),
                "stats" => Stats(rest),
                "import-web" => ImportWeb(rest),
                "import-android" => ImportAndroid(rest),
                "phones" => Phones(rest),
                "inbox" => InboxCommand(rest),
                "merge-phone" => MergePhone(rest),
                "move-live" => MoveLive(rest),
                "names" => Names(rest),
                "demo-data" => DemoCommand.Run(rest),
                "where" => Where(),
                _ => Usage(),
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException
                                      or HttpRequestException or System.Security.Cryptography.CryptographicException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    private static int Usage()
    {
        Console.WriteLine("""
            screentime sample [--out <dir>] [--seconds N] [--no-ingest]
                Run the sampler in this console (Ctrl+C stops it cleanly). With --out,
                a separate folder, so it can run beside the installed one.
            screentime ingest [--keep] [--no-phones]
                Fold the sampler's spans into the database now, as Sync now does,
                and empty the phones' cloud inbox when one is set.
            screentime status
                Is the sampler running, and what is it recording?
            screentime stats [--days N]
                Totals and the top apps.
            screentime import-web --db <web backup .db> [--config <collector.json>] [--logos <dir>]... [--colours <app-colours.json>]
                Copy the web dashboard's laptop history, up to where this sampler began.
            screentime import-android --db <web backup .db> [--logos <web public\apps_logo dir>] [--colours <app-colours.json>]
                Copy the web dashboard's phone history once, with each phone's logos and brand colours.
            screentime phones [--days N]
                Each phone's figures, for comparing with the web dashboard.
            screentime move-live <folder> | --default
                Keep the working database in another folder, such as one no sync client watches, or back in the data folder.
            screentime inbox --url <https://...> --key <inbox-key.pem> [--tokens <json>]
                Point this PC at the phones' cloud inbox (tokens default to inbox-tokens.json beside the key).
            screentime inbox --create --url <https://...> --dir <folder>
                Create this PC's key and tokens there, and point the app at them. Prints the SQL to register them.
            screentime inbox --sql
                That SQL again (SHA-256 digests only).
            screentime inbox --pair [--port 7844] [--address 127.0.0.1]
                Answer a phone's "Set up" over the home network until Ctrl+C, as Add a phone does.
            screentime inbox --drain [--dry-run] [--retry-failed]
                Empty the inbox now, as every save does.
            screentime merge-phone [--from <old slug or id> --into <new slug or id> [--apply]]
                Fold a reinstalled phone app's old history into its new entry. Lists the phones without arguments.
            screentime names
                Every recorded identity resolved, and any two apps sharing a display name.
            screentime demo-data <dir> [--logos <logos dir>] [--days <n>]
                An invented history for screenshots. Prints the variables to point the app at it.
                --logos copies in the demo apps' logos from that folder (a mark, not usage).
            screentime where
                Where the data, the sampler and the logs live.
            """);
        return 2;
    }

    private static bool Flag(string[] args, string name) => args.Contains("--" + name);

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, "--" + name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static IEnumerable<string> Args(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i] == "--" + name) yield return args[i + 1];
    }

    private static string RequireDataDir() =>
        AppPaths.DataDir ?? throw new InvalidOperationException($"no data folder chosen. Set {AppPaths.DataDirVariable} or run the app once.");

    private static int Where()
    {
        var dir = AppPaths.DataDir;
        Console.WriteLine($"data folder : {dir ?? "(not chosen)"}");
        if (dir is not null)
        {
            Console.WriteLine($"database    : {AppPaths.DatabasePath(dir)}");
            Console.WriteLine($"backup      : {AppPaths.BackupPath(dir)}");
            Console.WriteLine($"logos       : {AppPaths.LogosDir(dir)}");
        }
        Console.WriteLine($"local       : {AppPaths.LocalDir}");
        Console.WriteLine($"sampler     : {AppPaths.SamplerDir}");
        Console.WriteLine($"logs        : {AppPaths.LogsDir}");
        var info = ScheduledTasks.Query(ScheduledTasks.SamplerTask);
        Console.WriteLine($"task        : {ScheduledTasks.SamplerTask}: {(info.Exists ? $"registered, {(info.Running ? "running" : "not running")}, last tried {info.LastRunUtc?.ToLocalTime():yyyy-MM-dd HH:mm}" : "NOT registered")}");
        return 0;
    }

    private static int Sample(string[] args)
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        var outDir = Arg(args, "out");
        var sampler = new Sampler(new SamplerOptions
        {
            OutDir = outDir ?? AppPaths.SamplerDir,
            RunSeconds = int.TryParse(Arg(args, "seconds"), out var s) ? s : 0,
            // A test folder is not what the database is fed from.
            Ingest = outDir is null && !Flag(args, "no-ingest"),
            Log = m => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {m}"),
            Cancel = cancel.Token,
        });
        return sampler.Run();
    }

    private static int IngestCommand(string[] args)
    {
        var r = Ingest.Run(new IngestOptions { Keep = Flag(args, "keep"), ForceBackup = true, DrainInbox = !Flag(args, "no-phones") });
        Console.WriteLine(r.Describe());
        Console.WriteLine($"files {r.Files}, spans {r.Read}, new segments {r.Inserted}, already present {r.Skipped}, malformed {r.Malformed}, removed {r.Removed}, backup {r.BackupStatus ?? "-"}, {r.DurationMs} ms");
        return r.Status == "success" ? 0 : 1;
    }

    private static int Status()
    {
        var s = SamplerStatus.Read(AppPaths.SamplerDir);
        Console.WriteLine(s.Alive ? $"sampler running, last tick {s.StaleSeconds}s ago, since {s.Started}" : $"sampler NOT running (last heartbeat {s.Updated ?? "never"})");
        if (s.InFlight is { } f) Console.WriteLine($"in flight: {f.Kind} {(f.Kind == "app" ? AppNames.Resolve(f.App).Name : "")} for {Format.Duration(f.Ms)}");
        return s.Alive ? 0 : 1;
    }

    private static int Stats(string[] args)
    {
        var dir = RequireDataDir();
        var days = int.TryParse(Arg(args, "days"), out var n) ? n : Scope.AllDays;
        var q = new UsageQueries(AppPaths.DatabasePath(dir), AppPaths.ColoursPath(dir));
        if (!q.DatabaseExists) throw new InvalidOperationException("no database yet: " + q.DatabasePath);
        var scope = new Scope(days);
        var o = q.Overview(scope);
        var apps = q.ByApp(scope);
        var k = o.Kinds;
        Console.WriteLine($"rows {Format.Count(q.RowCount())}, latest day {o.LatestDate}, {o.DaysWithData} days with data in {scope.Label}");
        Console.WriteLine($"latest {Format.Duration(o.Latest)} | average {Format.Duration(o.DailyAverage)} | range {Format.Duration(o.Total)}");
        Console.WriteLine($"active {Format.Duration(k.Active)}, locked {Format.Duration(k.Locked)}, unattributed {Format.Duration(k.Unknown)} ({Format.Percent(k.UnknownShare)}), asleep {Format.Duration(k.Gap)}");
        Console.WriteLine($"{apps.Apps.Count} apps, {apps.Apps.Count(a => a.Listed)} listed, {apps.Apps.Count(a => a.Detailed)} with a detail page");
        foreach (var a in apps.Apps.Take(15)) Console.WriteLine($"  {a.Name,-32} {Format.Duration(a.Ms),9} {Format.Percent(a.Share),7} {a.Opens,6} opens {a.Days,4} days");
        foreach (var r in q.Sync(5).Runs) Console.WriteLine($"  run {r.Id} {r.StartedAt} {r.Status} read {r.RowsRead} new {r.RowsInserted} backup {r.BackupStatus} {r.Error}");
        return 0;
    }

    private static int ImportWeb(string[] args)
    {
        var source = Arg(args, "db") ?? throw new ArgumentException("--db <web backup .db> is required");
        var dir = RequireDataDir();
        using var db = LiveFolder.Open(dir, AppPaths.AllowSystemDrive || Flag(args, "allow-system-drive"));
        var sw = Stopwatch.StartNew();
        var r = WebImport.Run(db, source, AppPaths.SamplerDir);
        Console.WriteLine($"segments : {r.Rows} before the cutoff, {r.RowsNew} new here ({r.Rows - r.RowsNew} already present), {r.Clipped} clipped");
        Console.WriteLine($"cutoff   : {r.Cutoff ?? "none - this sampler has not recorded anything yet"}");
        Console.WriteLine($"runs {r.Runs}, renames {r.Renames}, colours {r.Colours} ({sw.ElapsedMilliseconds} ms)");

        if (Arg(args, "config") is { } config)
        {
            var json = JsonNode.Parse(File.ReadAllText(config));
            var settings = DeviceSettings.ForChange(dir);
            settings.DeviceLabel ??= json?["deviceLabel"]?.GetValue<string>();
            settings.Save(dir);
            Console.WriteLine($"settings : device '{settings.DeviceLabel}'");
        }
        var logos = Args(args, "logos").ToList();
        if (logos.Count > 0) Console.WriteLine($"logos    : {WebImport.CopyLogos(logos, AppPaths.LogosDir(dir))} copied");
        if (Arg(args, "colours") is { } colours)
        {
            var names = new UsageQueries(AppPaths.DatabasePath(dir)).AppNamesByKey().Values.SelectMany(v => new[] { v.Name, v.Base }).Distinct();
            Console.WriteLine($"colours  : {WebImport.CopyColours(colours, names, AppPaths.ColoursPath(dir))} brand colours added to colours.json");
        }

        UsageDb.Checkpoint(db);
        Console.WriteLine($"backup   : {UsageDb.Backup(db, AppPaths.BackupPath(dir))}");
        return 0;
    }

    private static int ImportAndroid(string[] args)
    {
        var source = Arg(args, "db") ?? throw new ArgumentException("--db <web backup .db> is required");
        var dir = RequireDataDir();
        using var db = LiveFolder.Open(dir, AppPaths.AllowSystemDrive || Flag(args, "allow-system-drive"));
        var sw = Stopwatch.StartNew();
        var r = PhoneImport.Run(db, source);
        Console.WriteLine($"phones   : {r.Devices}, apps {r.Apps}, runs {r.Runs} new, prefs {r.Prefs} ({sw.ElapsedMilliseconds} ms)");
        Console.WriteLine($"spans    : {r.Segments} app and {r.Screen} screen in the source; {r.SegmentsTouched} and {r.ScreenTouched} written or grown here");
        var mismatch = false;
        foreach (var (_, label, srcApps, hereApps, srcScreen, hereScreen) in r.Totals)
        {
            var same = srcApps == hereApps && srcScreen == hereScreen;
            Console.WriteLine($"  {label,-26} apps {srcApps,13:N0} / {hereApps,13:N0} ms   screen {srcScreen,13:N0} / {hereScreen,13:N0} ms   {(same ? "match" : "DIFFERENT")}");
            mismatch |= !same;
        }
        var phones = PhoneQueries.Devices(AppPaths.DatabasePath(dir));
        if (Arg(args, "logos") is { } logos)
            foreach (var phone in phones)
                Console.WriteLine($"logos    : {phone.Slug}: {WebImport.CopyLogos([Path.Combine(logos, phone.Slug)], AppPaths.PhoneLogosDir(dir, phone.Slug))} copied");
        if (Arg(args, "colours") is { } colours)
            foreach (var phone in phones)
            {
                var names = new PhoneQueries(AppPaths.DatabasePath(dir), phone.Id).AppNamesByKey().Values.SelectMany(v => new[] { v.Name, v.Base }).Distinct();
                Console.WriteLine($"colours  : {phone.Slug}: {WebImport.CopyColours(colours, names, AppPaths.PhoneColoursPath(dir, phone.Slug), phone.Slug)} brand colours");
            }
        UsageDb.Checkpoint(db);
        Console.WriteLine($"backup   : {UsageDb.Backup(db, AppPaths.BackupPath(dir))}");
        return mismatch ? 1 : 0;
    }

    /// <summary>Each phone's figures, all history unless --days: what the web dashboard's pages show, as text.</summary>
    private static int Phones(string[] args)
    {
        var dir = RequireDataDir();
        var path = AppPaths.DatabasePath(dir);
        var scope = new Scope(int.TryParse(Arg(args, "days"), out var d) ? d : Scope.AllDays);
        foreach (var phone in PhoneQueries.Devices(path))
        {
            var q = new PhoneQueries(path, phone.Id);
            var o = q.Overview(scope);
            var f = o.Phone!;
            var apps = q.ByApp(scope);
            var sync = q.Sync(1);
            Console.WriteLine($"{phone.Label} [{phone.Slug}] Android {phone.Release} (API {phone.Sdk}){(f.ScreenEvents ? "" : " - no screen events, headline is time in apps")}");
            Console.WriteLine($"  {o.FirstDate} .. {o.LatestDate}, {o.DaysWithData} days with data");
            Console.WriteLine($"  latest {o.Latest,12:N0} ms  per day {o.DailyAverage,12:N0} ms  all {o.Total,14:N0} ms ({Format.Duration(o.Total)})");
            if (f.ScreenEvents)
                Console.WriteLine($"  unlocks latest {f.UnlocksLatest}, per day {f.UnlocksPerDay}, all {f.UnlocksTotal}; in apps {f.InApps:N0} ms ({(o.Total > 0 ? (double)f.InApps / o.Total : 0):0.00}x)");
            Console.WriteLine($"  {o.AppCount} apps, {apps.Apps.Count(a => a.Detailed)} with pages; top five:");
            foreach (var a in apps.Apps.Take(5)) Console.WriteLine($"    {a.Name,-30} {a.Ms,13:N0} ms {a.Opens,6} opens {a.Days,4}d");
            Console.WriteLine($"  runs {sync.TotalRuns}, last success {sync.LastSuccess?.FinishedAt ?? "never"}, reach {(sync.ReachHours is { } h ? Math.Round(h) + " h" : "-")}");
        }
        return 0;
    }

    private static int InboxCommand(string[] args)
    {
        var dir = RequireDataDir();
        var settings = DeviceSettings.ForChange(dir);
        if (Flag(args, "drain"))
        {
            if (settings.Inbox is not { IsSet: true } inbox) throw new InvalidOperationException("no inbox is set; run screentime inbox --url ... --key ... first");
            using var db = LiveFolder.Open(dir, AppPaths.AllowSystemDrive);
            var r = Inbox.DrainAsync(db, inbox, AppPaths.BackupPath(dir), Console.WriteLine,
                retryFailed: Flag(args, "retry-failed"), dryRun: Flag(args, "dry-run")).GetAwaiter().GetResult();
            Console.WriteLine($"landed {r.Landed}, failed {r.Failed}, {r.RowsWritten} segments written, backup {r.BackupStatus ?? "not needed"}");
            return r.Failed > 0 ? 1 : 0;
        }
        if (Flag(args, "create"))
        {
            if (settings.Inbox is { IsSet: true } old)
                throw new InvalidOperationException($"an inbox is already set, with its key at {old.KeyPath}. A new key means setting every phone up again; to do that, remove Inbox from settings.json first.");
            var made = InboxSetup.Create(Arg(args, "url") ?? throw new ArgumentException("--url <https://...> is required"),
                Arg(args, "dir") ?? InboxSetup.SuggestedDir(dir), dir, AppPaths.ReadLocation().AllowSystemDrive);
            settings.Inbox = made;
            settings.Save(dir);
            Console.WriteLine($"key and tokens in {Path.GetDirectoryName(made.KeyPath)}. Back them up.\n\nRun this in the Supabase project's SQL editor:\n");
            return PrintSql(made);
        }
        if (Flag(args, "sql") || Flag(args, "pair"))
        {
            if (settings.Inbox is not { IsSet: true } set) throw new InvalidOperationException("no inbox is set; run screentime inbox --create first");
            return Flag(args, "sql") ? PrintSql(set) : Pair(set, int.Parse(Arg(args, "port") ?? $"{PairingServer.DefaultPort}", CultureInfo.InvariantCulture), Arg(args, "address"));
        }
        var url = Arg(args, "url") ?? throw new ArgumentException("--url <https://...> is required");
        var key = Arg(args, "key") ?? throw new ArgumentException("--key <inbox-key.pem> is required");
        if (!url.StartsWith("https://", StringComparison.Ordinal)) throw new ArgumentException("the inbox address must be https://");
        var next = new InboxSettings { Url = url.TrimEnd('/'), KeyPath = Path.GetFullPath(key), TokensPath = Arg(args, "tokens") is { } t ? Path.GetFullPath(t) : null };
        // Checked before saving: a key or tokens file that does not load would
        // only show up later, as a note in every save's log.
        using (var k = Inbox.LoadKey(next.KeyPath)) Console.WriteLine($"key      : {Inbox.Fingerprint(Inbox.PublicKeyB64(k))}");
        Inbox.LoadTokens(next);
        Console.WriteLine($"tokens   : {next.ResolvedTokensPath}");
        settings.Inbox = next;
        settings.Save(dir);
        Console.WriteLine($"inbox    : {next.Url} (emptied with every save and on Sync now)");
        return 0;
    }

    private static int PrintSql(InboxSettings cfg)
    {
        var (drain, ingest) = Inbox.LoadTokens(cfg);
        Console.WriteLine(InboxSetup.Sql(drain, ingest));
        return 0;
    }

    private static int Pair(InboxSettings cfg, int port, string? address)
    {
        using var server = PairingServer.Start(cfg, port, address is null ? null : System.Net.IPAddress.Parse(address));
        server.Answered += r => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {r}");
        foreach (var a in address is null ? PairingServer.LanAddresses() : [address]) Console.WriteLine($"address : http://{a}:{server.Port}");
        Console.WriteLine($"token   : ingestToken in {cfg.ResolvedTokensPath}\nPC key  : {server.Fingerprint}\nWaiting for the phone. Ctrl+C to stop.");
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }

    /// <summary>Lists the phones, shows what a merge would move, or merges after a backup.</summary>
    private static int MergePhone(string[] args)
    {
        var dir = RequireDataDir();
        var apply = Flag(args, "apply");
        using var db = apply ? LiveFolder.Open(dir, AppPaths.AllowSystemDrive) : UsageDb.OpenRead(AppPaths.DatabasePath(dir));
        if (Arg(args, "from") is not { } from || Arg(args, "into") is not { } into)
        {
            foreach (var p in PhoneMerge.Phones(db)) Console.WriteLine($"{p.Slug,-28} {p.Id}  {p.Label}  {p.FirstSeen[..10]} to {p.LastSeen[..10]}");
            Console.WriteLine("Pass --from <old> --into <new> to see a merge; add --apply to write it.");
            return 0;
        }
        var plan = PhoneMerge.Plan(db, from, into);
        foreach (var t in plan.Tables) Console.WriteLine($"{t.Table,-18} move {t.Moves}{(t.Drops > 0 ? $", drop {t.Drops} the new entry has its own reading of" : "")}");
        if (plan.SharedDays.Count > 0)
        {
            // They should agree closely. A large gap means this is not the same history.
            Console.WriteLine($"{plan.Measure} on the days both hold (the first and last are partial):");
            foreach (var d in plan.SharedDays) Console.WriteLine($"  {d.Date}  old {Format.Duration(d.OldMs),8}  new {Format.Duration(d.NewMs),8}");
        }
        if (!apply)
        {
            Console.WriteLine("Dry run. Add --apply to merge.");
            return 0;
        }
        var safety = Path.Combine(dir, $"screen-time.pre-merge-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        if (UsageDb.Backup(db, safety) is var status and not "ok") throw new InvalidOperationException($"backup {status}; nothing merged");
        PhoneMerge.Merge(db, plan);
        UsageDb.Checkpoint(db);
        Console.WriteLine($"merged. Before it: {safety}. Regular backup: {UsageDb.Backup(db, AppPaths.BackupPath(dir))}");
        return 0;
    }

    private static int MoveLive(string[] args)
    {
        var dir = RequireDataDir();
        if (args.Length == 0) return Usage();
        // The sampler asks for the path at every save, so it may run on. An open
        // window or tray would go on watching the old file. Names match in any
        // case, so this command (screentime.exe) finds itself.
        var others = Process.GetProcessesByName("ScreenTime").Count(p => p.Id != Environment.ProcessId);
        if (!AppPaths.IsDemoRun && others > (SamplerStatus.Read(AppPaths.SamplerDir).Alive ? 1 : 0))
            throw new InvalidOperationException("Screen Time is open. Exit it (tray icon included), then try again. The sampler can stay running.");
        var (from, to) = LiveFolder.Move(dir, Flag(args, "default") ? null : args[0], AppPaths.AllowSystemDrive || Flag(args, "allow-system-drive"));
        Console.WriteLine($"database : {to} (every row matches)\nold copy : {from}\nThe old copy is no longer used. Delete it once the next save has landed.");
        return 0;
    }

    /// <summary>Every identity resolved, and any display name two keys share (they would share a colour and a logo).</summary>
    private static int Names(string[] args)
    {
        var dir = RequireDataDir();
        using var db = UsageDb.OpenRead(AppPaths.DatabasePath(dir));
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT app_path FROM windows_segments WHERE kind = 'app'";
        var ids = new List<string>();
        using (var r = cmd.ExecuteReader()) while (r.Read()) ids.Add(r.GetString(0));
        var resolved = ids.Select(i => (Id: i, App: AppNames.Resolve(i))).ToList();
        Console.WriteLine($"{ids.Count} recorded identities -> {resolved.Select(r => r.App.Key).Distinct().Count()} apps");
        var clashes = resolved.GroupBy(r => r.App.Name).Where(g => g.Select(r => r.App.Key).Distinct().Count() > 1).ToList();
        foreach (var g in clashes) Console.WriteLine($"  DUPLICATE NAME '{g.Key}': {string.Join(", ", g.Select(r => r.App.Key).Distinct())}");
        if (Flag(args, "list"))
            foreach (var g in resolved.GroupBy(r => r.App.Key).OrderBy(g => g.First().App.Name))
                Console.WriteLine($"  {g.First().App.Name} [{g.Key}]: {string.Join(", ", g.Select(r => r.Id))}");
        return clashes.Count == 0 ? 0 : 1;
    }
}
