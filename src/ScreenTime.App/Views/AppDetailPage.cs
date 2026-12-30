using ScreenTime.App.Charting;
using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ScreenTime.App.Views;

/// <summary>
/// One app over all history: Total, Opens, Typical session, Longest; then the
/// daily trend, the heat map and the shape of the day (the overview's order),
/// the first and last switching between time and opens, Merged from, and Merged apps when the user merged any into this one.
/// </summary>
/// <remarks>
/// <para>Time and opens are one chart with a Time | Opens switch (0.7.0, the
/// owner's call; they were two cards), never one chart with two scales, which
/// would invite comparing heights that mean different things. The range menu
/// applies to whichever is shown.</para>
/// <para>A merged app's page goes to its target's: a bookmark made before the
/// merge still lands on the app it is now part of.</para>
/// </remarks>
public sealed class AppDetailPage(PageContext ctx, string key) : IPage
{
    private AppDetail? _app;
    private bool _exists;
    private string? _mergedInto;
    private int _range = Scope.DefaultChartDays;
    private int _rhythmRange = Scope.DefaultChartDays;
    // Time | Opens on Daily trend and Shape of the day. Not remembered: each
    // app page opens on Time, the primary measure.
    private Measure _dailyMeasure = Measure.Time;
    private Measure _hourMeasure = Measure.Time;

    /// <summary>The device's recorded days, for the weekday pair: an idle recorded day is the app's 0.</summary>
    private List<(string Date, long Total)> _recorded = [];

    public Route Back { get; } = new(PageKind.Apps);

    public void Load()
    {
        var q = ctx.State.Current!;
        _mergedInto = q.MergedInto(key);
        if (_mergedInto is not null) return;
        _app = q.AppDetailFor(key, Scope.All);
        _exists = _app is not null || q.AppExists(key);
        _recorded = _app is null ? [] : q.HeatmapDays();
    }

    public void Placeholder()
    {
        _app = Views.Placeholder.App(key);
        _exists = true;
        _recorded = [.. _app.Daily.Select(d => (d.Date, d.Ms ?? 0))];
    }

    /// <summary>The app's time on every day its device recorded: a recorded day without it is a zero, not a gap.</summary>
    public static List<(string Date, long Total)> HeatDays(AppDetail? app, IEnumerable<(string Date, long Total)> recorded)
    {
        var ms = (app?.Daily ?? []).Where(d => d.Ms is not null).ToDictionary(d => d.Date, d => d.Ms!.Value);
        return [.. recorded.Select(d => (d.Date, ms.GetValueOrDefault(d.Date)))];
    }

    /// <summary>Under the app's time on a day: how much of that day's whole it was.</summary>
    public static Func<string, TooltipDetail?> HeatDetails(AppDetail? app, IEnumerable<(string Date, long Total)> recorded)
    {
        var mine = HeatDays(app, recorded).ToDictionary(d => d.Date, d => d.Total);
        var all = recorded.ToDictionary(d => d.Date, d => d.Total);
        return iso => mine.GetValueOrDefault(iso) is var ms and > 0 && all.GetValueOrDefault(iso) is var day and > 0
            ? new TooltipDetail([new("All apps", Format.Duration(day), Charts.FormatShare(Math.Min(100, Charts.ShareOf(ms, day))))])
            : null;
    }

    /// <summary>Shorter than the overview's note, which says why a day is outlined: this one shares its line with a name.</summary>
    public static string HeatNote(string app) => $"Time in {app} per day. Outlined days were never recorded, which is not the same as a quiet day.";

    public UIElement Build()
    {
        var page = new StackPanel();
        if (_mergedInto is { } into)
        {
            // After the build that is running now, not inside it.
            ctx.Window.DispatcherQueue.TryEnqueue(() => ctx.Navigate(new Route(PageKind.App, into)));
            return page;
        }
        var back = Ui.Link("← All apps", () => ctx.Navigate(Back));
        back.Margin = new Thickness(0, 0, 0, 10);

        // All history: no rows means no such app; there is no range to be outside of.
        if (!_exists || _app is null)
        {
            page.Children.Add(back);
            page.Children.Add(Parts.Empty("No such app", "Nothing in the history resolves to this app."));
            return page;
        }
        // Re-checked here, not just on the table's link: a page of one bar says nothing.
        if (!UsageQueries.EarnsDetailPage(_app.Ms))
        {
            page.Children.Add(back);
            page.Children.Add(Parts.Empty(_app.Name, $"Only {Format.Duration(_app.Ms)} recorded. A page here would be a single bar, so there is nothing to show over time yet."));
            return page;
        }

        var app = _app;
        var state = ctx.State;
        var mark = AppIconView.Create(app.Name, state.Colors, state.Icons, 30);
        // Rename, recolour and logo; no hide or merge, which belong to By App.
        var menu = AppActions.Menu(ctx, app.Key, app.Name, app.BaseName, alwaysVisible: true);
        var phone = state.Phone is not null;
        var head = Parts.PageHead(app.Name, phone
                ? $"{Format.Percent(app.Share)} of all time in apps{(app.System ? " · system app" : "")}"
                : $"{Format.Percent(app.Share)} of all active time{(app.System ? " · Windows component" : "")}",
            before: back, titleExtra: mark, titleAfter: menu);
        AppActions.AcceptLogoDrop(ctx, head, app.Name);
        page.Children.Add(head);

        var days = $"{app.Days} day{(app.Days == 1 ? "" : "s")}";
        var cards = Parts.Grid(215,
            Parts.FigureCard(LineIcon.Clock, "Total", Parts.DurationValue(app.Ms, OnyxTheme.AccentBrightBrush), $"across {days}"),
            Parts.FigureCard(LineIcon.MousePointerClick, "Opens", Parts.CountValue(app.Opens, null), "times brought to the foreground", 60),
            // Median, not mean: one four-hour sitting drags a mean somewhere no
            // actual visit ever was.
            Parts.FigureCard(LineIcon.Timer, "Typical session", Parts.DurationValue(app.MedianMs, null), "median, not mean", 120),
            Parts.FigureCard(LineIcon.Hourglass, "Longest", Parts.DurationValue(app.LongestMs, null), "single unbroken session", 180));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);

