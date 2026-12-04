using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScreenTime.Core.Data;
using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Phones;

/// <summary>A phone upload that passed the whole-payload checks. Its rows are checked one by one at ingest.</summary>
public sealed record PhonePayload(
    string DeviceId,
    string? Label,
    string? Model,
    string? Brand,
    string? Release,
    int? SdkInt,
    string? EventsReachUtc,
    int TzOffsetMinutes,
    long? CoverageEndMs,
    IReadOnlyList<JsonElement> Sessions,
    IReadOnlyList<JsonElement> Screen,
    IReadOnlyList<JsonElement> Apps);

public sealed record PhoneIngestResult(
    string DeviceId, string Slug, int AppsWritten, int SessionSegments, int ScreenSegments, int Rejected, string? AcceptedThrough)
{
    public int Written => SessionSegments + ScreenSegments;
}

/// <summary>
/// A phone's screen-time upload, checked and written. A port of the web
/// dashboard's <c>android-ingest.ts</c>, rule for rule.
/// </summary>
/// <remarks>
/// <para><b>Every write is a MAX() upsert</b>, the opposite of
/// <c>windows_segments</c>: the app in front and the screen that is on when the
/// phone syncs are OPEN spans, read again longer next time. INSERT OR IGNORE
/// would freeze the first partial reading forever, and MAX() rather than
/// last-write-wins means a stale upload arriving late cannot shrink a figure.
/// Measured on the web dashboard: dropping the in-flight span made "today"
/// read a quarter below Digital Wellbeing.</para>
/// <para><b>Local time is the PHONE's</b>, from the offset it sends (per span
/// where it differs, Reporter 1.3.3+), never this PC's zone: they differ the
/// first time the phone travels.</para>
/// <para>A bad ROW is counted in <c>Rejected</c> and the rest lands; only a
/// whole-payload problem refuses the upload.</para>
/// </remarks>
public static partial class PhoneIngest
{
    public sealed class InvalidPayloadException(string message) : Exception(message);

    private const long HourMs = 3_600_000;
    private const long MaxSpanMs = 24 * HourMs;

    /// <summary>The web's PAYLOAD_LIMITS: an order of magnitude above any real ten-day sync.</summary>
    private const int MaxSessions = 200_000, MaxScreen = 50_000, MaxApps = 20_000;
    private const int DeviceIdChars = 128, LabelChars = 200, PackageChars = 255, MetaChars = 100;

    private static readonly long Year2000 = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    /// <summary>
    /// Whole-payload checks: a device, a sane offset, arrays within their
    /// limits. Throws <see cref="InvalidPayloadException"/> with the web's words.
    /// </summary>
    public static PhonePayload Validate(JsonElement p)
    {
        static InvalidPayloadException Bad(string reason) => new("payload rejected: " + reason);
        if (p.ValueKind != JsonValueKind.Object) throw Bad("body must be a JSON object");
        if (!p.TryGetProperty("device", out var device) || device.ValueKind != JsonValueKind.Object
            || !device.TryGetProperty("deviceId", out var idEl) || idEl.ValueKind != JsonValueKind.String || idEl.GetString() is not { Length: > 0 } id)
            throw Bad("device.deviceId is required");
        if (id.Length > DeviceIdChars) throw Bad("device.deviceId is too long");

        string? Meta(string field, int max)
        {
            if (!device.TryGetProperty(field, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            if (v.ValueKind != JsonValueKind.String || v.GetString()!.Length > max)
                throw Bad($"device.{field} must be a string of at most {max} characters");
            return v.GetString();
        }
        var label = Meta("label", LabelChars);
        var model = Meta("model", MetaChars);
        var brand = Meta("brand", MetaChars);
        var release = Meta("androidRelease", MetaChars);

        int? sdk = null;
        if (device.TryGetProperty("sdkInt", out var sdkEl) && sdkEl.ValueKind != JsonValueKind.Null)
        {
            if (!(Whole(sdkEl) is { } s && s >= 0 && s <= 1000)) throw Bad("device.sdkInt must be a whole number");
            sdk = (int)s;
        }
        string? reach = null;
        if (device.TryGetProperty("eventsReachUtc", out var reachEl) && reachEl.ValueKind != JsonValueKind.Null)
        {
            if (reachEl.ValueKind != JsonValueKind.String || reachEl.GetString()!.Length > 40
                || !DateTimeOffset.TryParse(reachEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
                throw Bad("device.eventsReachUtc must be an ISO instant");
            reach = reachEl.GetString();
        }

        // Real offsets run from -12h to +14h; anything outside is a clock bug.
        if (!p.TryGetProperty("tzOffsetMinutes", out var tzEl) || Offset(tzEl) is not { } tz) throw Bad("tzOffsetMinutes is required");

        long? coverage = null;
        if (p.TryGetProperty("coverageEndMs", out var covEl) && covEl.ValueKind != JsonValueKind.Null)
        {
            if (Instant(covEl) is not { } c) throw Bad("coverageEndMs must be an instant in milliseconds");
            coverage = c;
        }

        List<JsonElement> Array(string key, int max)
        {
            if (!p.TryGetProperty(key, out var v)) return [];
            if (v.ValueKind != JsonValueKind.Array) throw Bad($"{key} must be an array");
            var n = v.GetArrayLength();
            if (n > max) throw Bad($"{key} has {n} rows; the limit is {max}");
            return [.. v.EnumerateArray()];
        }

        return new PhonePayload(id, label, model, brand, release, sdk, reach, tz, coverage,
            Array("sessions", MaxSessions), Array("screen", MaxScreen), Array("apps", MaxApps));
    }

    /// <summary>A JSON number that is a whole number, or null.</summary>
    private static long? Whole(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Number) return null;
        if (v.TryGetInt64(out var l)) return l;
        return v.TryGetDouble(out var d) && double.IsFinite(d) && d == Math.Floor(d) && Math.Abs(d) < 9e15 ? (long)d : null;
    }

    /// <summary>A UTC offset in minutes, -15:00 to +15:00.</summary>
    private static int? Offset(JsonElement v) =>
        v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) && Math.Abs(d) <= 15 * 60 ? (int)Math.Truncate(d) : null;

    /// <summary>An epoch-ms instant between 2000 and a day from now (the web's <c>isInstant</c>).</summary>
    private static long? Instant(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d) || !double.IsFinite(d)) return null;
        var ms = (long)Math.Truncate(d);
        return ms >= Year2000 && ms <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 24 * HourMs ? ms : null;
    }

