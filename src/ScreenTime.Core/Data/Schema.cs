namespace ScreenTime.Core.Data;

/// <summary>
/// The database schema. <c>windows_segments</c> has the web dashboard's
/// columns minus <c>device_id</c> - this app is about the one PC it is
/// installed on - so that dashboard's laptop history imports row for row.
/// </summary>
/// <remarks>
/// <para><b>The rule every query obeys.</b> The sampler produces an EXCLUSIVE
/// PARTITION of tracked time: at any instant exactly one span is open, and it
/// is <c>app</c>, <c>locked</c>, <c>gap</c> or <c>unknown</c>. So active time
/// is <c>SUM(duration_ms) WHERE kind = 'app'</c>, by construction. <c>gap</c>
/// and <c>locked</c> are never active time, and <c>unknown</c> is never
/// quietly folded into either.</para>
/// <para><b>The write rule.</b> A span is written only once it has ENDED, so a
/// row never grows after it is first written: <c>INSERT OR IGNORE</c>, and
/// re-ingesting the same file inserts nothing.</para>
/// </remarks>
public static class Schema
{
    public const int Version = 3;

    public const string Sql = """
        PRAGMA journal_mode = WAL;

        -- One row per completed span, split at local HOUR boundaries, so an
        -- hour-of-day chart files a three-hour evening under three hours and
        -- not under the one it started in. session_start_utc survives the
        -- split: COUNT(DISTINCT session_start_utc) is still how many spans.
        CREATE TABLE IF NOT EXISTS windows_segments (
          id                INTEGER PRIMARY KEY AUTOINCREMENT,
          session_start_utc TEXT    NOT NULL,
          start_utc         TEXT    NOT NULL,
          end_utc           TEXT    NOT NULL,
          duration_ms       INTEGER NOT NULL,
          -- Machine-local day and hour, computed at ingest. Grouping raw UTC
          -- into days puts an evening on the wrong day.
          local_date        TEXT    NOT NULL,
          local_hour        INTEGER NOT NULL,
          -- app | locked | gap | unknown. Never collapsed to "app or not":
          -- a growing unknown share is the sign the sampler is mis-seeing the
          -- desktop, and it must stay visible.
          kind              TEXT    NOT NULL,
          -- Full exe path where Windows gave one, the bare process name where
          -- it refused. Display names are resolved in code, never stored.
          app_path          TEXT    NOT NULL DEFAULT '',
          -- The UWP frame-host lookup could not get past ApplicationFrameHost.
          unresolved        INTEGER NOT NULL DEFAULT 0,
          -- Idle at the end of the parent span. Stored raw, never applied:
          -- whether "focused but idle" counts is a policy question.
          idle_ms_at_end    INTEGER NOT NULL DEFAULT 0,
          UNIQUE (session_start_utc, start_utc, kind, app_path)
        );

        CREATE INDEX IF NOT EXISTS idx_seg_date ON windows_segments(local_date);
        -- No index by app (dropped in 0.10.4): every page reads all of history, so
        -- it made them slower, and it was a tenth of each backup. The next
        -- ingest gives the space back (UsageDb.Compact).
        DROP INDEX IF EXISTS idx_seg_app;

        -- One row per ingest. The history survives only if the sampler and the
        -- ingest actually run, so a broken one must show.
        CREATE TABLE IF NOT EXISTS sync_log (
          id                INTEGER PRIMARY KEY AUTOINCREMENT,
          started_at        TEXT    NOT NULL,
          finished_at       TEXT,
          status            TEXT    NOT NULL,   -- running | success | failed
          rows_read         INTEGER NOT NULL DEFAULT 0,
          rows_inserted     INTEGER NOT NULL DEFAULT 0,
          rows_skipped      INTEGER NOT NULL DEFAULT 0,
          -- The oldest and newest span the source files held this run.
          source_oldest_utc TEXT,
          source_newest_utc TEXT,
          backup_status     TEXT,
          duration_ms       INTEGER,
          error             TEXT
        );

        CREATE INDEX IF NOT EXISTS idx_sync_started ON sync_log(started_at DESC);

        CREATE TABLE IF NOT EXISTS meta (
          key   TEXT PRIMARY KEY,
          value TEXT NOT NULL
        );

        -- The user's own display names, keyed by the RESOLVED app key. In the
        -- database rather than a settings file because a rename is part of the
        -- history: backed up, and it survives the reset.
        CREATE TABLE IF NOT EXISTS app_renames (
          app_key    TEXT PRIMARY KEY,
          name       TEXT NOT NULL,
          updated_at TEXT NOT NULL
        );

        -- Chart colours chosen in the app, keyed like app_renames, as
        -- lowercase #rrggbb. Only the user's overrides.
        CREATE TABLE IF NOT EXISTS app_colours (
          app_key    TEXT PRIMARY KEY,
          colour     TEXT NOT NULL,
          updated_at TEXT NOT NULL
        );

        -- Apps hidden from the By App page, and apps merged into another
        -- (version 2, 2026-11-04), keyed like app_renames. The web
        -- dashboard's tables without its device column. See Naming/AppPrefs.cs.
        CREATE TABLE IF NOT EXISTS app_hidden (
          app_key    TEXT PRIMARY KEY,
          hidden_at  TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS app_merges (
          app_key    TEXT PRIMARY KEY,
          into_key   TEXT NOT NULL,
          updated_at TEXT NOT NULL
        );
        -- ===================== PHONES (version 3) =====================
        -- The web dashboard's four phone tables, column for column, so its
        -- phone history imports row for row. Never summed with
        -- windows_segments: a phone's headline is screen-on time
        -- (android_screen), NOT a sum over its app rows, which cover only
        -- about three quarters of it. See Query/PhoneQueries.cs.
        CREATE TABLE IF NOT EXISTS android_devices (
          device_id        TEXT PRIMARY KEY,
          slug             TEXT NOT NULL UNIQUE,
          label            TEXT NOT NULL,
          model            TEXT NOT NULL DEFAULT '',
          brand            TEXT NOT NULL DEFAULT '',
          android_release  TEXT NOT NULL DEFAULT '',
          sdk_int          INTEGER NOT NULL DEFAULT 0,
          -- The oldest event queryEvents returned, measured by the phone.
          events_reach_utc TEXT,
          first_seen_utc   TEXT NOT NULL,
          last_seen_utc    TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS android_apps (
          device_id     TEXT    NOT NULL,
          package_name  TEXT    NOT NULL,
          label         TEXT    NOT NULL,
          is_system     INTEGER NOT NULL DEFAULT 0,
          PRIMARY KEY (device_id, package_name)
        );

        -- An app session, split at the PHONE's local hour edges. The session
        -- in front when the phone synced comes back longer next time, so the
        -- ingest upserts with MAX(), the opposite of windows_segments.
        CREATE TABLE IF NOT EXISTS android_segments (
          id                INTEGER PRIMARY KEY AUTOINCREMENT,
          device_id         TEXT    NOT NULL,
          session_start_utc TEXT    NOT NULL,
          start_utc         TEXT    NOT NULL,
          end_utc           TEXT    NOT NULL,
          duration_ms       INTEGER NOT NULL,
          local_date        TEXT    NOT NULL,
          local_hour        INTEGER NOT NULL,
          package_name      TEXT    NOT NULL,
          user_profile      INTEGER NOT NULL DEFAULT 0,
          UNIQUE (device_id, session_start_utc, start_utc, package_name, user_profile)
        );

        CREATE INDEX IF NOT EXISTS idx_android_seg_date ON android_segments(device_id, local_date);
        DROP INDEX IF EXISTS idx_android_seg_pkg;

        -- Screen-on and unlocked spans. Unlocked is a SUBSET of screen-on:
        -- always filter kind. in_flight marks a span still open when the phone
        -- read it, clipped to that moment; a later sync replaces it.
        CREATE TABLE IF NOT EXISTS android_screen (
          id                INTEGER PRIMARY KEY AUTOINCREMENT,
          device_id         TEXT    NOT NULL,
          session_start_utc TEXT    NOT NULL,
          start_utc         TEXT    NOT NULL,
          end_utc           TEXT    NOT NULL,
          duration_ms       INTEGER NOT NULL,
          local_date        TEXT    NOT NULL,
          local_hour        INTEGER NOT NULL,
          kind              TEXT    NOT NULL,   -- screen_on | unlocked
          in_flight         INTEGER NOT NULL DEFAULT 0,
          UNIQUE (device_id, session_start_utc, start_utc, kind)
        );

        CREATE INDEX IF NOT EXISTS idx_android_screen_date ON android_screen(device_id, local_date, kind);

        -- One row per phone upload: the web dashboard's sync_log rows for its
        -- phones (source android-events, a direct post, or android-inbox).
        -- Apart from sync_log, which is this PC's ingest and its health check.
        -- started_at is when the PHONE sent it; finished_at when it landed.
        CREATE TABLE IF NOT EXISTS android_sync_log (
          id                INTEGER PRIMARY KEY AUTOINCREMENT,
          device_id         TEXT    NOT NULL,
          source            TEXT    NOT NULL,
          started_at        TEXT    NOT NULL,
          finished_at       TEXT,
          status            TEXT    NOT NULL,   -- success | failed
          rows_read         INTEGER NOT NULL DEFAULT 0,
          rows_inserted     INTEGER NOT NULL DEFAULT 0,
          rows_skipped      INTEGER NOT NULL DEFAULT 0,
          source_oldest_utc TEXT,
          source_newest_utc TEXT,
          backup_status     TEXT,
          duration_ms       INTEGER,
          error             TEXT
        );

        CREATE INDEX IF NOT EXISTS idx_android_sync ON android_sync_log(device_id, id DESC);

        -- A phone's renames, colours, hides and merges, keyed by its device
        -- id and the package: the PC's four tables with a device column.
        CREATE TABLE IF NOT EXISTS android_renames (
          device_id  TEXT NOT NULL,
          app_key    TEXT NOT NULL,
          name       TEXT NOT NULL,
          updated_at TEXT NOT NULL,
          PRIMARY KEY (device_id, app_key)
        );

        CREATE TABLE IF NOT EXISTS android_colours (
          device_id  TEXT NOT NULL,
          app_key    TEXT NOT NULL,
          colour     TEXT NOT NULL,
          updated_at TEXT NOT NULL,
          PRIMARY KEY (device_id, app_key)
        );

        CREATE TABLE IF NOT EXISTS android_hidden (
          device_id  TEXT NOT NULL,
          app_key    TEXT NOT NULL,
          hidden_at  TEXT NOT NULL,
          PRIMARY KEY (device_id, app_key)
        );

        CREATE TABLE IF NOT EXISTS android_merges (
          device_id  TEXT NOT NULL,
          app_key    TEXT NOT NULL,
          into_key   TEXT NOT NULL,
          updated_at TEXT NOT NULL,
          PRIMARY KEY (device_id, app_key)
        );
        """;
}
