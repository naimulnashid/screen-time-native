using ScreenTime.Core.Data;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Naming;

public enum MergeError
{
    None,
    UnknownApp,
    SameApp,
}

/// <summary>
/// Two choices the user makes about apps on the By App page: hiding one, and
/// merging one into another. Stored beside renames and colours (schema 2),
/// keyed the same way, by the RESOLVED app key: the web dashboard's
/// <c>app_hidden</c> and <c>app_merges</c> without its device column; a
/// phone's are <c>android_hidden</c> and <c>android_merges</c>, with it.
/// </summary>
/// <remarks>
/// <para><b>Hiding is a view choice.</b> A hidden app leaves the By App list,
/// grid and both rankings, and nothing else: totals, charts and every other
/// page still count it, or the apps would stop summing to the active total.</para>
/// <para><b>Merging is a naming choice</b>, like a rename one level up: the
/// merged app is read as part of its target everywhere, exactly as
/// <see cref="AppNames"/> folds a versioned WindowsApps folder into one app.
/// The target's Merged apps card lists it and separates it again. No time
/// moves.</para>
/// <para>One level only: a target is never itself merged. Merging into a
/// merged app stores the merge against ITS target, and merging an app others
/// were merged into carries them along, so a lookup is one step and a chain
/// can never loop.</para>
/// </remarks>
public static class AppPrefs
{
    /// <summary>
    /// The table and the condition that pick one device's rows: this PC's
    /// tables when <paramref name="phone"/> is null, else the phone's
    /// <c>android_*</c> table with its device id (keys are packages there).
    /// </summary>
    private static (string Table, string Where, string Cols, string Vals, string Conflict, (string, object?)[] Args) On(string table, string? phone) =>
        phone is null
            ? (table, "1 = 1", "", "", "app_key", [])
            : ("android_" + table[4..], "device_id = $d", "device_id, ", "$d, ", "device_id, app_key", [("$d", phone)]);

    private static (string, object?)[] With((string, object?)[] device, params (string, object?)[] args) => [.. device, .. args];

    /// <summary>App key to the key it is merged into.</summary>
    public static Dictionary<string, string> ReadMerges(SqliteConnection db, string? phone = null)
    {
        var t = On("app_merges", phone);
        return ReadPairs(db, $"SELECT app_key, into_key FROM {t.Table} WHERE {t.Where}", phone);
    }

    /// <summary>App keys hidden from the By App page.</summary>
    public static HashSet<string> ReadHidden(SqliteConnection db, string? phone = null)
    {
        var t = On("app_hidden", phone);
        return [.. ReadPairs(db, $"SELECT app_key, app_key FROM {t.Table} WHERE {t.Where}", phone).Keys];
    }

    private static Dictionary<string, string> ReadPairs(SqliteConnection db, string sql, string? phone)
    {
        var map = new Dictionary<string, string>();
        try
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            if (phone is not null) cmd.Parameters.AddWithValue("$d", phone);
            using var r = cmd.ExecuteReader();
            while (r.Read()) map[r.GetString(0)] = r.GetString(1);
        }
        catch (SqliteException)
        {
            // "no such table" on a database no write path has touched yet.
        }
        return map;
    }

    public static void SetHidden(SqliteConnection db, string key, bool hidden, string? phone = null)
    {
        var t = On("app_hidden", phone);
        if (hidden)
            UsageDb.Exec(db, $"INSERT INTO {t.Table} ({t.Cols}app_key, hidden_at) VALUES ({t.Vals}$k, $t) ON CONFLICT ({t.Conflict}) DO NOTHING",
                With(t.Args, ("$k", key), ("$t", UsageDb.NowIso())));
        else
            UsageDb.Exec(db, $"DELETE FROM {t.Table} WHERE {t.Where} AND app_key = $k", With(t.Args, ("$k", key)));
    }

    /// <summary>
    /// Merge <paramref name="key"/> into <paramref name="into"/>, or separate it
    /// again when <paramref name="into"/> is null. <paramref name="known"/> is
    /// every app key BEFORE merges.
    /// </summary>
    public static MergeError SetMerge(SqliteConnection db, string key, string? into, IReadOnlySet<string> known, string? phone = null)
    {
        var m = On("app_merges", phone);
        var h = On("app_hidden", phone);
        if (!known.Contains(key)) return MergeError.UnknownApp;
        if (into is null)
        {
            UsageDb.Exec(db, $"DELETE FROM {m.Table} WHERE {m.Where} AND app_key = $k", With(m.Args, ("$k", key)));
            return MergeError.None;
        }
        if (!known.Contains(into)) return MergeError.UnknownApp;
        var target = ReadMerges(db, phone).GetValueOrDefault(into) ?? into;
        if (target == key) return MergeError.SameApp;

        var now = UsageDb.NowIso();
        // BEGIN as SQL rather than BeginTransaction: Exec's commands carry no
        // transaction object, which Microsoft.Data.Sqlite refuses inside one.
        UsageDb.Exec(db, "BEGIN");
        try
        {
            // Whatever was merged into `key` follows it to the new target.
            UsageDb.Exec(db, $"UPDATE {m.Table} SET into_key = $t, updated_at = $n WHERE {m.Where} AND into_key = $k",
                With(m.Args, ("$t", target), ("$n", now), ("$k", key)));
            UsageDb.Exec(db, $"""
                INSERT INTO {m.Table} ({m.Cols}app_key, into_key, updated_at) VALUES ({m.Vals}$k, $t, $n)
                ON CONFLICT ({m.Conflict}) DO UPDATE SET into_key = excluded.into_key, updated_at = excluded.updated_at
                """, With(m.Args, ("$k", key), ("$t", target), ("$n", now)));
            // A merged app is not on the list to be hidden from.
            UsageDb.Exec(db, $"DELETE FROM {h.Table} WHERE {h.Where} AND app_key = $k", With(h.Args, ("$k", key)));
            UsageDb.Exec(db, "COMMIT");
        }
        catch
        {
            UsageDb.Exec(db, "ROLLBACK");
            throw;
        }
        return MergeError.None;
    }

    /// <summary>
    /// Bring this PC's renames, colours, hides and merges over to the keys
    /// <see cref="AppNames"/> gives now (version 4, 0.12.0). The caller holds
    /// the transaction. A choice already stored under the new key wins.
    /// </summary>
    public static void MoveKeys(SqliteConnection db)
    {
        foreach (var (table, column) in new[] { ("app_renames", "app_key"), ("app_colours", "app_key"), ("app_hidden", "app_key"), ("app_merges", "app_key"), ("app_merges", "into_key") })
            foreach (var old in ReadPairs(db, $"SELECT DISTINCT {column}, {column} FROM {table}", null).Keys)
            {
                var now = AppNames.CurrentKey(old);
                if (now == old) continue;
                UsageDb.Exec(db, $"UPDATE OR IGNORE {table} SET {column} = $n WHERE {column} = $o", ("$n", now), ("$o", old));
                UsageDb.Exec(db, $"DELETE FROM {table} WHERE {column} = $o", ("$o", old));
            }
        // Two apps that were merged by hand may now be one.
        UsageDb.Exec(db, "DELETE FROM app_merges WHERE app_key = into_key");
    }

    public static string Message(MergeError e) => e switch
    {
        MergeError.UnknownApp => "That app is not in the history.",
        MergeError.SameApp => "An app cannot be merged into itself.",
        _ => "",
    };
}
