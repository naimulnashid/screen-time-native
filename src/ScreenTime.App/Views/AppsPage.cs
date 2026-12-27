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
/// By App, over all history: Top apps and Most opened, then every app as a
/// table or a grid of cards. The list opens on the apps that clear
/// <see cref="AppList"/> and folds the tail behind "Show all", saying how many
/// it folded and how much time they hold - so the list still visibly sums to
/// the Overview's total.
/// </summary>
/// <remarks>
/// <para>Apps the user hid (Naming/AppPrefs.cs) leave the list and both
/// rankings and nothing else; "Show N hidden" lists them again to bring one
/// back. Neither view shows a share: the table's Share column went in 0.2.0,
/// as on the web dashboard, and the rankings show the large shares.</para>
/// <para>System components are listed, not hidden, but marked: hiding them
/// would make the rows stop adding up, and File Explorer genuinely IS
/// foreground time - you were looking at a folder.</para>
/// </remarks>
public sealed class AppsPage(PageContext ctx) : IPage
{
    private ByAppData? _data;
    private string _sort = "time";
    private bool _asc;
    private bool _expanded;
    private bool _showHidden;
    // The search lives on the page, not in the tree: a sort, a save landing or
    // a toggle rebuilds the tree, and the query and its focus survive that.
    private string _query = "";
    private TextBox? _box;
    private bool _searchFocused;
    /// <summary>Redraws the Apps list alone (Parts.Redrawable).</summary>
    private Action? _refreshList;

    public void Load() => _data = ctx.State.Current!.ByApp(Scope.All);

    public void Placeholder() => _data = Views.Placeholder.ByApp();

