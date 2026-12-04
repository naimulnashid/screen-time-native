using Microsoft.Data.Sqlite;

namespace ScreenTime.Core.Data;

/// <param name="Totals">Per phone, app time and screen-on time in the source and here afterwards. They must match.</param>
public sealed record PhoneImportResult(
    long Devices, long Apps, long Segments, long SegmentsTouched, long Screen, long ScreenTouched, long Runs, long Prefs,
    IReadOnlyList<(string DeviceId, string Label, long SourceApps, long HereApps, long SourceScreen, long HereScreen)> Totals);

/// <summary>
/// A one-time copy of the web dashboard's PHONE history into this database,
/// the companion of <see cref="WebImport"/> (which copies only the laptop).
/// </summary>
/// <remarks>
/// <para>A phone keeps about ten days of events, and the web dashboard has
/// held every upload since each phone was added, so this is the only way the
/// older months come across. It is a COPY; afterwards nothing here reads the
/// other project.</para>
/// <para>Safe to run again, or after this app has drained the inbox itself:
/// spans are upserted with the same <c>MAX()</c> the ingest uses, run log rows
/// are matched on (phone, source, started, status), and the phones' renames,
/// colours, hides and merges are only added, never overwritten.</para>
/// </remarks>
public static class PhoneImport
{
    public static PhoneImportResult Run(SqliteConnection target, string sourcePath)
    {
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("web dashboard database not found", sourcePath);
        // A copy, so a live web database is never held open from here.
        var copy = Path.Combine(Path.GetTempPath(), $"ScreenTimeNative-phones-{Guid.NewGuid():N}.db");
        File.Copy(sourcePath, copy);
        UsageDb.Exec(target, "ATTACH DATABASE $src AS web", ("$src", copy));
        try
        {
            if (Scalar(target, "SELECT COUNT(*) FROM web.sqlite_master WHERE type = 'table' AND name = 'android_segments'") is not long n || n == 0)
                throw new InvalidOperationException("the source database holds no phone history");

            // Read before the transaction: a command without one is refused inside it.
            var segments = (long)(Scalar(target, "SELECT COUNT(*) FROM web.android_segments") ?? 0L);
            var screen = (long)(Scalar(target, "SELECT COUNT(*) FROM web.android_screen") ?? 0L);
            var prefTables = new[]
            {
                ("app_renames", "android_renames", "app_key, name, updated_at"),
                ("app_colours", "android_colours", "app_key, colour, updated_at"),
                ("app_hidden", "android_hidden", "app_key, hidden_at"),
                ("app_merges", "android_merges", "app_key, into_key, updated_at"),
            }.Where(t => Scalar(target, $"SELECT COUNT(*) FROM web.sqlite_master WHERE type = 'table' AND name = '{t.Item1}'") is long c && c > 0).ToList();

            long devices, apps, segTouched, scrTouched, runs, prefs = 0;
            using (var tx = target.BeginTransaction())
            {
                // The newer description wins; first and last seen widen.
                devices = Exec(target, tx, """
                    INSERT INTO android_devices (device_id, slug, label, model, brand, android_release, sdk_int, events_reach_utc, first_seen_utc, last_seen_utc)
                    SELECT device_id, slug, label, model, brand, android_release, sdk_int, events_reach_utc, first_seen_utc, last_seen_utc FROM web.android_devices WHERE true
                    ON CONFLICT(device_id) DO UPDATE SET
                      label = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc THEN excluded.label ELSE android_devices.label END,
                      model = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc THEN excluded.model ELSE android_devices.model END,
                      brand = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc THEN excluded.brand ELSE android_devices.brand END,
                      android_release = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc THEN excluded.android_release ELSE android_devices.android_release END,
                      sdk_int = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc AND excluded.sdk_int > 0 THEN excluded.sdk_int ELSE android_devices.sdk_int END,
                      events_reach_utc = CASE WHEN excluded.last_seen_utc > android_devices.last_seen_utc THEN COALESCE(excluded.events_reach_utc, android_devices.events_reach_utc) ELSE android_devices.events_reach_utc END,
                      first_seen_utc = MIN(android_devices.first_seen_utc, excluded.first_seen_utc),
                      last_seen_utc = MAX(android_devices.last_seen_utc, excluded.last_seen_utc)
                    """);

                apps = Exec(target, tx, """
                    INSERT INTO android_apps (device_id, package_name, label, is_system)
                    SELECT device_id, package_name, label, is_system FROM web.android_apps WHERE true
                    ON CONFLICT(device_id, package_name) DO NOTHING
                    """);

                // The ingest's own rule: a span only ever grows.
                segTouched = Exec(target, tx, """
                    INSERT INTO android_segments
                      (device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, package_name, user_profile)
                    SELECT device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, package_name, user_profile
                      FROM web.android_segments WHERE true
                    ON CONFLICT(device_id, session_start_utc, start_utc, package_name, user_profile) DO UPDATE SET
                      end_utc = MAX(end_utc, excluded.end_utc),
                      duration_ms = MAX(duration_ms, excluded.duration_ms)
                    WHERE excluded.duration_ms > duration_ms
                    """);

                scrTouched = Exec(target, tx, """
                    INSERT INTO android_screen
                      (device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, kind, in_flight)
                    SELECT device_id, session_start_utc, start_utc, end_utc, duration_ms, local_date, local_hour, kind, in_flight
                      FROM web.android_screen WHERE true
                    ON CONFLICT(device_id, session_start_utc, start_utc, kind) DO UPDATE SET
                      end_utc = MAX(end_utc, excluded.end_utc),
                      duration_ms = MAX(duration_ms, excluded.duration_ms),
                      in_flight = MIN(in_flight, excluded.in_flight)
                    WHERE excluded.duration_ms > duration_ms OR excluded.in_flight < in_flight
                    """);

                // The phones' runs only (the laptop's came with WebImport), in
                // the order they landed, so ids here read in time order. A run
                // still "running" in a backup written mid-drain is left out.
                runs = Exec(target, tx, """
                    INSERT INTO android_sync_log (device_id, source, started_at, finished_at, status, rows_read, rows_inserted,
                      rows_skipped, source_oldest_utc, source_newest_utc, backup_status, duration_ms, error)
                    SELECT device_id, source, started_at, finished_at, status, rows_read, rows_inserted,
                      rows_skipped, source_oldest_utc, source_newest_utc, backup_status, duration_ms, error
                      FROM web.sync_log w
                     WHERE w.source LIKE 'android%' AND w.status <> 'running'
                       AND NOT EXISTS (SELECT 1 FROM android_sync_log s WHERE s.device_id = w.device_id AND s.source = w.source
                                         AND s.started_at = w.started_at AND s.status = w.status)
                     ORDER BY w.id
                    """);

                // The phones' rows only, and a choice made here since is kept.
                foreach (var (from, to, cols) in prefTables)
                    prefs += Exec(target, tx, $"""
                        INSERT OR IGNORE INTO {to} (device_id, {cols})
                        SELECT device_id, {cols} FROM web.{from} WHERE device_id IN (SELECT device_id FROM web.android_devices)
                        """);
                tx.Commit();
            }

            var totals = new List<(string, string, long, long, long, long)>();
            using (var cmd = target.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT d.device_id, d.label,
                      (SELECT COALESCE(SUM(duration_ms), 0) FROM web.android_segments w WHERE w.device_id = d.device_id),
                      (SELECT COALESCE(SUM(duration_ms), 0) FROM main.android_segments h WHERE h.device_id = d.device_id),
                      (SELECT COALESCE(SUM(duration_ms), 0) FROM web.android_screen w WHERE w.device_id = d.device_id),
                      (SELECT COALESCE(SUM(duration_ms), 0) FROM main.android_screen h WHERE h.device_id = d.device_id)
                    FROM web.android_devices d ORDER BY d.label
                    """;
                using var r = cmd.ExecuteReader();
                while (r.Read()) totals.Add((r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5)));
            }

            UsageDb.SetMeta(target, "imported_phones_from_web", UsageDb.NowIso());
            return new PhoneImportResult(devices, apps, segments, segTouched, screen, scrTouched, runs, prefs, totals);
        }
        finally
        {
            UsageDb.Exec(target, "DETACH DATABASE web");
            SqliteConnection.ClearAllPools();
            try { File.Delete(copy); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static int Exec(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        return cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }
}