        // ---- Daily trend: time or opens per day, one card with a switch
        // (rulebook: components; two cards until 0.7.0), under a range counted
        // back from the machine's newest day. The peak sits in the subtitle,
        // beside the menu. The switch and the menu redraw this card alone.
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) =>
        {
            var from = _range >= Scope.AllDays ? "" : Days.Add(app.LatestDate, -(_range - 1));
            bool In(DailyPoint d) => string.CompareOrdinal(d.Date, from) >= 0;
            var opens = _dailyMeasure == Measure.Count;
            var daily = (opens ? app.DailyOpens : app.Daily).Where(In).ToList();
            var peak = Stack.PeakOf(daily, d => d.Ms ?? 0);
            var sub = opens
                ? $"How many times {app.Name} was opened each day.{(peak is null ? "" : $" Most {Format.DayShort(peak.Date)}, {Format.Opens(peak.Ms ?? 0)}.")}"
                : $"Time in {app.Name} per day.{(peak is null ? "" : $" Heaviest day {Format.DayShort(peak.Date)}, {Format.Duration(peak.Ms ?? 0)}.")}";
            return Ui.Panel("Daily trend", sub,
                OnyxSwitch.Aside(
                    Parts.MeasureSwitch(_dailyMeasure, m =>
                    {
                        _dailyMeasure = m;
                        redraw();
                    }, "the daily trend"),
                    Parts.RangeBox(_range, d =>
                    {
                        _range = d;
                        redraw();
                    }, "Daily trend range")),
                daily.Count > 1 ? AppCharts.Daily(daily, _dailyMeasure)
                    : Parts.Note(daily.Count == 1 ? "One day of data for this app in this range." : "Nothing recorded in this range."),
                rise);
        }));

        // ---- Activity, where the overview has it
        page.Children.Add(Ui.Panel("Activity", HeatNote(app.Name), null,
            OverviewPage.HeatBody(ctx, HeatDays(app, _recorded), new Route(PageKind.Activity, app.Key), HeatDetails(app, _recorded))));

        // ---- Shape of the day, after the heat map as on the overview: time
        // or opens by hour, the same switch.
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) =>
        {
            var opens = _hourMeasure == Measure.Count;
            return OverviewPage.HourPanel(opens ? app.HourlyOpens : app.Hourly, _hourMeasure, "Shape of the day",
                opens ? "The hour an open began, not the hours it went on for." : "When this app is usually open.",
                Parts.MeasureSwitch(_hourMeasure, m =>
                {
                    _hourMeasure = m;
                    redraw();
                }, "the shape of the day"),
                rise);
        }));

        // The overview's pair, for this app: every day the device recorded,
        // the app's time or 0, so the averages compare days rather than only
        // the app's own days.
        var appMs = app.Daily.Where(d => d.Ms is not null).ToDictionary(d => d.Date, d => d.Ms!.Value);
        var rhythm = Days.Fill(_recorded).Select(d => new DailyPoint(d.Date, d.Ms is null ? null : appMs.GetValueOrDefault(d.Date))).ToList();
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) => Parts.Rhythm(rhythm, app.LatestDate, _rhythmRange, d =>
        {
            _rhythmRange = d;
            redraw();
        }, $"Average time in {app.Name} per day", rise)));

        // So a merge is never silent: a versioned WindowsApps folder folds
        // into one app, and the day a merge is wrong, this is where it shows.
        var ids = new DataTable([new(phone ? "Package" : "Recorded identity"), new("Time")]) { RowPadding = 10 };
        foreach (var id in app.Identities)
        {
            // Trimmed when the panel is narrower than the path; the tip has it whole.
            var path = Parts.MonoCell(id.Path, OnyxTheme.TextDimBrush);
            Ui.SetTip(path, id.Path);
            ids.AddRow([path, DataTable.Cell(Format.Duration(id.Ms))]);
        }
        var merged = new StackPanel();
        merged.Children.Add(ids.Build());
        if (app.Identities.Count == 1)
        {
            var one = Parts.Note(phone ? "One package, so nothing was merged here." : "One identity, so nothing was merged here.");
            one.Margin = new Thickness(0, 14, 0, 0);
            merged.Children.Add(one);
        }
        page.Children.Add(phone
            ? Ui.Panel("Packages", "The Android packages counted in this entry, so a merge is never silent.", null, merged)
            : Ui.Panel("Merged from", "Everything that resolved into this entry, so a merge is never silent.", null, merged));

        if (app.Members.Count > 0)
        {
            var members = new DataTable([new("App", Left: true), new("Time"), new("", Width: 60)]) { RowPadding = 10 };
            foreach (var m in app.Members)
                members.AddRow([
                    Ui.NameRow(null, DataTable.Cell(m.Name, numeric: false), 0),
                    DataTable.Cell(Format.Duration(m.Ms)),
                    AppActions.Separate(ctx, m.Key, m.Name),
                ]);
            page.Children.Add(Ui.Panel("Merged apps", "Apps you merged into this one. Their time and opens are counted here, on every page.", null, members.Build()));
        }
        return page;
    }
}
