using System.Globalization;
using ScreenTime.App.Charting;
using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ScreenTime.App.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    /// <summary>The page's h1 and the line under it.</summary>
    /// <param name="titleAfter">Beside the h1, after it: an app page's "..." menu.</param>
    /// <param name="aside">The right end of the sub line: the Overview's span of history held.</param>
    public static StackPanel PageHead(string title, string? sub, UIElement? before = null, UIElement? after = null, UIElement? titleExtra = null,
        string? aside = null, UIElement? titleAfter = null)
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 35) };
        if (before is not null) head.Children.Add(before);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        if (titleExtra is not null) titleRow.Children.Add(titleExtra);
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        titleRow.Children.Add(h1);
        if (titleAfter is not null) titleRow.Children.Add(titleAfter);
        head.Children.Add(titleRow);
        if (sub is not null)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11, Margin = new Thickness(0, 6, 0, 0) };
            line.Children.Add(Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true));
            if (after is not null) line.Children.Add(after);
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
    /// A chart's own range, 7d / 30d / 90d / All, in its panel's head: the web
    /// dashboard's RangeMenu. It replaced the top bar's chips (0.2.0), which
    /// scoped every page; only the by-day charts carry one.
    /// </summary>
    public static StackPanel RangeBox(int days, Action<int> changed, string label)
    {
        var box = new ComboBox { FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small), MinWidth = 86, VerticalAlignment = VerticalAlignment.Center };
        foreach (var d in Core.Query.Scope.Ranges) box.Items.Add(new Core.Query.Scope(d).Label);
        box.SelectedIndex = Math.Max(0, Array.IndexOf(Core.Query.Scope.Ranges, days));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0 && Core.Query.Scope.Ranges[box.SelectedIndex] != days) changed(Core.Query.Scope.Ranges[box.SelectedIndex]);
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, label);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = OnyxTheme.TextDimBrush, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(box);
        return row;
    }

    /// <summary>
    /// A segmented switch in a card's head: By App's Table | Grid, and a
    /// chart's Time | Opens (rulebook: components, two measures of one item
    /// share one chart with a switch). One pill outline holds the options,
    /// a thin rule between them; the active one is named in the accent,
    /// semibold, with no fill behind it (the owner, 2026-12-16: two separate
    /// chips read as two independent buttons, not one toggle).
    /// </summary>
    public static Border Switch(IReadOnlyList<(string Key, string Label, string Glyph, string Name)> options, string current, Action<string> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < options.Count; i++)
        {
            var (key, label, glyph, name) = options[i];
            if (i > 0)
                row.Children.Add(new Border { Width = 1, Height = 18, Background = OnyxTheme.BorderBrush, VerticalAlignment = VerticalAlignment.Center });
            var active = current == key;
            var ink = active ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
            var icon = new FontIcon { Glyph = glyph, FontSize = 13, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
            var text = Ui.Text(label, TextStyle.Small, active ? 600 : 500, ink, selectable: false);
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(icon);
            content.Children.Add(text);
            var option = new Button
            {
                Content = content,
                Padding = new Thickness(12, 4, 12, 4),
                MinWidth = 0,
                MinHeight = 0,
                Background = OnyxTheme.TransparentBrush,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Pill(option);
            foreach (var state in new[] { "PointerOver", "Pressed" })
            {
                option.Resources[$"ButtonBackground{state}"] = OnyxTheme.TransparentBrush;
                option.Resources[$"ButtonBorderBrush{state}"] = OnyxTheme.TransparentBrush;
            }
            if (!active)
            {
                option.PointerEntered += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextBrush;
                option.PointerExited += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextDimBrush;
            }
            AutomationProperties.SetName(option, name);
            option.Click += (_, _) =>
            {
                if (key != current) changed(key);
            };
            row.Children.Add(option);
        }
        var outline = new Border
        {
            Child = row,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Pill(outline);
        return outline;
    }

    /// <summary>
    /// Onyx's pill radius: CSS clamps 999px to half the height, WinUI draws an
    /// ellipse, so the radius follows the element's own height.
    /// </summary>
    private static void Pill(Control c) => c.SizeChanged += (_, e) => c.CornerRadius = new CornerRadius(e.NewSize.Height / 2);

    private static void Pill(Border b) => b.SizeChanged += (_, e) => b.CornerRadius = new CornerRadius(e.NewSize.Height / 2);

    /// <summary>Time | Opens, the two measures an app's charts switch between. Time is the default.</summary>
    public static Border MeasureSwitch(Measure current, Action<Measure> changed, string chart) =>
        Switch([("time", "Time", "", $"Show {chart} as time"), ("opens", "Opens", "", $"Show {chart} as opens")],
            current == Measure.Time ? "time" : "opens", k => changed(k == "time" ? Measure.Time : Measure.Count));

    /// <summary>
    /// A card that redraws on its own. <paramref name="build"/> makes the card
    /// from the page's loaded data, given the action that redraws it and
    /// whether to rise; a switch or range menu inside it calls that action,
    /// and only this card is rebuilt, without its rise or a fresh query. The
    /// control that had the keyboard gets it back (matched by its name).
    /// </summary>
    /// <remarks>Until 0.7.1 these controls called <c>ctx.Redraw()</c>, which
    /// re-queries and rebuilds the whole page, every card rising again: the
    /// owner saw the page update for a switch that changes one chart.</remarks>
    public static Border Redrawable(Func<Action, bool, UIElement> build)
    {
        var host = new Border();
        void Redraw()
        {
            var focused = host.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
            var name = focused is not null && Within(focused, host) ? AutomationProperties.GetName(focused) : null;
            // Back the same way it came, so a click leaves no keyboard focus ring.
            var how = focused is Control { FocusState: not FocusState.Unfocused } had ? had.FocusState : FocusState.Programmatic;
            var card = build(Redraw, false);
            host.Child = card;
            if (string.IsNullOrEmpty(name) || card is not FrameworkElement fe) return;
            fe.Loaded += (_, _) =>
            {
                if (Find(fe, name) is Control c) c.Focus(how);
            };
        }
        host.Child = build(Redraw, true);
        return host;
    }

    private static bool Within(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    private static DependencyObject? Find(DependencyObject root, string name)
    {
        if (AutomationProperties.GetName(root) == name) return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), name) is { } hit) return hit;
        return null;
    }

    /// <summary>Controls side by side in a card's head, in the order given.</summary>
    public static StackPanel Aside(params UIElement?[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Top };
        foreach (var item in items)
            if (item is FrameworkElement e)
            {
                e.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(e);
            }
        return row;
    }

    /// <summary>The small uppercase label over a figure.</summary>
    public static TextBlock StatLabel(string text)
    {
        var label = Ui.Caps(text);
        label.IsTextSelectionEnabled = false;
        return label;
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
    public static Border StatCard(string label, long ms, string? sub, bool accent = false, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(label));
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
    public static Border FigureCard(string label, UIElement value, string? sub, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(label));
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
        return grid;
    }

    /// <summary>A mono cell (dates in the run table, recorded paths).</summary>
    public static TextBlock MonoCell(string text, Brush? brush = null) => Ui.Mono(text, brush ?? OnyxTheme.TextBrush);
}