    public UIElement Build()
    {
        var data = _data!;
        var page = new StackPanel();
        var days = $"{data.DaysWithData} day{(data.DaysWithData == 1 ? "" : "s")}";
        page.Children.Add(Parts.PageHead("By App", $"{data.Apps.Count} app{(data.Apps.Count == 1 ? "" : "s")} across {days}"));

        if (data.Apps.Count == 0) return Shell.NoData(ctx);

        void Open(RankBar b) => ctx.Navigate(new Route(PageKind.App, b.Id));
        // Onyx's ranking, each bar in its app's own colour; a bar whose app has a page opens it.
        RankChart Rank(IReadOnlyList<AppRow> apps, Measure measure)
        {
            long Of(AppRow a) => measure == Measure.Time ? a.Ms : a.Opens;
            var unit = ChartUnit.For(apps.Count == 0 ? 0 : apps.Max(Of), measure);
            return new RankChart(apps.Select(a => new RankBar(a.Key, a.Name, unit.Of(Of(a)), AppTheme.Hex(AppTheme.App(ctx.State.Colors, a.Name)), a.Detailed)),
                unit.Full, unit.Tick, whole: measure == Measure.Time ? "all app time" : "all opens", open: Open);
        }
        var shown = data.Apps.Where(a => !a.Hidden).ToList();
        var phone = ctx.State.Phone is not null;
        // The two rankings side by side, stacking when the page is narrow (the
        // web's grid-2). The grid gives the gap, so the cards drop their own margin.
        var top = Ui.Panel("Top apps", phone ? "Time in each app, by package." : "Grouped by resolved app, not by executable path.", null,
            Rank(shown.Take(8).ToList(), Measure.Time));
        top.Margin = new Thickness(0);
        var rankings = Parts.Grid(460, top);
        rankings.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(rankings);
        // Its own sort, not a slice of the list above: the top eight by time
        // are not the top eight by opens, which is the reason for a second chart.
        // A phone's home screen is passed through between apps, not opened:
        // it would top this chart by far. It keeps its time everywhere.
        var opened = shown.Where(a => a.Opens > 0 && !a.Home).OrderByDescending(a => a.Opens).ThenByDescending(a => a.Ms).Take(8).ToList();
        var homes = shown.Where(a => a.Home && a.Opens > 0).ToList();
        if (opened.Count > 0)
        {
            var body = new StackPanel();
            body.Children.Add(Rank(opened, Measure.Count));
            if (homes.Count > 0)
            {
                var note = Parts.Note($"{string.Join(", ", homes.Select(h => h.Name))} {(homes.Count == 1 ? "is" : "are")} left out, with {Format.Opens(homes.Sum(h => h.Opens))}: the home screen is what you pass through between apps, not something you open.");
                note.Margin = new Thickness(0, 14, 0, 0);
                body.Children.Add(note);
            }
            var most = Ui.Panel("Most opened", "Ranked by how often you switched to it.", null, body);
            most.Margin = new Thickness(0);
            rankings.Children.Add(most);
        }

        var folded = shown.Any(a => !a.Listed);
        // Table | Grid redraws this card alone; a sort, a toggle under the list
        // or a letter typed redraws the list alone. Neither re-queries.
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) =>
        {
            var apps = new StackPanel();
            apps.Children.Add(SearchBox(data));
            apps.Children.Add(OnyxRedrawable.Of((list, listRise) =>
            {
                _refreshList = list;
                return List(data, rise && listRise);
            }));
            return Ui.Panel("Apps",
                (folded ? AppList.Rule + " " : "") + Adds(ctx.State.Phone),
                ViewToggle(redraw), apps, rise);
        }));
        return page;
    }

    /// <summary>What the list adds up to: the total on the PC, never on a phone.</summary>
    private static string Adds(PhoneDevice? phone) => phone switch
    {
        null => "Every app together sums to the active total: the sampler records exactly one foreground app at a time, so the apps partition the time rather than overlapping it.",
        { ScreenEvents: true } => "Every app together comes to less than screen-on time: the lock screen, the launcher between apps and system screens hold time no app claims.",
        _ => "Every app together can come to more than the overview's total, which counts time when two apps overlapped once.",
    };

    public FrameworkElement? SearchField => _box;

    public bool FocusSearch()
    {
        if (_box is not { IsLoaded: true } box) return false;
        box.Focus(FocusState.Keyboard);
        box.SelectAll();
        return true;
    }

    /// <summary>
    /// The full-width search row at the top of the list (rulebook: ui,
    /// "Filters"): a magnifier, the field, and a clear button once something
    /// is typed. Typing redraws the list only, never the page, so the charts
    /// above stay and the field keeps the keyboard.
    /// </summary>
    private Grid SearchBox(ByAppData data)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        var box = new TextBox
        {
            Text = _query,
            PlaceholderText = "Search apps",
            MinHeight = 0,
            Padding = new Thickness(36, 8, 38, 8),
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.SurfaceInsetBrush,
            BorderBrush = OnyxTheme.BorderInputBrush,
            Foreground = OnyxTheme.TextBrush,
            PlaceholderForeground = OnyxTheme.TextFaintBrush,
            SelectionHighlightColor = OnyxTheme.AccentBrush,
            IsSpellCheckEnabled = false,
            IsTextPredictionEnabled = false,
        };
        foreach (var state in new[] { "", "PointerOver", "Focused" })
        {
            box.Resources[$"TextControlBackground{state}"] = OnyxTheme.SurfaceInsetBrush;
            box.Resources[$"TextControlForeground{state}"] = OnyxTheme.TextBrush;
            box.Resources[$"TextControlPlaceholderForeground{state}"] = OnyxTheme.TextFaintBrush;
            box.Resources[$"TextControlBorderBrush{state}"] = state == "Focused" ? OnyxTheme.AccentBrush : OnyxTheme.BorderInputBrush;
        }
        // WinUI thickens the bottom edge of a focused field; here the whole edge turns accent instead.
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        // Its own clear button stands in for WinUI's, which shows only while focused.
        box.Resources["TextControlButtonForeground"] = OnyxTheme.TransparentBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, "Search apps");
        row.Children.Add(box);

        var glass = new FontIcon
        {
            Glyph = "",
            FontSize = 14,
            Foreground = OnyxTheme.TextFaintBrush,
            Margin = new Thickness(13, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        row.Children.Add(glass);

        var clear = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 12, Foreground = OnyxTheme.TextDimBrush },
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Margin = new Thickness(0, 0, 5, 0),
            CornerRadius = new CornerRadius(6),
            Background = OnyxTheme.TransparentBrush,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = _query.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        clear.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        clear.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        OnyxCursor.Hand(clear);
        Ui.SetTip(clear, "Clear search");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(clear, "Clear search");
        clear.Click += (_, _) =>
        {
            box.Text = "";
            box.Focus(FocusState.Programmatic);
        };
        row.Children.Add(clear);

        box.TextChanged += (_, _) =>
        {
            if (box.Text == _query) return;
            _query = box.Text;
            clear.Visibility = _query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _refreshList?.Invoke();
        };
        // Esc empties the field first, then leaves it.
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != global::Windows.System.VirtualKey.Escape) return;
            e.Handled = true;
            if (box.Text.Length > 0) box.Text = "";
            else Blur(box);
        };
        box.GotFocus += (s, _) => { if (ReferenceEquals(s, _box)) _searchFocused = true; };
        box.LostFocus += (s, _) => { if (ReferenceEquals(s, _box)) _searchFocused = false; };
        // A rebuild while typing (a save landing, a sort) hands the keyboard to the new field.
        if (_searchFocused)
            box.Loaded += (_, _) =>
            {
                box.Focus(FocusState.Programmatic);
                box.SelectionStart = box.Text.Length;
            };
        _box = box;
        return row;
    }

    /// <summary>
    /// Takes the keyboard out of the field. Nothing on the page around it takes
    /// focus, so the page's scroller does, which leaves the arrow keys scrolling.
    /// </summary>
    private static void Blur(DependencyObject from)
    {
        for (var d = VisualTreeHelper.GetParent(from); d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is not ScrollViewer scroller) continue;
            scroller.IsTabStop = true;
            scroller.UseSystemFocusVisuals = false;
            scroller.Focus(FocusState.Programmatic);
            return;
        }
    }

    /// <summary>Table or Grid, remembered with the app's preferences.</summary>
    private Border ViewToggle(Action redraw) =>
        OnyxSwitch.Of([("table", "Table", "\uE8FD", "Show apps as a table"), ("grid", "Grid", "\uF0E2", "Show apps as a grid")], ctx.State.AppsView, view =>
        {
            ctx.State.AppsView = view;
            redraw();
        });

    private StackPanel List(ByAppData data, bool rise)
    {
        var listed = _showHidden ? data.Apps.ToList() : data.Apps.Where(a => !a.Hidden).ToList();
        // A search looks through EVERY app, the folded tail and the hidden ones
        // included: the folding shortens a list read top to bottom, and someone
        // typing a name already knows which app they want.
        var words = AppSearch.Words(_query);
        var searching = words.Length > 0;
        var visible = searching
            ? data.Apps.Where(a => AppSearch.Matches(AppSearch.Text(a.Name, a.BaseName, a.Key), words)).ToList()
            : _expanded ? listed : listed.Where(a => a.Listed).ToList();
        IEnumerable<AppRow> ordered = _sort switch
        {
            "name" => visible.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            "opens" => visible.OrderBy(a => a.Opens),
            "days" => visible.OrderBy(a => a.Days),
            _ => visible.OrderBy(a => a.Ms),
        };
        if (!_asc) ordered = ordered.Reverse();
        // Hidden apps after all the others whatever the sort (rulebook: ui,
        // "Hide, do not delete"). OrderBy is stable: each group keeps the order.
        var rows = ordered.OrderBy(a => a.Hidden).ToList();
        // What an app may be merged into: every other app, as shown.
        var candidates = data.Apps.Select(a => (a.Key, a.Name, a.BaseName)).ToList();

        var body = new StackPanel();
        if (searching && rows.Count == 0)
        {
            body.Children.Add(Parts.Note($"No app matches “{_query.Trim()}”"));
            return body;
        }
        body.Children.Add(ctx.State.AppsView == "grid" ? Grid(rows, candidates, rise: rise && !searching) : Table(rows, candidates));
        // The Show all and Show hidden chips step aside while searching; they come back as they were.
        if (searching) return body;

        var hidden = data.Apps.Count(a => a.Hidden);
        var rest = listed.Where(a => !a.Listed).ToList();
        if (rest.Count == 0 && hidden == 0) return body;
        var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 18, 0, 0) };
        if (rest.Count > 0)
        {
            var toggle = Ui.Chip(_expanded ? "Show fewer apps" : $"Show all {listed.Count} apps", false);
            toggle.Click += (_, _) =>
            {
                _expanded = !_expanded;
                _refreshList?.Invoke();
            };
            more.Children.Add(toggle);
        }
        if (hidden > 0)
        {
            var show = Ui.Chip(_showHidden ? $"Leave out the {hidden} hidden" : $"Show {hidden} hidden", false);
            show.Click += (_, _) =>
            {
                _showHidden = !_showHidden;
                _refreshList?.Invoke();
            };
            more.Children.Add(show);
        }
        if (!_expanded && rest.Count > 0)
        {
            var note = Ui.Text($"{rest.Count} more, {Format.Duration(rest.Sum(a => a.Ms))} between them", TextStyle.Small, 400, OnyxTheme.TextDimBrush);
            note.VerticalAlignment = VerticalAlignment.Center;
            more.Children.Add(note);
        }
        body.Children.Add(more);
        return body;
    }

    private UIElement Table(List<AppRow> rows, IReadOnlyList<(string Key, string Name, string BaseName)> candidates)
    {
        Controls.Column Sortable(string header, string key, bool left = false, double? width = null) =>
            new(header, Width: width, Left: left, OnSort: () =>
            {
                if (_sort == key) _asc = !_asc;
                else
                {
                    _sort = key;
                    _asc = key == "name";
                }
                _refreshList?.Invoke();
            }, SortMark: _sort == key ? (_asc ? "↑" : "↓") : null);

        var table = new DataTable([
            Sortable("App", "name", left: true),
            Sortable("Time", "time"),
            Sortable("Opens", "opens"),
            Sortable("Days", "days"),
        ]) { RowPadding = 12 };

        foreach (var a in rows)
        {
            var (name, hover) = AppActions.NameCell(ctx, a.Key, a.Name, a.BaseName, a.System, a.Detailed, hidden: a.Hidden, candidates: candidates);
            if (a.Hidden) name.Opacity = 0.6;
            table.AddRow([
                name,
                DataTable.Cell(Format.Duration(a.Ms), weight: 600),
                DataTable.Cell(Format.Count(a.Opens), OnyxTheme.TextDimBrush),
                DataTable.Cell(Format.Count(a.Days), OnyxTheme.TextFaintBrush),
            ], onOpen: a.Detailed ? () => ctx.Navigate(new Route(PageKind.App, a.Key)) : null, onHover: hover);
        }
        return table.Build();
    }

    /// <summary>
    /// Each app a card: its logo large, then the figures. The whole card opens
    /// the detail page when the app has one; its own buttons are left alone.
    /// </summary>
    private StackPanel Grid(List<AppRow> rows, IReadOnlyList<(string Key, string Name, string BaseName)> candidates, bool rise = true)
    {
        var state = ctx.State;
        var cards = rows.Select((a, i) =>
        {
            var stack = new StackPanel();
            var top = new Grid { Margin = new Thickness(0, 0, 0, 13) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mark = AppIconView.Create(a.Name, state.Colors, state.Icons, 52);
            mark.HorizontalAlignment = HorizontalAlignment.Left;
            top.Children.Add(mark);
            var menu = AppActions.Menu(ctx, a.Key, a.Name, a.BaseName, a.Hidden, candidates);
            menu.VerticalAlignment = VerticalAlignment.Top;
            Microsoft.UI.Xaml.Controls.Grid.SetColumn(menu, 1);
            top.Children.Add(menu);
            stack.Children.Add(top);

            var title = Ui.Text(a.Name, TextStyle.Body, 600, selectable: false);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            Ui.SetTip(title, a.Detailed ? $"{a.Name} - open detail" : $"{a.Name} - under a minute recorded, too little for a detail page");
            stack.Children.Add(title);
            if (a.System || a.Hidden)
            {
                var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
                if (a.System) badges.Children.Add(Ui.Badge("system", padding: new Thickness(7, 1.5, 7, 2)));
                if (a.Hidden) badges.Children.Add(Ui.Badge("hidden", padding: new Thickness(7, 1.5, 7, 2)));
                stack.Children.Add(badges);
            }
            var total = Ui.Text(Format.Duration(a.Ms), TextStyle.H2, 650, OnyxTheme.TextBrush, -0.02, numeric: true);
            total.Margin = new Thickness(0, 11, 0, 0);
            stack.Children.Add(total);
            var opens = Ui.Text(Format.Opens(a.Opens), TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true);
            opens.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(opens);
            stack.Children.Add(Ui.Text($"{a.Days} active {(a.Days == 1 ? "day" : "days")}", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush));

            var card = new Border
            {
                Background = OnyxTheme.SurfaceInsetBrush,
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Ui.RadiusSmall),
                Padding = new Thickness(18, 17, 18, 16),
                Child = stack,
                Opacity = a.Hidden ? 0.6 : 1,
            };
            // Its ground is the inset shade, which a skeleton would take for content.
            Skeleton.Card(card);
            Ui.HoverLift(card, 3);
            card.PointerEntered += (_, _) =>
            {
                card.Background = OnyxTheme.SurfaceBrush;
                if (a.Detailed) card.BorderBrush = OnyxTheme.AccentGlowBrush;
                menu.Opacity = 1;
                if (a.Hidden) card.Opacity = 1;
            };
            card.PointerExited += (_, _) =>
            {
                card.Background = OnyxTheme.SurfaceInsetBrush;
                card.BorderBrush = OnyxTheme.BorderBrush;
                if (menu.FocusState == FocusState.Unfocused) menu.Opacity = 0;
                if (a.Hidden) card.Opacity = 0.6;
            };
            if (a.Detailed)
            {
                OnyxCursor.Hand(card);
                // Text as wide as itself: the card's blank space shows the hand, the
                // selectable figures the I-beam (rulebook: ui, "Cursor").
                foreach (var text in stack.Children.OfType<TextBlock>()) text.HorizontalAlignment = HorizontalAlignment.Left;
                card.Tapped += (_, e) =>
                {
                    if (Ui.FromButton(e.OriginalSource as DependencyObject, card)) return;
                    ctx.Navigate(new Route(PageKind.App, a.Key));
                };
            }
            AppActions.AcceptLogoDrop(ctx, card, a.Name);
            // Not per keystroke: cards rising again on every letter typed would flicker.
            if (rise) Ui.Rise(card, Math.Min(i * 22, 360));
            return (UIElement)card;
        }).ToArray();
        // Hidden apps start on a row of their own, in columns as wide as the rest.
        var groups = new StackPanel { Spacing = 18.4 };
        var shown = rows.Count(a => !a.Hidden);
        foreach (var part in new[] { cards[..shown], cards[shown..] })
        {
            if (part.Length == 0) continue;
            var grid = Parts.Grid(205, part);
            grid.MinTracks = cards.Length;
            groups.Children.Add(grid);
        }
        return groups;
    }
}