    private static string? Str(JsonElement row, string name) =>
        row.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool ValidPackage(string? name) => name is { Length: > 0 and <= PackageChars };

    /// <summary>
    /// A span: an object, ordered, at most a day long (a phone whose clock
    /// jumped otherwise writes one span that dominates every total), with a
    /// sane user profile. Null when any of that fails.
    /// </summary>
    private static (long Start, long End, int Profile)? Span(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object) return null;
        if (!s.TryGetProperty("start", out var a) || Instant(a) is not { } start) return null;
        if (!s.TryGetProperty("end", out var b) || Instant(b) is not { } end) return null;
        if (end <= start || end - start > MaxSpanMs) return null;
        var profile = 0;
        if (s.TryGetProperty("userProfile", out var up) && up.ValueKind != JsonValueKind.Null)
        {
            if (Whole(up) is not { } u || u < 0 || u > 10_000) return null;
            profile = (int)u;
        }
        return (start, end, profile);
    }

    /// <summary>The span's own offset where it carries one, else the upload's; null (rejected) when out of range.</summary>
    private static int? SpanOffset(JsonElement s, int fallback)
    {
        if (!s.TryGetProperty("tzOffsetMinutes", out var v)) return fallback;
        return Offset(v);
    }

    public static string Iso(long epochMs) => Time.Iso(DateTimeOffset.FromUnixTimeMilliseconds(epochMs).UtcDateTime);

    /// <summary>The phone's local day and hour of an instant, from ITS offset.</summary>
    public static (string Date, int Hour) LocalBuckets(long epochMs, int tzOffsetMinutes)
    {
        var shifted = DateTimeOffset.FromUnixTimeMilliseconds(epochMs + tzOffsetMinutes * 60_000L).UtcDateTime;
        return (shifted.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), shifted.Hour);
    }

    /// <summary>
    /// A span cut at the phone's local hour edges. Edges are walked, not
    /// stepped by an hour, so a half-hour zone still lands on clock hours.
    /// </summary>
    public static List<(long Start, long End)> SplitIntoLocalHours(long start, long end, int tzOffsetMinutes)
    {
        var pieces = new List<(long, long)>();
        var off = tzOffsetMinutes * 60_000L;
        var cur = start;
        var guard = 0;
        while (cur < end && guard++ < 100_000)
        {
            var local = cur + off;
            var nextEdge = (long)Math.Floor(local / (double)HourMs) * HourMs + HourMs - off;
            var boundary = Math.Min(nextEdge, end);
            pieces.Add((cur, boundary));
            cur = boundary;
        }
        return pieces;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    /// <summary>The web's <c>slugify</c>: "Pixel 8 Pro" to <c>pixel-8-pro</c>.</summary>
    public static string Slugify(string label)
    {
        var s = NonSlug().Replace(label.ToLowerInvariant(), "-").Trim('-');
        return s.Length == 0 ? "device" : s;
    }

    private static string UniqueSlug(SqliteConnection db, SqliteTransaction? tx, string label, string deviceId)
    {
        var @base = Slugify(label);
        var used = new HashSet<string>();
        using (var cmd = db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT slug FROM android_devices WHERE slug LIKE $b AND device_id <> $d";
            cmd.Parameters.AddWithValue("$b", @base + "%");
            cmd.Parameters.AddWithValue("$d", deviceId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) used.Add(r.GetString(0));
        }
        if (!used.Contains(@base)) return @base;
        for (var i = 2; i < 100; i++)
            if (!used.Contains($"{@base}-{i}")) return $"{@base}-{i}";
        return $"{@base}-{deviceId[..Math.Min(6, deviceId.Length)]}";
    }

    /// <summary>
    /// Write one upload, in one transaction: all of it lands, or none, so the
    /// phone's watermark (<c>AcceptedThrough</c>) never moves past rows that
    /// were rolled back.
    /// </summary>
    public static PhoneIngestResult Ingest(SqliteConnection db, PhonePayload p)
    {
        using var tx = db.BeginTransaction();
        var now = UsageDb.NowIso();
        var label = string.IsNullOrWhiteSpace(p.Label) ? "Android device" : p.Label.Trim();
        var slug = UniqueSlug(db, tx, label, p.DeviceId);
        var rejected = 0;

        SqliteCommand Prepare(string sql, params string[] names)
        {
            var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            foreach (var n in names) cmd.Parameters.Add(new SqliteParameter { ParameterName = n });
            return cmd;
        }
        static void Run(SqliteCommand cmd, params object?[] values)
        {
            for (var i = 0; i < values.Length; i++) cmd.Parameters[i].Value = values[i] ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }

        // NULLIF/COALESCE on every descriptive field, so an upload that omits
        // one does not erase it; the newest events reach wins (a reach that
        // has really shortened is what Sync Status exists to show).
        using (var device = Prepare("""
            INSERT INTO android_devices
              (device_id, slug, label, model, brand, android_release, sdk_int, events_reach_utc, first_seen_utc, last_seen_utc)
            VALUES ($id, $slug, $label, $model, $brand, $rel, $sdk, $reach, $now, $now2)
            ON CONFLICT(device_id) DO UPDATE SET
              slug            = COALESCE(NULLIF(excluded.slug, ''), slug),
              label           = COALESCE(NULLIF(excluded.label, ''), label),
              model           = COALESCE(NULLIF(excluded.model, ''), model),
              brand           = COALESCE(NULLIF(excluded.brand, ''), brand),
              android_release = COALESCE(NULLIF(excluded.android_release, ''), android_release),
              sdk_int         = CASE WHEN excluded.sdk_int > 0 THEN excluded.sdk_int ELSE sdk_int END,
              events_reach_utc = COALESCE(excluded.events_reach_utc, events_reach_utc),
              last_seen_utc   = excluded.last_seen_utc
            """, "$id", "$slug", "$label", "$model", "$brand", "$rel", "$sdk", "$reach", "$now", "$now2"))
            Run(device, p.DeviceId, slug, label, p.Model ?? "", p.Brand ?? "", p.Release ?? "", p.SdkInt ?? 0, p.EventsReachUtc, now, now);

        // The phone is the only thing that can name a package as a person
        // knows it, so labels arrive with the upload.
        var appsWritten = 0;
        using (var app = Prepare("""
            INSERT INTO android_apps (device_id, package_name, label, is_system)
            VALUES ($d, $p, $l, $s)
            ON CONFLICT(device_id, package_name) DO UPDATE SET
              label = COALESCE(NULLIF(excluded.label, ''), label),
              is_system = excluded.is_system
            """, "$d", "$p", "$l", "$s"))
            foreach (var row in p.Apps)
            {
                var pkg = row.ValueKind == JsonValueKind.Object ? Str(row, "packageName") : null;
                var name = row.ValueKind == JsonValueKind.Object ? Str(row, "label") : null;
                if (!ValidPackage(pkg) || name is not { Length: > 0 and <= LabelChars })
                {
                    rejected++;
                    continue;
                }
                var system = row.TryGetProperty("isSystem", out var sys) && sys.ValueKind == JsonValueKind.True;
                Run(app, p.DeviceId, pkg, name, system ? 1 : 0);
                appsWritten++;
            }

        var sessionSegments = 0;
        using (var seg = Prepare("""
            INSERT INTO android_segments
              (device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, package_name, user_profile)
            VALUES ($d, $ss, $s, $e, $ms, $ld, $lh, $p, $u)
            ON CONFLICT(device_id, session_start_utc, start_utc, package_name, user_profile) DO UPDATE SET
              end_utc     = MAX(end_utc,     excluded.end_utc),
              duration_ms = MAX(duration_ms, excluded.duration_ms)
            """, "$d", "$ss", "$s", "$e", "$ms", "$ld", "$lh", "$p", "$u"))
            foreach (var s in p.Sessions)
            {
                var span = Span(s);
                var pkg = span is null ? null : Str(s, "packageName");
                var off = span is null ? null : SpanOffset(s, p.TzOffsetMinutes);
                if (span is not { } sp || !ValidPackage(pkg) || off is not { } o)
                {
                    rejected++;
                    continue;
                }
                var sessionStart = Iso(sp.Start);
                foreach (var (a, b) in SplitIntoLocalHours(sp.Start, sp.End, o))
                {
                    var (date, hour) = LocalBuckets(a, o);
                    Run(seg, p.DeviceId, sessionStart, Iso(a), Iso(b), b - a, date, hour, pkg, sp.Profile);
                    sessionSegments++;
                }
            }

        var screenSegments = 0;
        using (var scr = Prepare("""
            INSERT INTO android_screen
              (device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, kind, in_flight)
            VALUES ($d, $ss, $s, $e, $ms, $ld, $lh, $k, $f)
            ON CONFLICT(device_id, session_start_utc, start_utc, kind) DO UPDATE SET
              end_utc     = MAX(end_utc,     excluded.end_utc),
              duration_ms = MAX(duration_ms, excluded.duration_ms),
              in_flight   = MIN(in_flight,   excluded.in_flight)
            """, "$d", "$ss", "$s", "$e", "$ms", "$ld", "$lh", "$k", "$f"))
            foreach (var s in p.Screen)
            {
                var span = Span(s);
                // Only the two kinds; anything else is rejected, never filed as screen-on.
                var kind = span is null ? null : Str(s, "kind");
                var off = span is null ? null : SpanOffset(s, p.TzOffsetMinutes);
                if (span is not { } sp || kind is not ("screen_on" or "unlocked") || off is not { } o)
                {
                    rejected++;
                    continue;
                }
                var inFlight = s.TryGetProperty("inFlight", out var f) && f.ValueKind == JsonValueKind.True;
                var sessionStart = Iso(sp.Start);
                foreach (var (a, b) in SplitIntoLocalHours(sp.Start, sp.End, o))
                {
                    var (date, hour) = LocalBuckets(a, o);
                    Run(scr, p.DeviceId, sessionStart, Iso(a), Iso(b), b - a, date, hour, kind, inFlight ? 1 : 0);
                    screenSegments++;
                }
            }

        tx.Commit();
        return new PhoneIngestResult(p.DeviceId, slug, appsWritten, sessionSegments, screenSegments, rejected,
            p.CoverageEndMs is { } c ? Iso(c) : null);
    }

    /// <summary>One upload in <c>android_sync_log</c>, as the web dashboard logs it. Returns its id.</summary>
    public static long LogRun(SqliteConnection db, string deviceId, string source, string startedAt, SyncResult r, string? finishedAt = null)
    {
        UsageDb.Exec(db, """
            INSERT INTO android_sync_log (device_id, source, started_at, finished_at, status, rows_read, rows_inserted,
              rows_skipped, source_oldest_utc, source_newest_utc, backup_status, duration_ms, error)
            VALUES ($d, $src, $s, $f, $st, $rr, $ri, $rs, $o, $n, $b, $ms, $e)
            """,
            ("$d", deviceId), ("$src", source), ("$s", startedAt), ("$f", finishedAt ?? UsageDb.NowIso()), ("$st", r.Status),
            ("$rr", r.RowsRead), ("$ri", r.RowsInserted), ("$rs", r.RowsSkipped), ("$o", r.SourceOldestUtc), ("$n", r.SourceNewestUtc),
            ("$b", r.BackupStatus), ("$ms", r.DurationMs), ("$e", r.Error));
        return (long)UsageDb.Scalar(db, "SELECT last_insert_rowid()")!;
    }
}
