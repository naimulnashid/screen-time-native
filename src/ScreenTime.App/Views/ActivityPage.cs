using ScreenTime.App.Charting;
using ScreenTime.App.Theme;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ScreenTime.App.Views;

/// <summary>
/// The full history as 26-week blocks stacked oldest first, from the first
/// day with data. Growing downward keeps the cells the overview's size however
/// many years accumulate; one colour scale across every block, so a shade
/// means the same time in every row. With <paramref name="appKey"/>, that app's
/// time alone, over the days its device recorded.
/// </summary>
public sealed class ActivityPage(PageContext ctx, string? appKey = null) : IPage
{
    private List<(string Date, long Total)> _days = [];
    private Func<string, TooltipDetail?> _details = _ => null;
    private string? _app;

    public Route Back { get; } = appKey is null ? new(PageKind.Overview) : new(PageKind.App, appKey);

    public void Load()
    {
        var q = ctx.State.Current!;
        _days = q.HeatmapDays();
        if (appKey is null)
        {
            _details = OverviewPage.TopDetails(q.TopApps());
            return;
        }
        var app = q.AppDetailFor(appKey, Core.Query.Scope.All);
        _app = app?.Name ?? appKey;
        _details = AppDetailPage.HeatDetails(app, _days);
        _days = AppDetailPage.HeatDays(app, _days);
    }

    public void Placeholder()
    {
        _days = Views.Placeholder.Heat(ctx.State.Phone is { } phone ? phone.FirstDay : ctx.State.Sync?.FirstDate);
        _app = appKey is null ? null : "VS Code";
    }

    public UIElement Build()
    {
        var page = new StackPanel();
        var back = Ui.Link(_app is null ? "← Overview" : $"← {_app}", () => ctx.Navigate(Back));
        back.Margin = new Thickness(0, 0, 0, 10);
        page.Children.Add(Parts.PageHead("Activity", null, before: back));

        // Back to the earliest day held, never a date fixed in code (Onyx's Expanded).
        var blocks = Heatmap.Expanded(_days);
        var key = OverviewPage.HeatKey(blocks);
        var body = new StackPanel();
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var head = new Grid { Margin = new Thickness(7, i == 0 ? 0 : 22, 7, 4) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Ui.Text(Heatmap.BlockLabel(block), TextStyle.Small, 600));
            var total = Ui.Text(Format.Duration(block.Total), TextStyle.Small, 500, OnyxTheme.TextDimBrush, numeric: true);
            Grid.SetColumn(total, 1);
            head.Children.Add(total);
            body.Children.Add(head);
            body.Children.Add(new HeatmapView(block, key, Format.DayLong, details: _details));
        }
        var first = _days.Min(d => d.Date);
        var span = first is null ? "" : $" since {Format.DayShort(first)} {first[..4]}";
        body.Children.Add(HeatmapView.Legend(key, OverviewPage.HeatSummary(blocks.Sum(b => b.Total), blocks.Sum(b => b.ActiveDays), span)));
        page.Children.Add(Ui.Panel(_app ?? ctx.State.DeviceLabel,
            _app is null ? OverviewPage.ActivityNote(ctx.State.Phone?.ScreenEvents) : AppDetailPage.HeatNote(_app),
            null, body));
        return page;
    }
}
