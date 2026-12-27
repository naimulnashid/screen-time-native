using ScreenTime.Core.Data;
using ScreenTime.Core.View;

namespace ScreenTime.Core.Query;

/// <summary>
/// A by-day chart's range, counted back from the newest day with data. Pages
/// are not scoped (0.2.0): every figure covers all history, and only the
/// Overview's two stacks and an app's two daily charts carry a range of their own.
/// </summary>
public readonly record struct Scope(int Days)
{
    /// <summary>
    /// "All": a century rather than a sentinel, so every query keeps the same
    /// <c>local_date &gt;= ?</c> comparison and there is no special case to forget.
    /// </summary>
    public const int AllDays = 36500;

    public static readonly int[] Ranges = [7, 30, 90, AllDays];

    /// <summary>What a chart's range menu opens on.</summary>
    public const int DefaultChartDays = 30;

    public static Scope All => new(AllDays);

    public bool IsAll => Days >= AllDays;

    public string Label => IsAll ? "All" : $"{Days}d";
}

/// <summary>
/// Where the recorded time went. Together these are every millisecond the
/// sampler accounted for: the kinds partition it.
/// </summary>
public sealed record KindTotals(long Active, long Locked, long Unknown, long Gap)
{
    public static readonly KindTotals Empty = new(0, 0, 0, 0);

    public long Tracked => Active + Locked + Unknown;

    /// <summary>How much of the tracked time the sampler declined to attribute, 0-100.</summary>
    public double UnknownShare => Tracked > 0 ? (double)Unknown / Tracked * 100 : 0;
}

/// <summary>
/// A stacked chart: its bands (an app's key, or null for Other), each band's
/// display name in the same order, and the days.
/// </summary>
public sealed record StackData(IReadOnlyList<StackBand> Series, IReadOnlyList<string> Names, IReadOnlyList<StackPoint> Points)
{
    public static readonly StackData Empty = new([], [], []);
}

/// <param name="FirstDate">The oldest day with data: the span of history held, beside the heading.</param>
/// <param name="TimeByApp">Top apps by day for every range in the chart's menu (keyed by days), each ranking its own top apps.</param>
/// <param name="OpensByApp">Most opened by day, likewise.</param>
public sealed record OverviewData(
    string? FirstDate,
    string? LatestDate,
    long Latest,
    long DailyAverage,
    long Total,
    int DaysWithData,
    int AppCount,
    KindTotals Kinds,
    IReadOnlyList<DailyPoint> Daily,
    IReadOnlyList<HourPoint> Hourly,
    IReadOnlyDictionary<int, StackData> TimeByApp,
    IReadOnlyDictionary<int, StackData> OpensByApp)
{
    /// <summary>A phone's own figures (unlocks, apps against screen-on); null for this PC.</summary>
    public PhoneFacts? Phone { get; init; }

    /// <summary>The apps with a detail page, by key: what a legend entry may link to.</summary>
    public IReadOnlySet<string> Pages { get; init; } = new HashSet<string>();
}

/// <summary>
/// A phone that has reported, as <c>android_devices</c> holds it, with its
/// stored headline for ranking the sidebar.
/// </summary>
public sealed record PhoneDevice(string Id, string Slug, string Label, string Model, string Brand, string Release, int Sdk,
    string? EventsReachUtc, string LastSeenUtc, long Ms)
{
    /// <summary>
    /// Android 9 (API 28) added the screen and unlock events. Below it the
    /// headline is time in apps; 0 means the phone never said, and is read as new.
    /// </summary>
    public bool ScreenEvents => Sdk == 0 || Sdk >= 28;

    /// <summary>The first local day it has data for; null with none.</summary>
    public string? FirstDay { get; init; }

    /// <summary>When its last upload landed; null when none has.</summary>
    public string? LastUploadUtc { get; init; }

    /// <summary>How far back its events reached at its last sync, measured from when it looked.</summary>
    public double? ReachHours => Time.TryParse(EventsReachUtc, out var from) && Time.TryParse(LastSeenUtc, out var seen) ? (seen - from).TotalHours : null;

    /// <summary>
    /// Is an upload overdue? The phone warns itself 48 hours before its reach
    /// runs out; this says so a day earlier, while there is still slack.
    /// </summary>
    public static bool Overdue(double? hoursSince, double? reachHours) => hoursSince is { } h && reachHours is { } reach && h > Math.Max(24, reach - 72);

    /// <summary>Is it already losing history? Past its reach, the phone has deleted events it never sent; until then a late upload loses nothing.</summary>
    public static bool Losing(double? hoursSince, double? reachHours) => Overdue(hoursSince, reachHours) && hoursSince > reachHours;

    /// <summary>A month silent: put away rather than failing, so nothing keeps warning about it.</summary>
    private const double RetiredHours = 30 * 24;

    /// <summary>Hours since the last upload when that deserves a warning in the sidebar, else null.</summary>
    public double? OverdueHours(DateTime nowUtc) =>
        Time.TryParse(LastUploadUtc, out var at) && (nowUtc - at).TotalHours is var h && h < RetiredHours && Overdue(h, ReachHours) ? h : null;
}

