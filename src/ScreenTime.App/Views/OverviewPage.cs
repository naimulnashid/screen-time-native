using ScreenTime.App.Charting;
using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ScreenTime.App.Views;

/// <summary>
/// The laptop's overview, section for section the web dashboard's: three
/// score cards, Daily trend, Activity, Shape of the day, By day of week and
/// By month, Apps by day, and "Where the time went" LAST - it answers whether the
/// numbers can be believed, not how the day was spent.
/// </summary>
/// <remarks>
/// Every figure covers all history. Apps by day carries its own range menu,
/// opening on 30 days, and a Time | Opens switch. Each range of each measure
/// arrives ready-made with its own top apps, so both only pick one.
/// </remarks>
public sealed class OverviewPage(PageContext ctx) : IPage
{
    private OverviewData? _data;
    private List<(string Date, long Total)> _heat = [];
    private Dictionary<string, (string Name, long Total)> _top = [];
    private long _rows;
    private int _stackRange = Scope.DefaultChartDays;
    // Not remembered: the card opens on Time, the primary measure.
    private Measure _stackMeasure = Measure.Time;
    private int _rhythmRange = Scope.DefaultChartDays;

    public void Load()
    {
        var q = ctx.State.Current!;
        _data = q.Overview(Scope.All);
        _heat = q.HeatmapDays();
        _top = q.TopApps();
        _rows = _data.LatestDate is null ? q.RowCount() : 1;
    }

    public void Placeholder()
    {
        _data = ctx.State.Phone is { } phone ? Views.Placeholder.PhoneOverview(phone.ScreenEvents) : Views.Placeholder.Overview();
        _heat = Views.Placeholder.Heat();
        _rows = 1;
    }

    public UIElement Build()
    {
        var data = _data!;
        var state = ctx.State;
        var page = new StackPanel();

        if (data.Phone is { } phone) return BuildPhone(data, phone);

        // All history: no newest day means nothing but gaps was ever recorded.
        if (data.LatestDate is null) return Shell.NoData(ctx);

        // ---- Head: which day the numbers describe, and how long ago they
        // last moved - so "quiet day" and "the sampler died" never look alike.
        // The span of history held sits at the right of the same line.
        var sub = $"Latest data {Format.DayLong(data.LatestDate)}";
        if (state.Sync?.HoursSinceSuccess is { } h) sub += $" · collected {Format.Relative(h)}";
        var stopped = !state.Sampler.Alive && state.Sampler.Updated is not null;
        var days = $"{data.DaysWithData} day{(data.DaysWithData == 1 ? "" : "s")}";
        var span = data.FirstDate is { } first ? $"{Format.DayShort(first)} – {Format.DayShort(data.LatestDate)} · {days}" : null;
        page.Children.Add(Parts.PageHead(state.Device.Label, sub, after: stopped ? Ui.Badge("not recording", Ui.BadgeKind.Bad) : null, aside: span));

        // ---- Score cards. Averaged over days WITH DATA, never the range
        // length: dividing by 30 when the sampler has run for two of them
        // reports a fifteenth of the truth.
        var isToday = data.LatestDate == Core.Data.Time.LocalToday();
        var cards = Parts.Grid(300,
            Parts.StatCard(LineIcon.Clock, isToday ? "Today" : "Latest day", data.Latest, isToday ? "so far" : Format.DayShort(data.LatestDate), accent: true),
            Parts.StatCard(LineIcon.ChartColumn, "Daily average", data.DailyAverage, $"over {days} with data", delay: 60),
            Parts.StatCard(LineIcon.Infinity, "All", data.Total, $"{data.AppCount} app{(data.AppCount == 1 ? "" : "s")}", delay: 120));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);

        // ---- Daily trend
        page.Children.Add(TrendPanel(data.Daily, d => $"Active time per day across {days} with data{d}. Asleep time is deliberately not drawn.",
            "One day of data so far. The trend appears once the sampler has run across more than one day."));

        // ---- Activity
        page.Children.Add(Ui.Panel("Activity", ActivityNote(null), null, ActivityBody()));

