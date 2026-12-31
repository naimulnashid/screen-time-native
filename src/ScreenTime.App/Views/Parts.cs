using System.Globalization;
using ScreenTime.App.Charting;
using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ScreenTime.App.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    /// <summary>The page's h1 and the line under it.</summary>
    /// <param name="aside">The right end of the sub line: the Overview's span of history held.</param>
    public static StackPanel PageHead(string title, string? sub, UIElement? after = null, string? aside = null)
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 35) };
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        head.Children.Add(Ui.NameRow(null, h1, 0));
        if (sub is not null)
        {
            // The line wraps when it runs out of room, so nothing in it is lost.
            var line = Ui.NameRow(null, Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true), 11, after);
            line.Margin = new Thickness(0, 6, 0, 0);
            if (aside is null)
            {
                head.Children.Add(line);
            }
            else
            {
                // Freshness on the left, the span of history on the right.
                var row = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 24 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(line);
                var right = Ui.Text(aside, TextStyle.Small, 400, OnyxTheme.TextDimBrush);
                right.Margin = new Thickness(0, 6, 0, 0);
                right.VerticalAlignment = VerticalAlignment.Top;
                Microsoft.UI.Xaml.Controls.Grid.SetColumn(right, 1);
                row.Children.Add(right);
                head.Children.Add(row);
            }
        }
        return head;
    }

    /// <summary>
    /// A page under another one, headed in one row so its figures start high:
    /// back, mark, name, the line about it, and the menu at the right end.
    /// </summary>
    /// <remarks>
    /// Out of room, the line gives way first, then the name; each ends in an
    /// ellipsis and shows itself whole on hover. The name's column is Auto,
    /// which measures it at infinite width, so its limit is set from the row.
    /// </remarks>
    public static Microsoft.UI.Xaml.Controls.Grid SubpageHead(string backTo, Action goBack, string title, string? sub = null, UIElement? mark = null, UIElement? menu = null)
    {
        // A ground, so a logo can be dropped anywhere along the row.
        var row = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 24), Background = OnyxTheme.TransparentBrush };
        void Add(UIElement? part, GridLength width)
        {
            if (part is null) return;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            Microsoft.UI.Xaml.Controls.Grid.SetColumn((FrameworkElement)part, row.ColumnDefinitions.Count - 1);
            row.Children.Add(part);
        }
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        var name = Ui.NameRow(null, h1, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        var line = Ui.NameRow(null, Ui.Text(sub ?? "", TextStyle.Small, 400, OnyxTheme.TextDimBrush), 0);
        line.VerticalAlignment = VerticalAlignment.Center;
        // On the name's baseline rather than its middle.
        line.Margin = new Thickness(4, 13, 0, 0);
        Add(BackButton(backTo, goBack), GridLength.Auto);
        Add(mark, GridLength.Auto);
        Add(name, GridLength.Auto);
        Add(line, new GridLength(1, GridUnitType.Star));
        // Its dots, like the arrow, line up with the cards and not its unseen edge.
        if (menu is FrameworkElement dots) dots.Margin = new Thickness(0, 0, -5, 0);
        Add(menu, GridLength.Auto);
        row.SizeChanged += (_, e) =>
        {
            var others = row.Children.Where(c => c != name && c != line).Sum(c => c.DesiredSize.Width);
            var gaps = row.ColumnSpacing * (row.ColumnDefinitions.Count - 1);
            h1.MaxWidth = Math.Max(80, e.NewSize.Width - others - gaps - (sub is null ? 0 : 120));
        };
        return row;
    }

    /// <summary>The arrow back to the page above; where it goes is its tooltip.</summary>
    public static Button BackButton(string to, Action go)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = "\uE72B", FontSize = 16, Foreground = OnyxTheme.TextDimBrush },
            Padding = new Thickness(8),
            // The arrow, not the button's unseen edge, lines up with the cards.
            Margin = new Thickness(-8, 0, 0, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = OnyxTheme.TransparentBrush,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        ToolTipService.SetToolTip(button, Ui.TipContent(to));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Back to {to}");
        button.Click += (_, _) => go();
        OnyxCursor.Hand(button);
        return button;
    }

    /// <summary>
    /// A chart's own range, 7d / 30d / 90d / All, in its panel's head: the web
    /// dashboard's RangeMenu. It replaced the top bar's chips (0.2.0), which
    /// scoped every page; only the by-day charts carry one.
    /// </summary>
    public static StackPanel RangeBox(int days, Action<int> changed, string label)
    {
        var box = new OnyxPicker(label, [.. Core.Query.Scope.Ranges.Select(d => new Core.Query.Scope(d).Label)], Array.IndexOf(Core.Query.Scope.Ranges, days), i => changed(Core.Query.Scope.Ranges[i]));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = OnyxTheme.TextDimBrush, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(box);
        return row;
    }

    /// <summary>Time | Opens, the two measures an app's charts switch between (Onyx's <see cref="OnyxSwitch"/>). Time is the default.</summary>
    public static Border MeasureSwitch(Measure current, Action<Measure> changed, string chart) =>
        OnyxSwitch.Of([("time", "Time", "", $"Show {chart} as time"), ("opens", "Opens", "", $"Show {chart} as opens")],
            current == Measure.Time ? "time" : "opens", k => changed(k == "time" ? Measure.Time : Measure.Count));

    /// <summary>
    /// The small uppercase label over a figure, behind its icon: one of
    /// <see cref="LineIcon"/>'s, the same one for the same meaning everywhere.
    /// </summary>
    public static Microsoft.UI.Xaml.Controls.Grid StatLabel(string icon, string text)
    {
        var label = Ui.Caps(text);
        label.IsTextSelectionEnabled = false;
        var head = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(LineIcon.Of(icon, OnyxTheme.TextFaintBrush));
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(label, 1);
        head.Children.Add(label);
        return head;
    }

    /// <summary>
    /// A duration as two rungs with their units set smaller - "6h 42m" -
    /// counting up in the FINAL value's shape, so a figure ending in hours
    /// never races through "3s" and "58m 4s" on the way.
    /// </summary>
    public static StackPanel DurationValue(long ms, Brush? brush = null)
    {
        // The stat style; a unit is a fraction of its figure.
        var size = OnyxText.Size(TextStyle.Stat);
        var parts = Format.SplitDuration(ms);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * 0.06 };
        string Rung(double v, int index)
        {
            var shaped = Format.DurationLike((long)v, ms).Split(' ');
            return index < shaped.Length ? shaped[index].TrimEnd('h', 'm', 's') : "0";
        }
        void Add(int index, string unit, bool gapBefore)
        {
            var value = Ui.Text("", TextStyle.Stat, 650, brush ?? OnyxTheme.TextBrush, -0.035, numeric: true);
            if (gapBefore) value.Margin = new Thickness(size * 0.18, 0, 0, 0);
            CountUp.Apply(value, ms, v => Rung(v, index));
            row.Children.Add(value);
            var unitText = Ui.Text(unit, TextStyle.Stat, 600, OnyxTheme.TextDimBrush);
            unitText.FontSize = size * 0.42;
            unitText.VerticalAlignment = VerticalAlignment.Bottom;
            unitText.Margin = new Thickness(0, 0, 0, size * 0.14);
            row.Children.Add(unitText);
        }
        Add(0, parts.Unit, false);
        if (parts.Sub is { } sub) Add(1, sub.Unit, true);
        return row;
    }

    /// <summary>A plain count, counting up: opens, days.</summary>
    public static TextBlock CountValue(long n, Brush? brush = null)
    {
        var value = Ui.Text("", TextStyle.Stat, 650, brush ?? OnyxTheme.TextBrush, -0.035, numeric: true);
        CountUp.Apply(value, n, v => Math.Round(v).ToString("N0", CultureInfo.GetCultureInfo("en-US")));
        return value;
    }

    /// <summary>One score card: a label, a duration, a line under it.</summary>
    public static Border StatCard(string icon, string label, long ms, string? sub, bool accent = false, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(icon, label));
        var value = DurationValue(ms, accent ? OnyxTheme.AccentBrightBrush : null);
        value.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(value);
        if (sub is not null)
        {
            var s = Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
            s.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(s);
        }
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, delay);
        return card;
    }

    /// <summary>A figure card: label, a value, a line under it (Sync Status, app detail).</summary>
    public static Border FigureCard(string icon, string label, UIElement value, string? sub, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(icon, label));
        if (value is FrameworkElement fe) fe.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(value);
        if (sub is not null)
        {
            var s = Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
            s.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(s);
        }
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, delay);
        return card;
    }

    /// <summary>
    /// The right-aligned callout in a card head: "HEAVIEST DAY  Jul 6" over the
    /// figure in the accent. Every chart card names its headline figure.
    /// </summary>
    public static StackPanel Callout(string label, string detail, string value)
    {
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, HorizontalAlignment = HorizontalAlignment.Right };
        var l = Ui.Caps(label);
        l.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(l);
        head.Children.Add(Ui.Text(detail, TextStyle.Small, 500, OnyxTheme.TextDimBrush));
        box.Children.Add(head);
        var v = Ui.Text(value, TextStyle.H2, 650, OnyxTheme.AccentBrightBrush, -0.02, numeric: true);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        box.Children.Add(v);
        return box;
    }

    public static FitGrid Grid(double min, params UIElement[] children)
    {
        var grid = FitGrid.AutoFit(min, 18.4);
        foreach (var c in children) grid.Children.Add(c);
        return grid;
    }

    /// <summary>A red-bordered alert, for collection that is genuinely failing.</summary>
    public static Border Alert(string title, string body, string? detail = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title, TextStyle.H2, 600, OnyxTheme.DangerBrush));
        var b = Ui.Text(body, TextStyle.Small, 400, OnyxTheme.TextBrush, wrap: true);
        b.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(b);
        if (detail is not null)
        {
            var d = Ui.Paragraph(detail, OnyxTheme.TextDimBrush);
            d.Margin = new Thickness(0, 9, 0, 0);
            stack.Children.Add(d);
        }
        var alert = new Border
        {
            Padding = new Thickness(21, 18, 21, 18),
            CornerRadius = new CornerRadius(Ui.Radius),
            BorderBrush = OnyxTheme.DangerBrush,
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.DangerDimBrush,
            Margin = new Thickness(0, 0, 0, 18.4),
            Child = stack,
        };
        Ui.Rise(alert);
        return alert;
    }

    /// <summary>A page of the two run histories: the shorter page the rulebook lets a run log use (components, "Pager").</summary>
    public const int RunsPageSize = 25;

    /// <summary>
    /// Failed runs of the last week, over the run history rather than under
    /// it, where a page of successes hid them. Null when there are none.
    /// </summary>
    public static Border? RecentErrors(RecentErrors errors)
    {
        if (errors.Shown.Count == 0) return null;
        var box = new StackPanel { Spacing = 6 };
        foreach (var (at, error) in errors.Shown)
        {
            var line = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
            line.FontFamily = OnyxFonts.Mono;
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Format.DateTimeLocal(at), Foreground = OnyxTheme.TextDimBrush });
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " — " + error });
            box.Children.Add(new Border { Background = OnyxTheme.DangerDimBrush, CornerRadius = new CornerRadius(Ui.RadiusSmall), Padding = new Thickness(13, 10, 13, 10), Child = line });
        }
        var days = $"Last {Core.Query.RecentErrors.Days} days";
        return Ui.Panel("Recent errors", errors.Total > errors.Shown.Count ? $"{days}, the newest {errors.Shown.Count} of {Format.Count(errors.Total)}." : $"{days}.", null, box);
    }

    /// <summary>The centred "nothing here" message, with an optional action.</summary>
    public static StackPanel Empty(string title, string body, UIElement? action = null, string? code = null)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(16, 64, 16, 64), MaxWidth = 620 };
        var h = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(h);
        var p = Ui.Text(body, TextStyle.Body, 400, OnyxTheme.TextDimBrush, wrap: true);
        p.TextAlignment = TextAlignment.Center;
        p.Margin = new Thickness(0, 13, 0, 22);
        stack.Children.Add(p);
        if (code is not null)
        {
            var pre = new Border
            {
                Background = OnyxTheme.SurfaceBrush,
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Ui.RadiusSmall),
                Padding = new Thickness(18, 14, 18, 14),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22),
                Child = Ui.Mono(code),
            };
            stack.Children.Add(pre);
        }
        if (action is FrameworkElement a)
        {
            a.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(a);
        }
        return stack;
    }

    /// <summary>A short note under a chart, where a chart needs a second day to exist.</summary>
    public static TextBlock Note(string text)
    {
        var note = Ui.Text(text, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
        note.LineHeight = 23;
        return note;
    }

    /// <summary>
    /// "By day of week" beside "By month", half width each (Onyx rulebook:
    /// components, "Charts"): the pair for a page that already has "Shape of
    /// the day", as on the web dashboard. Both are AVERAGES over recorded
    /// days, never totals: a day nothing was recorded (null) is left out, a
    /// recorded quiet day counts. The weekday card carries the usual range,
    /// counted back from <paramref name="latest"/>; the month card covers the
    /// last twelve months, with its busiest in the head.
    /// </summary>
    public static Microsoft.UI.Xaml.Controls.Grid Rhythm(IReadOnlyList<DailyPoint> daily, string latest, int range, Action<int> changed, string sub, bool rise = true)
    {
        var from = range >= Scope.AllDays ? "" : Days.Add(latest, -(range - 1));
        static List<DayPoint> In(ChartUnit u, IEnumerable<DailyPoint> days) =>
            [.. days.Select(d => new DayPoint(d.Date, d.Ms is { } v ? u.Of(v) : null))];
        var weekDays = daily.Where(d => string.CompareOrdinal(d.Date, from) >= 0).ToList();
        var rawWeek = weekDays.Select(d => new DayPoint(d.Date, d.Ms)).ToList();
        var rawAll = daily.Select(d => new DayPoint(d.Date, d.Ms)).ToList();
        var weekUnit = ChartUnit.For(Charts.WeekdayAverages(rawWeek).Columns.Max(c => c.Average ?? 0), Measure.Time);
        var year = Charts.MonthAverages(rawAll);
        var yearUnit = ChartUnit.For(year.Columns.Max(c => c.Average ?? 0), Measure.Time);

        var weekday = Ui.Panel("By day of week", $"{sub}.", RangeBox(range, changed, "By day of week range"),
            WeekdayChart.Create(In(weekUnit, weekDays), weekUnit.Full, weekUnit.Tick), rise: false);
        var busiest = year.Enough && year.Busiest is { } b ? Callout("Busiest month", b.Title[..b.Title.IndexOf(' ')], Format.Duration((long)b.Average!.Value)) : null;
        var month = Ui.Panel("By month", "Average per day, last 12 months.", busiest,
            MonthChart.Create(In(yearUnit, daily), yearUnit.Full, yearUnit.Tick), rise: false);
        if (rise)
        {
            Ui.Rise(weekday);
            Ui.Rise(month, 60);
        }

        var grid = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 18.4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(weekday);
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(month, 1);
        grid.Children.Add(month);
        // The panels carry their own bottom margin, so stacked they need no gap.
        return Ui.StackWhenNarrow(grid, weekday, month, 680, 0);
    }

    /// <summary>A mono cell (dates in the run table, recorded paths).</summary>
    public static TextBlock MonoCell(string text, Brush? brush = null) => Ui.Mono(text, brush ?? OnyxTheme.TextBrush);
}
