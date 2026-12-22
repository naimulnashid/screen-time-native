using ScreenTime.Core.Data;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Phones;

/// <summary>
/// Folds a phone's old history into the id its reinstalled app reports under.
/// </summary>
/// <remarks>
/// <para>The phone app's id is a random one in its own settings, so uninstalling
/// it forgets the id and the reinstalled app reports as a new phone, holding
/// only what Android still had. History moves old to new, because the phone
/// goes on sending the new id, and the new entry takes the old slug back, so
/// the logos and colours filed under it still match.</para>
/// <para><b>Where the two overlap the NEW rows win and the old ones are
/// dropped.</b> Never "keep both and let the key decide": both are readings of
/// the same Android events, but Android shifts its stored events after a clock
/// change, and two readings of one phone were once found the same sessions
/// 10.25 s apart, so no key matched and each would have counted twice. An old
/// row is kept only if it ENDS by the time the new entry's first row
/// starts. <see cref="MergePlan.SharedDays"/> shows both readings of the days
/// they share, so that choice can be checked before it is made.</para>
/// </remarks>
public static class PhoneMerge
{
    /// <summary>Session tables: the overlap is resolved by time.</summary>
    private static readonly string[] Timed = ["android_segments", "android_screen"];

    /// <summary>Keyed tables: the new entry's row wins a clash.</summary>
    private static readonly string[] Keyed = ["android_apps", "android_renames", "android_colours", "android_hidden", "android_merges"];

    public sealed record Phone(string Id, string Slug, string Label, string Model, string FirstSeen, string LastSeen);

    /// <param name="Moves">Rows the new entry takes over (for a keyed table, at most: its own win a clash).</param>
    /// <param name="Drops">Rows the new entry has its own reading of.</param>
    public sealed record TableCount(string Table, long Moves, long Drops);

    public sealed record SharedDay(string Date, long OldMs, long NewMs);

    /// <param name="Measure">What <paramref name="SharedDays"/> compares: screen-on, or app time below Android 9.</param>
    public sealed record MergePlan(Phone From, Phone Into, IReadOnlyList<TableCount> Tables, string Measure, IReadOnlyList<SharedDay> SharedDays);

    public static IReadOnlyList<Phone> Phones(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT device_id, slug, label, model, first_seen_utc, last_seen_utc FROM android_devices ORDER BY label, first_seen_utc";
        using var r = cmd.ExecuteReader();
        var list = new List<Phone>();
        while (r.Read()) list.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));
        return list;
    }

    /// <summary>What a merge would do; writes nothing. Either phone by slug or id.</summary>
    public static MergePlan Plan(SqliteConnection db, string fromKey, string intoKey)
    {
        var phones = Phones(db);
        Phone Find(string key) => phones.FirstOrDefault(p => p.Id == key || p.Slug == key) ?? throw new InvalidOperationException($"no such phone: {key}");
        var from = Find(fromKey);
        var into = Find(intoKey);
        if (from.Id == into.Id) throw new InvalidOperationException("from and into are the same phone");
        // Two DIFFERENT phones would interleave their days into one chart, with
        // nothing on the page to say so.
        if (from.Model != into.Model) throw new InvalidOperationException($"these are different phones: \"{from.Model}\" and \"{into.Model}\"");

        long Count(string table, string and = "", params (string, object?)[] args) =>
            (long)UsageDb.Scalar(db, $"SELECT COUNT(*) FROM {table} WHERE device_id = $from{and}", [("$from", from.Id), .. args])!;
        var tables = new List<TableCount>();
        foreach (var t in Timed)
        {
            var all = Count(t);
            var moves = Cutoff(db, t, into.Id) is { } c ? Count(t, " AND end_utc <= $c", ("$c", c)) : all;
            tables.Add(new(t, moves, all - moves));
        }
        foreach (var t in Keyed.Append("android_sync_log")) tables.Add(new(t, Count(t), 0));

        var measure = "screen-on";
        var days = Shared(db, from.Id, into.Id, "android_screen", " AND kind = 'screen_on'");
        if (days.Count == 0)
        {
            measure = "app time";
            days = Shared(db, from.Id, into.Id, "android_segments", "");
        }
        return new(from, into, tables, measure, days);
    }

    /// <summary>Where the new entry's own history begins, or null when it has none.</summary>
    private static string? Cutoff(SqliteConnection db, string table, string into) =>
        UsageDb.Scalar(db, $"SELECT MIN(start_utc) FROM {table} WHERE device_id = $into", ("$into", into)) as string;

    private static List<SharedDay> Shared(SqliteConnection db, string from, string into, string table, string and)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
            SELECT local_date, SUM(CASE WHEN device_id = $from THEN duration_ms ELSE 0 END) AS old_ms,
                   SUM(CASE WHEN device_id = $into THEN duration_ms ELSE 0 END) AS new_ms
              FROM {table} WHERE device_id IN ($from, $into){and}
             GROUP BY local_date HAVING old_ms > 0 AND new_ms > 0 ORDER BY local_date
            """;
        cmd.Parameters.AddWithValue("$from", from);
        cmd.Parameters.AddWithValue("$into", into);
        using var r = cmd.ExecuteReader();
        var list = new List<SharedDay>();
        while (r.Read()) list.Add(new(r.GetString(0), r.GetInt64(1), r.GetInt64(2)));
        return list;
    }

    /// <summary>All of it, in one transaction, or none.</summary>
    public static void Merge(SqliteConnection db, MergePlan plan)
    {
        var (from, into) = (plan.From, plan.Into);
        UsageDb.Exec(db, "BEGIN IMMEDIATE");
        try
        {
            void Run(string sql, params (string, object?)[] more) =>
                UsageDb.Exec(db, sql, [.. new[] { ("$from", (object?)from.Id), ("$into", into.Id) }.Where(p => sql.Contains(p.Item1)), .. more]);

            foreach (var t in Timed)
            {
                if (Cutoff(db, t, into.Id) is { } c) Run($"UPDATE OR IGNORE {t} SET device_id = $into WHERE device_id = $from AND end_utc <= $c", ("$c", c));
                else Run($"UPDATE OR IGNORE {t} SET device_id = $into WHERE device_id = $from");
                Run($"DELETE FROM {t} WHERE device_id = $from");
            }
            // App merges are one level deep (AppPrefs): an old one that would
            // chain with one of the new entry's gives way to it.
            Run("""
                DELETE FROM android_merges WHERE device_id = $from AND (
                  app_key IN (SELECT into_key FROM android_merges WHERE device_id = $into)
                  OR into_key IN (SELECT app_key FROM android_merges WHERE device_id = $into))
                """);
            foreach (var t in Keyed)
            {
                Run($"UPDATE OR IGNORE {t} SET device_id = $into WHERE device_id = $from");
                Run($"DELETE FROM {t} WHERE device_id = $from");
            }
            Run("UPDATE android_sync_log SET device_id = $into WHERE device_id = $from");

            // The old row first: slug is UNIQUE, and the new entry may take it.
            // The shorter one is the un-numbered one, which an upload picks too.
            Run("DELETE FROM android_devices WHERE device_id = $from");
            Run("UPDATE android_devices SET slug = $slug, first_seen_utc = MIN(first_seen_utc, $first) WHERE device_id = $into",
                ("$slug", from.Slug.Length <= into.Slug.Length ? from.Slug : into.Slug), ("$first", from.FirstSeen));
            UsageDb.Exec(db, "COMMIT");
        }
        catch
        {
            UsageDb.Exec(db, "ROLLBACK");
            throw;
        }
    }
}