        // ---- Shape of the day, right after the heat map (the owner, 2026-12-16)
        page.Children.Add(HourPanel(data.Hourly, Measure.Time, "Shape of the day", "Active time by hour of day, summed over all history."));

        // ---- By day of week, by month: after the heat map, as on the web
        page.Children.Add(RhythmFor(data, "Average active time per day"));

        // ---- Apps by day: time or opens, each ranked by its own measure.
        page.Children.Add(StackCard(data, "Active time per day, top 8 apps stacked; everything else grouped as Other."));

        // ---- Where the time went
        page.Children.Add(Ui.Panel("Where the time went", "Every millisecond the sampler accounted for, and how.", null, KindsBody(data.Kinds)));
        return page;
    }

    /// <summary>
    /// A phone's overview, the web dashboard's: screen time over unlocks,
    /// each as the latest day, the daily average and all history; the trend,
    /// the heat map, the shape of the day, the weekday pair, apps by day; and last, how much
    /// of screen-on any app accounts for. Below Android 9 every word says
    /// "in apps", the unlock row goes, and the last card says why.
    /// </summary>
    private UIElement BuildPhone(OverviewData data, PhoneFacts phone)
    {
        var state = ctx.State;
        var device = state.Phone;
        var page = new StackPanel();
        if (data.LatestDate is null)
            return Parts.Empty("Nothing synced yet", $"{state.DeviceLabel} has registered but has not sent any screen time. Open Screen Time Reporter on the phone and press Sync now.");

        var screen = phone.ScreenEvents;
        var sub = $"Latest data {Format.DayLong(data.LatestDate)}";
        if (state.PhoneHoursSinceSuccess is { } h) sub += $" · collected {Format.Relative(h)}";
        var days = $"{data.DaysWithData} day{(data.DaysWithData == 1 ? "" : "s")}";
        var span = data.FirstDate is { } first ? $"{Format.DayShort(first)} – {Format.DayShort(data.LatestDate)} · {days}" : null;
        page.Children.Add(Parts.PageHead(state.DeviceLabel, sub, aside: span));

        var isToday = data.LatestDate == Core.Data.Time.LocalToday();
        var measure = screen ? "screen on" : "in apps";
        var cards = Parts.Grid(300,
            Parts.StatCard(LineIcon.Clock, isToday ? "Today" : "Latest day", data.Latest, isToday ? $"{measure}, so far" : $"{measure} · {Format.DayShort(data.LatestDate)}", accent: true),
            Parts.StatCard(LineIcon.ChartColumn, "Daily average", data.DailyAverage, $"over {days} with data", delay: 60),
            Parts.StatCard(LineIcon.Infinity, "All", data.Total, $"{data.AppCount} app{(data.AppCount == 1 ? "" : "s")}", delay: 120));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);
        // How many times the phone was picked up: one per unlock session, the
        // count Digital Wellbeing shows. Not recorded below Android 9, so the
        // row goes rather than reading zero.
        if (screen)
        {
            var unlocks = Parts.Grid(300,
                Parts.FigureCard(LineIcon.LockOpen, isToday ? "Unlocks today" : "Unlocks, latest day", Parts.CountValue(phone.UnlocksLatest), isToday ? "pick-ups, so far" : "pick-ups", 180),
                Parts.FigureCard(LineIcon.ChartColumn, "Unlocks per day", Parts.CountValue(phone.UnlocksPerDay), $"over {days} with data", 240),
                Parts.FigureCard(LineIcon.Infinity, "All unlocks", Parts.CountValue(phone.UnlocksTotal), "pick-ups in all history", 300));
            unlocks.Margin = new Thickness(0, 0, 0, 18.4);
            page.Children.Add(unlocks);
        }

        var perDay = screen ? "Screen-on per day" : "Time in apps per day";
        page.Children.Add(TrendPanel(data.Daily, d => $"{perDay} across {days} with data{d}.", "One day of data so far."));

        page.Children.Add(Ui.Panel("Activity", ActivityNote(screen), null, ActivityBody()));

        page.Children.Add(HourPanel(data.Hourly, Measure.Time, "Shape of the day",
            screen ? "Screen-on time by hour of day, summed over all history." : "Time in apps by hour of day, summed over all history."));

        page.Children.Add(RhythmFor(data, screen ? "Average screen-on time per day" : "Average time in apps per day"));

        page.Children.Add(StackCard(data,
            screen
                ? "Time in apps per day, top 8 stacked; everything else grouped as Other. Apps never cover all of screen-on time: see the last card."
                : "Time in apps per day, top 8 stacked; everything else grouped as Other.",
            phone.HomeNames.Count == 0 ? null
                : $"{string.Join(", ", phone.HomeNames)} {(phone.HomeNames.Count == 1 ? "is" : "are")} left out: the home screen is what you pass through between apps, not something you open. It keeps its band under Time."));

        if (!screen)
        {
            page.Children.Add(Ui.Panel($"No screen events on Android {device?.Release}", "Why this phone's figures are time in apps, and why there are no unlocks.", null,
                Parts.Note($"Android only started recording when the screen turns on and off, and when the phone is unlocked, in version 9. This phone runs {device?.Release}, so it reports which app was in front and for how long, and nothing more. The figures above are the time any app, the home screen included, was in the foreground, with overlaps counted once. They leave out the lock screen and system screens, so they read lower than screen-on time would: about a quarter lower on a phone that records both. Unlocks are not recorded at all, so they are left out rather than shown as zero.")));
            return page;
        }
        page.Children.Add(Ui.Panel("Attributed vs unaccounted", "Screen-on time, and how much of it any app accounts for.", null, AttributedBody(data.Total, phone)));
        return page;
    }

    /// <summary>
    /// Time in an app against screen-on, as a donut beside its legend, like
    /// the PC's "Where the time went". The gap is a FINDING, not a defect:
    /// without saying so, the obvious "fix" is to make the headline sum the
    /// apps, which would under-report every day.
    /// </summary>
    private static StackPanel AttributedBody(long screenOn, PhoneFacts phone)
    {
        var inApp = Math.Min(phone.InApps, screenOn);
        long[] values = [inApp, phone.Unaccounted];
        Brush[] fills = [OnyxTheme.AccentBrush, AppTheme.UnknownBrush];
        (string Label, string Hint)[] text =
        [
            ("In an app", "An app was in front, by the phone's own app sessions."),
            ("Unaccounted", "The lock screen, the launcher between apps and system screens: time no app claims."),
        ];
        var total = Math.Max(1, values.Sum());

        var split = new Grid { ColumnSpacing = 40 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var donut = Donut(values, [.. text.Select(t => t.Label)], fills, Format.Duration(screenOn), "screen on");
        split.Children.Add(donut);

        var legend = new Grid { ColumnSpacing = 19, VerticalAlignment = VerticalAlignment.Center };
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        for (var i = 0; i < values.Length; i++)
        {
            legend.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new Grid { ColumnSpacing = 11, Margin = new Thickness(0, 8, 0, 8) };
            name.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            name.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            name.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = fills[i], BorderBrush = OnyxTheme.BorderBrush, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0) });
            var words = new StackPanel();
            words.Children.Add(Ui.Text(text[i].Label, TextStyle.Small, 500));
            words.Children.Add(Ui.Text(text[i].Hint, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));
            Grid.SetColumn(words, 1);
            name.Children.Add(words);
            Grid.SetRow(name, i);
            legend.Children.Add(name);

            var time = Ui.Text(Format.Duration(values[i]), TextStyle.Small, 600, numeric: true);
            time.VerticalAlignment = VerticalAlignment.Center;
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(time, i);
            Grid.SetColumn(time, 1);
            legend.Children.Add(time);
            var pct = Ui.Text(Format.Percent((double)values[i] / total * 100), TextStyle.Body, 400, OnyxTheme.TextDimBrush, numeric: true);
            pct.VerticalAlignment = VerticalAlignment.Center;
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(pct, i);
            Grid.SetColumn(pct, 2);
            legend.Children.Add(pct);
        }
        Grid.SetColumn(legend, 1);
        split.Children.Add(legend);

        var body = new StackPanel();
        body.Children.Add(Ui.StackWhenNarrow(split, donut, legend, 620, 12));
        var ratio = screenOn > 0 ? (double)inApp / screenOn : 0;
        var note = Parts.Note($"Per-app time never adds up to screen-on time, and that is expected: the lock screen, the launcher between apps and system screens all hold time no app claims. Measured here at {ratio:0.00}x. The headline above therefore comes from screen-on events, never from summing the apps.");
        note.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(note);
        return body;
    }

    /// <summary>
    /// Apps by day: one stack with a Time | Opens switch and a range menu
    /// (rulebook: components, "Charts"; two cards of one shape until 0.10.0).
    /// The two measures keep their own top eights: what you spend longest in is
    /// not what you open most. The leading app sits in the subtitle, because
    /// the controls take the head's right slot. Both redraw this card alone.
    /// </summary>
    /// <param name="opensNote">Said under the chart while it shows opens.</param>
    private Border StackCard(OverviewData data, string timeSub, string? opensNote = null) => OnyxRedrawable.Of((redraw, rise) =>
    {
        var time = _stackMeasure == Measure.Time;
        return StackBody(data, time ? timeSub : "Opens per day, top 8 apps stacked; everything else grouped as Other.", time ? null : opensNote, redraw, rise);
    });

    private Border StackBody(OverviewData data, string sub, string? note, Action redraw, bool rise)
    {
        const string title = "Apps by day";
        var measure = _stackMeasure;
        var stack = (measure == Measure.Time ? data.TimeByApp : data.OpensByApp).GetValueOrDefault(_stackRange) ?? StackData.Empty;
        var top = stack.Series.Select((s, i) => (s, i)).FirstOrDefault(x => x.s.Id is not null);
        if (top.s is not null)
            sub += measure == Measure.Time
                ? $" Top app {stack.Names[top.i]}, {Format.Duration(top.s.Total)}."
                : $" Most opened {stack.Names[top.i]}, {Format.Opens(top.s.Total)}.";
        var menu = OnyxSwitch.Aside(
            Parts.MeasureSwitch(measure, m =>
            {
                _stackMeasure = m;
                redraw();
            }, "apps by day"),
            Parts.RangeBox(_stackRange, d =>
            {
                _stackRange = d;
                redraw();
            }, $"{title} range"));
        if (stack.Points.Count < 2)
            return Ui.Panel(title, sub, menu, Parts.Note(stack.Points.Count == 1 ? "One day of data in this range." : "Nothing recorded in this range."), rise);
        var body = new Microsoft.UI.Xaml.Controls.StackPanel();
        body.Children.Add(AppCharts.Stack(stack, measure, ctx.State.Colors));
        body.Children.Add(AppIconView.Legend(stack.Names, ctx.State.Colors, ctx.State.Icons,
            i => stack.Series[i].Id is { } key && data.Pages.Contains(key) ? () => ctx.Navigate(new Route(PageKind.App, key)) : null));
        if (note is not null)
        {
            var text = Parts.Note(note);
            text.Margin = new Thickness(0, 14, 0, 0);
            body.Children.Add(text);
        }
        return Ui.Panel(title, sub, menu, body, rise);
    }

    /// <summary>
    /// Daily trend: Onyx's TrendChart, one continuous line, a dot on each day
    /// above 1.5 times the mean of recorded days. A day cannot pass 24 hours,
    /// so Screen Time's factor is lower than Data Usage's (rulebook:
    /// components, "Charts"). <paramref name="sub"/> takes the "· n days well
    /// above trend" part.
    /// </summary>
    public const double TrendFactor = 1.5;

    private static Border TrendPanel(IReadOnlyList<DailyPoint> daily, Func<string, string> sub, string oneDay)
    {
        var (days, unit) = AppCharts.DayPoints(daily);
        var threshold = Charts.AboveTrendThreshold(days, TrendFactor);
        var spikes = days.Count(d => Charts.IsAboveTrend(d.Value, threshold));
        var heaviest = Stack.PeakOf(daily.Where(d => d.Ms is not null), d => d.Ms ?? 0);
        return Ui.Panel("Daily trend",
            sub(spikes > 0 ? $" · {spikes} {(spikes == 1 ? "day" : "days")} well above trend" : ""),
            heaviest is null ? null : Parts.Callout("Heaviest day", Format.DayShort(heaviest.Date), Format.Duration(heaviest.Ms ?? 0)),
            daily.Count > 1 ? new TrendChart(days, unit.Full, Format.DayLong, unit.Tick, Format.DayShort, TrendFactor) : Parts.Note(oneDay));
    }

    private Border RhythmFor(OverviewData data, string sub) =>
        OnyxRedrawable.Of((redraw, rise) => Parts.Rhythm(data.Daily, data.LatestDate!, _rhythmRange, d =>
        {
            _rhythmRange = d;
            redraw();
        }, sub, rise));

    /// <summary>The heat map's summary: "212h across 142 active days in the last 6 months".</summary>
    public static string HeatSummary(long totalMs, int activeDays, string span) =>
        $"{Format.Duration(totalMs)} across {Format.Count(activeDays)} active {(activeDays == 1 ? "day" : "days")}{span}";

    /// <summary>Kinds of time as Onyx's donut: each in its own shade, all shown.</summary>
    private static DonutChart Donut(long[] values, IReadOnlyList<string> names, Brush[] fills, string total, string caption)
    {
        var items = values.Select((v, i) => new DonutItem(names[i], names[i], v, AppTheme.Hex(((SolidColorBrush)fills[i]).Color), HasPage: false)).ToList();
        var (slices, _, _) = Core.View.Donut.Slices(items, AppTheme.Hex(OnyxTheme.SeriesOtherColor), max: items.Count);
        return new DonutChart(slices, total, caption, v => Format.Duration((long)v)) { VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>
    /// What the heat map counts, and what an outlined day is: the overview's
    /// card and the Activity page's. <paramref name="screenEvents"/> is null
    /// for the PC, and false for a phone below Android 9.
    /// </summary>
    public static string ActivityNote(bool? screenEvents) => screenEvents switch
    {
        null => $"Active time per day. {Unrecorded(false)}",
        true => $"Screen-on per day. {Unrecorded(true)}",
        false => $"Time in apps per day. {Unrecorded(true)}",
    };

    /// <summary>Why a day is outlined rather than empty.</summary>
    private static string Unrecorded(bool phone) =>
        $"Outlined days were never recorded - {(phone ? "before the phone first synced, or evicted before it did" : "before the sampler existed, or while it was not running")} - which is not the same as a quiet day.";

    private Microsoft.UI.Xaml.Controls.StackPanel ActivityBody() => HeatBody(ctx, _heat, new Route(PageKind.Activity), TopDetails(_top));

    /// <summary>Even steps: a day cannot pass 24 hours, so no one day flattens the rest.</summary>
    public static HeatmapKey HeatKey(IReadOnlyList<HeatmapBlock> blocks) =>
        new(blocks, blocks.Count == 0 ? 0 : blocks.Max(b => b.Peak), ms => Format.Duration(ms));

    /// <summary>Under a day's time on a whole device's map: the app it mostly went to.</summary>
    public static Func<string, TooltipDetail?> TopDetails(IReadOnlyDictionary<string, (string Name, long Total)> top) =>
        iso => top.TryGetValue(iso, out var app) ? new TooltipDetail([new(app.Name, Format.Duration(app.Total))]) : null;

    /// <summary>The last six months, with Expand to <paramref name="all"/>. Shared with the app page.</summary>
    public static Microsoft.UI.Xaml.Controls.StackPanel HeatBody(PageContext ctx, IReadOnlyList<(string Date, long Total)> days, Route all, Func<string, TooltipDetail?> details)
    {
        var block = Heatmap.Recent(days);
        var body = new Microsoft.UI.Xaml.Controls.StackPanel();
        var key = HeatKey([block]);
        body.Children.Add(new HeatmapView(block, key, Format.DayLong, details: details));
        // Always offered: a control that appears only once the history is long
        // enough is one nobody finds.
        var expand = Ui.Chip("Expand", false, small: true);
        expand.Click += (_, _) => ctx.Navigate(all);
        body.Children.Add(HeatmapView.Legend(key, HeatSummary(block.Total, block.ActiveDays, " in the last 6 months"), expand));
        return body;
    }

    /// <summary>Hour of day, with the busiest hour as the head's callout. Shared with the app page.</summary>
    public static Border HourPanel(IReadOnlyList<HourPoint> hours, Measure measure, string title, string sub, UIElement? lead = null, bool rise = true)
    {
        var busiest = Stack.PeakOf(hours, x => x.Value);
        var callout = busiest is null ? null : Parts.Callout("Busiest hour", Format.HourOfDay(busiest.Hour), Axis.Value(busiest.Value, measure));
        // A switch (an app page's Time | Opens) goes left of the callout.
        return Ui.Panel(title, sub, lead is null ? callout : OnyxSwitch.Aside(lead, callout), AppCharts.Hourly(hours, measure), rise);
    }

    private static readonly (string Label, string Hint)[] KindText =
    [
        ("Active", "An application was in the foreground."),
        ("Locked", "The lock screen was in front. Positively detected, not inferred."),
        ("Unattributed", "No foreground window, and no positive evidence of a lock. Not guessed at."),
        ("Asleep", "The machine slept, or the sampler was not running. The absence of a measurement, not a quantity."),
    ];

    /// <summary>
    /// The four kinds as a donut, active time in its centre, beside a legend
    /// that gives each its time, share and meaning. Unattributed is shown,
    /// never hidden: it is time the sampler saw no foreground window and
    /// declined to guess, and a growing share means it is not seeing the
    /// desktop. A donut rather than one bar since 0.2.1, at the owner's request.
    /// </summary>
    private static Microsoft.UI.Xaml.Controls.StackPanel KindsBody(KindTotals k)
    {
        long[] values = [k.Active, k.Locked, k.Unknown, k.Gap];
        Brush[] fills = [OnyxTheme.AccentBrush, AppTheme.LockedBrush, AppTheme.UnknownBrush, AppTheme.AsleepBrush];
        var total = Math.Max(1, values.Sum());

        var split = new Grid { ColumnSpacing = 40 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var donut = Donut(values, [.. KindText.Select(t => t.Label)], fills, Format.Duration(k.Active), "active");
        split.Children.Add(donut);

        var legend = new Grid { ColumnSpacing = 19, VerticalAlignment = VerticalAlignment.Center };
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        for (var i = 0; i < 4; i++)
        {
            legend.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new Grid { ColumnSpacing = 11, Margin = new Thickness(0, 8, 0, 8) };
            name.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            name.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            name.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = fills[i], BorderBrush = OnyxTheme.BorderBrush, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0) });
            var words = new Microsoft.UI.Xaml.Controls.StackPanel();
            words.Children.Add(Ui.Text(KindText[i].Label, TextStyle.Small, 500));
            words.Children.Add(Ui.Text(KindText[i].Hint, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));
            Grid.SetColumn(words, 1);
            name.Children.Add(words);
            Grid.SetRow(name, i);
            legend.Children.Add(name);

            var time = Ui.Text(Format.Duration(values[i]), TextStyle.Small, 600, numeric: true);
            time.VerticalAlignment = VerticalAlignment.Center;
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(time, i);
            Grid.SetColumn(time, 1);
            legend.Children.Add(time);
            var pct = Ui.Text(Format.Percent((double)values[i] / total * 100), TextStyle.Body, 400, OnyxTheme.TextDimBrush, numeric: true);
            pct.VerticalAlignment = VerticalAlignment.Center;
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(pct, i);
            Grid.SetColumn(pct, 2);
            legend.Children.Add(pct);
        }
        Grid.SetColumn(legend, 1);
        split.Children.Add(legend);

        var body = new Microsoft.UI.Xaml.Controls.StackPanel();
        body.Children.Add(Ui.StackWhenNarrow(split, donut, legend, 620, 12));
        if (k.UnknownShare >= 10)
        {
            var warn = Ui.Text($"{Format.Percent(k.UnknownShare)} of tracked time is unattributed - the sampler saw no foreground window and declined to guess. A large or growing share means it is not seeing the desktop properly, not that the machine was idle.", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
            warn.Margin = new Thickness(0, 16, 0, 0);
            body.Children.Add(warn);
        }
        return body;
    }
}