/// <param name="ScreenEvents">False below Android 9: the headline is then time in apps, and there are no unlocks.</param>
/// <param name="InApps">The plain sum over app sessions; at most screen-on, and never the headline.</param>
/// <param name="Unaccounted">Screen-on time no app claims: the lock screen, the launcher between apps, system screens.</param>
/// <param name="HomeNames">Home screens left out of the opens stack and the Most opened ranking, by name.</param>
public sealed record PhoneFacts(bool ScreenEvents, long Unlocked, int UnlocksLatest, int UnlocksPerDay, int UnlocksTotal,
    long InApps, long Unaccounted, IReadOnlyList<string> HomeNames);

/// <param name="Source">android-inbox (through the cloud inbox) or android-events (posted straight to the web dashboard).</param>
public sealed record PhoneRun(long Id, string Source, string StartedAt, string? FinishedAt, string Status, long Stored, long Rejected,
    long? DurationMs, string? BackupStatus, string? Error);

/// <summary>What the sidebar says about a device. <paramref name="Failing"/> means time is being lost now, and is drawn red.</summary>
public sealed record DeviceProblem(string Text, bool Failing);

/// <param name="ReachHours">How far back the phone's own events reached at its last sync, measured from when it looked.</param>
/// <param name="ProvisionalShare">Stored screen-on still in flight at the last sync, 0-100.</param>
public sealed record PhoneSyncData(IReadOnlyList<PhoneRun> Runs, long TotalRuns, PhoneRun? LastSuccess, double? HoursSinceSuccess,
    double? ReachHours, double ProvisionalShare, long ScreenOn, long Unlocked, long InApps, int DaysWithData, int AppCount,
    string? FirstDate, string? LatestDate)
{
    public RecentErrors Errors { get; init; } = RecentErrors.None;
}

/// <summary>
/// Runs that failed in the last <see cref="Days"/> days, newest first, whichever
/// page of the run history is open. Bounded, because they sit above that
/// history: one from last spring would never leave.
/// </summary>
/// <param name="Shown">The newest few.</param>
/// <param name="Total">How many there were.</param>
public sealed record RecentErrors(IReadOnlyList<(string StartedAt, string Error)> Shown, long Total)
{
    public const int Days = 7;
    public const int Max = 5;
    public static readonly RecentErrors None = new([], 0);

    /// <summary>The oldest instant that counts, as the run logs store one.</summary>
    public static string Since(DateTime nowUtc) => Time.Iso(nowUtc.AddDays(-Days));
}

public sealed class AppRow
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    /// <summary>The name without the user's rename.</summary>
    public required string BaseName { get; init; }
    public bool System { get; init; }
    public long Ms { get; set; }
    /// <summary>Visits, not raw spans: see <see cref="Visits"/>.</summary>
    public int Opens { get; set; }
    public int Days { get; set; }
    public double Share { get; set; }
    /// <summary>Has a detail page: a minute or more in the range.</summary>
    public bool Detailed { get; set; }
    /// <summary>Shown before "Show remaining apps": see <see cref="AppList"/>.</summary>
    public bool Listed { get; set; }
    /// <summary>Hidden from the By App page by the user; still counted everywhere.</summary>
    public bool Hidden { get; set; }
    /// <summary>A phone's home screen: passed through rather than opened, so it is left out of Most opened.</summary>
    public bool Home { get; init; }
}

public sealed record ByAppData(IReadOnlyList<AppRow> Apps, int DaysWithData);

public sealed record AppIdentity(string Path, long Ms);

/// <summary>An app the user merged into this one, which the page can separate again.</summary>
public sealed record AppMember(string Key, string Name, long Ms);

/// <param name="LatestDate">The newest day with data on the machine: what the daily charts' ranges count back from.</param>
/// <param name="Members">Apps the user merged into this one; empty when none.</param>
public sealed record AppDetail(
    string Key,
    string Name,
    string BaseName,
    bool System,
    long Ms,
    int Opens,
    int Days,
    double Share,
    long MedianMs,
    long LongestMs,
    IReadOnlyList<DailyPoint> Daily,
    IReadOnlyList<DailyPoint> DailyOpens,
    IReadOnlyList<HourPoint> Hourly,
    IReadOnlyList<HourPoint> HourlyOpens,
    IReadOnlyList<AppIdentity> Identities,
    string LatestDate,
    IReadOnlyList<AppMember> Members);

public sealed record SyncRun(
    long Id,
    string StartedAt,
    string? FinishedAt,
    string Status,
    long RowsRead,
    long RowsInserted,
    long RowsSkipped,
    string? BackupStatus,
    long? DurationMs,
    string? Error);

/// <summary>How the saves are going, which is all the tray asks of the run log.</summary>
public sealed record SaveHealth(SyncRun? Newest, long ConsecutiveFailures);

public sealed record SyncData(
    IReadOnlyList<SyncRun> Runs,
    long TotalRuns,
    SyncRun? LastSuccess,
    double? HoursSinceSuccess,
    long ConsecutiveFailures,
    KindTotals Stored,
    int DaysWithData,
    string? FirstDate,
    string? LatestDate)
{
    public RecentErrors Errors { get; init; } = RecentErrors.None;
}
