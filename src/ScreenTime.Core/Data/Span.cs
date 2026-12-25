using System.Globalization;
using System.Text.Json.Serialization;

namespace ScreenTime.Core.Data;

/// <summary>
/// One completed span, as the sampler writes it: one JSON object per line.
/// The field names are the web dashboard's sampler's, so either one's files
/// can be read by either ingest.
/// </summary>
public sealed class Span
{
    [JsonPropertyName("start")] public string Start { get; set; } = "";
    [JsonPropertyName("end")] public string End { get; set; } = "";
    [JsonPropertyName("ms")] public long Ms { get; set; }
    /// <summary>app | locked | gap | unknown.</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("app")] public string App { get; set; } = "";
    [JsonPropertyName("idle_ms")] public long IdleMs { get; set; }

    /// <summary>Written only when true, so the common case stays one short line.</summary>
    [JsonPropertyName("unresolved")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unresolved { get; set; }
}

/// <summary>One hour-bounded piece of a span: a <c>windows_segments</c> row.</summary>
public sealed record Segment(string SessionStartUtc, string StartUtc, string EndUtc, long DurationMs, string LocalDate, int LocalHour,
    string Kind, string AppPath, bool Unresolved, long IdleMsAtEnd);

/// <summary>Instants and local buckets, in one format everywhere.</summary>
public static class Time
{
    /// <summary>
    /// <c>2026-09-30T12:00:00.000Z</c> - JavaScript's <c>toISOString</c>, so a
    /// span recorded by either sampler has the same key, and ISO strings in
    /// this one format compare correctly as text.
    /// </summary>
    public static string Iso(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static bool TryParse(string? iso, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(iso)) return false;
        if (TryParseOwn(iso, out utc)) return true;
        if (!DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)) return false;
        utc = DateTime.SpecifyKind(t, DateTimeKind.Utc);
        return true;
    }

    /// <summary>
    /// The one shape <see cref="Iso"/> writes, read digit by digit: a page parses
    /// two for every session in history. Anything else is the general parser's.
    /// </summary>
    private static bool TryParseOwn(string s, out DateTime utc)
    {
        utc = default;
        if (s.Length != 24 || s[4] != '-' || s[7] != '-' || s[10] != 'T' || s[13] != ':' || s[16] != ':' || s[19] != '.' || s[23] != 'Z') return false;
        int year = Digits(s, 0, 4), month = Digits(s, 5, 2), day = Digits(s, 8, 2);
        int hour = Digits(s, 11, 2), minute = Digits(s, 14, 2), second = Digits(s, 17, 2), ms = Digits(s, 20, 3);
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)
            || hour is < 0 or > 23 || minute is < 0 or > 59 || second is < 0 or > 59 || ms < 0) return false;
        utc = new DateTime(year, month, day, hour, minute, second, ms, DateTimeKind.Utc);
        return true;
    }

    /// <summary>The number in <paramref name="count"/> digits, or -1 when one is not a digit.</summary>
    private static int Digits(string s, int at, int count)
    {
        var n = 0;
        for (var i = at; i < at + count; i++)
        {
            if (!char.IsAsciiDigit(s[i])) return -1;
            n = n * 10 + (s[i] - '0');
        }
        return n;
    }

    /// <summary>
    /// The machine-local day and hour of an instant. LOCAL, never UTC: grouping
    /// raw UTC into days shifts every daily total by the offset, which puts an
    /// evening's use on the wrong day.
    /// </summary>
    public static (string Date, int Hour) LocalBuckets(DateTime utc)
    {
        var local = utc.ToLocalTime();
        return (local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), local.Hour);
    }

    public static string LocalToday() => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// A span cut at every local hour boundary it crosses. Walks the
    /// boundaries in LOCAL time rather than adding an hour of milliseconds: on
    /// a daylight-saving change a local hour is 0 or 2 real hours long.
    /// </summary>
    public static List<(DateTime Start, DateTime End)> SplitIntoHours(DateTime startUtc, DateTime endUtc)
    {
        var pieces = new List<(DateTime, DateTime)>();
        var cur = startUtc;
        var guard = 0;
        while (cur < endUtc && guard++ < 100_000)
        {
            var local = cur.ToLocalTime();
            var nextLocal = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0, DateTimeKind.Local).AddHours(1);
            var next = nextLocal.ToUniversalTime();
            if (next <= cur) next = cur.AddHours(1);
            var end = next < endUtc ? next : endUtc;
            pieces.Add((cur, end));
            cur = end;
        }
        return pieces;
    }

    /// <summary>A span as table rows, one per local clock hour it covers.</summary>
    public static List<Segment> Segments(Span span)
    {
        if (!TryParse(span.Start, out var start) || !TryParse(span.End, out var end) || end <= start) return [];
        var session = Iso(start);
        return SplitIntoHours(start, end).Select(p =>
        {
            var (date, hour) = LocalBuckets(p.Start);
            return new Segment(session, Iso(p.Start), Iso(p.End), (long)Math.Round((p.End - p.Start).TotalMilliseconds),
                date, hour, span.Kind, span.App ?? "", span.Unresolved, span.IdleMs);
        }).ToList();
    }
}
