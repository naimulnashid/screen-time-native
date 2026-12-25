using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using ScreenTime.Core.Data;
using ScreenTime.Core.View;

namespace ScreenTime.Core.Query;

/// <summary>
/// Whole sessions out of rows cut at hour edges, for the PC and the phones.
/// </summary>
/// <remarks>
/// Grouped here rather than by SQL: a GROUP BY over every session sorts all of
/// history into a temporary table, and where each session began needed a second
/// read of the same rows. One plain read gives both.
/// </remarks>
internal static class SessionRows
{
    /// <summary>What a query must select, after the app: see <see cref="Read"/>.</summary>
    public const string Columns = "session_start_utc, end_utc, start_utc = session_start_utc, local_date, local_hour";

    /// <summary>
    /// One session per app and start, ending at its latest row. A phone can hold
    /// the same pair twice (two user profiles), which is still one session.
    /// </summary>
    /// <param name="starts">
    /// Filled, when given, with where each session began, read off its FIRST
    /// row: the stored local buckets, not recomputed.
    /// </param>
    public static List<RawSession> Read(SqliteCommand cmd, Func<string, string> keyOf, Dictionary<long, SessionBucket>? starts)
    {
        // Each app by number: hashing its whole path for every row is most of the cost.
        var apps = new Dictionary<string, int>();
        var ends = new Dictionary<(int App, long Start), long>();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                var name = r.GetString(0);
                if (!apps.TryGetValue(name, out var app)) apps[name] = app = apps.Count;
                var start = Epoch(r.GetString(1));
                ref var end = ref CollectionsMarshal.GetValueRefOrAddDefault(ends, (app, start), out _);
                end = Math.Max(end, Epoch(r.GetString(2)));
                if (starts is not null && r.GetInt64(3) == 1) starts[start] = new SessionBucket(r.GetString(4), r.GetInt32(5));
            }
        var names = apps.Keys.ToArray();
        var keys = Array.ConvertAll(names, n => keyOf(n));
        // Ties broken by app, so the stitching never depends on the order rows were stored in.
        var sessions = ends.Select(e => (e.Key.App, e.Key.Start, End: e.Value)).ToArray();
        Array.Sort(sessions, (a, b) =>
            a.Start != b.Start ? a.Start.CompareTo(b.Start)
            : a.End != b.End ? a.End.CompareTo(b.End)
            : string.CompareOrdinal(names[a.App], names[b.App]));
        return [.. sessions.Select(s => new RawSession(keys[s.App], s.Start, s.End))];
    }

    public static long Epoch(string iso) => Time.TryParse(iso, out var t) ? new DateTimeOffset(t).ToUnixTimeMilliseconds() : 0;
}
