using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core;
using ScreenTime.Core.Collect;
using ScreenTime.Core.Query;
using ScreenTime.Core.Sample;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ScreenTime.App.Views;

/// <summary>
/// Sync Status: is the sampler recording right now, and is what it records
/// reaching the database? The first question matters more here than on any
/// sibling: nothing backfills foreground time, so a minute the sampler is
/// down is lost for good.
/// </summary>
/// <remarks>
/// "Running" is read from the sampler's HEARTBEAT, never from the task state:
/// the heartbeat is what proves samples are being taken.
/// </remarks>
public sealed class SyncPage(PageContext ctx) : IPage
{
    private const int PageSize = Pages.PageSize;
    private SyncData? _data;
    private SamplerStatus _sampler = SamplerStatus.Dead;
    private TaskInfo? _task;
    private string? _currentApp;
    private int _page = 1;

    public void Placeholder()
    {
        _data = Views.Placeholder.Sync();
        _sampler = Views.Placeholder.Sampler();
        _task = Views.Placeholder.Task();
        _currentApp = "VS Code";
    }

    public void Load()
    {
        var q = ctx.State.Queries!;
        var first = q.Sync(PageSize, 0);
        var pages = Math.Max(1, (int)Math.Ceiling(first.TotalRuns / (double)PageSize));
        _page = Math.Clamp(_page, 1, pages);
        _data = _page == 1 ? first : q.Sync(PageSize, (_page - 1) * PageSize);
        _sampler = SamplerStatus.Read(AppPaths.SamplerDir);
        _currentApp = _sampler.InFlight is { Kind: "app" } f ? q.DisplayName(f.App) : null;
        try
        {
            _task = ScheduledTasks.Query(ScheduledTasks.SamplerTask);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            _task = null;
        }
    }

    public UIElement Build()
    {
        var data = _data!;
        var page = new StackPanel();
        page.Children.Add(Parts.PageHead("Sync Status", null));

        var missing = _task is { Exists: false };
        var broken = data.ConsecutiveFailures >= 2;
        if (missing)
        {
            page.Children.Add(Parts.Alert("The sampler's task is not registered",
                "Nothing is being recorded. The task lives in the Windows task store, which a reset wipes; installing registers it again.",
                "Run `scripts\\Install.ps1` from the source folder, or reinstall Screen Time. It needs no administrator approval."));
        }
        else if (!_sampler.Alive)
        {
            var start = Ui.Button("Start the sampler", primary: true, padding: new Thickness(16, 7, 16, 7));
            start.Margin = new Thickness(0, 12, 0, 0);
            start.Click += async (_, _) =>
            {
                start.IsEnabled = false;
                try { await Task.Run(() => ScheduledTasks.Run(ScheduledTasks.SamplerTask)); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
                {
                    await Shell.ShowMessage(ctx.Window, "Could not start the sampler", ex.Message);
                }
                await Task.Delay(3000);
                ctx.Redraw();
            };
            var alert = Parts.Alert("The sampler is not running",
                $"No heartbeat {(_sampler.Updated is { } u ? "since " + Format.DateTimeLocal(u) : "yet")}. It records only while it runs and nothing backfills, so time passing now is time lost.",
                $"It starts at every sign-in. Its log is in `{AppPaths.LogsDir}`.");
            ((StackPanel)alert.Child).Children.Add(start);
            page.Children.Add(alert);
        }
        else if (broken)
        {
            page.Children.Add(Parts.Alert("Saving is failing",
                $"The last {data.ConsecutiveFailures} ingests failed. The sampler keeps its spans on disk until one succeeds, so nothing is lost yet.",
                $"Check the log in `{AppPaths.LogsDir}`, then use Sync now to try again."));
        }

        var cards = Parts.Grid(300, SamplerCard(), SavedCard(data), StoredCard(data));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);

        page.Children.Add(RunsPanel(data));
        page.Children.Add(TaskPanel());
        return page;
    }

    private Border SamplerCard()
    {
        var value = Ui.Text(_sampler.Alive ? "Running" : "Not running", TextStyle.Stat, 650, _sampler.Alive ? OnyxTheme.SuccessBrush : OnyxTheme.DangerBrush, -0.035);
        string sub;
        if (_sampler.Alive && _sampler.InFlight is { } f)
            sub = $"Last tick {_sampler.StaleSeconds}s ago. Currently {(_currentApp is not null ? "in " + _currentApp : f.Kind)} for {Format.Duration(f.Ms)} - written when the foreground changes, so it is not in the totals yet.";
        else sub = _sampler.Updated is { } u ? $"Last heartbeat {Format.DateTimeLocal(u)}" : "No heartbeat has ever been written.";
        return Parts.FigureCard("Sampler", value, sub);
    }

    private static Border SavedCard(SyncData data)
    {
        var hours = data.HoursSinceSuccess;
        var stale = hours > 1;
        var backup = data.Runs.FirstOrDefault(r => r.BackupStatus is not null)?.BackupStatus;
        var value = Ui.Text(hours is { } h ? Format.Relative(h) : "never", TextStyle.Stat, 650, stale ? OnyxTheme.DangerBrush : OnyxTheme.AccentBrightBrush, -0.035);
        var sub = (data.LastSuccess is { } ls ? $"Every 15 minutes while the sampler runs. Last at {Format.DateTimeLocal(ls.StartedAt)}." : "No successful save recorded.")
            + (backup is null ? "" : $" Backup: {(backup == "ok" ? "OK" : backup)}.");
        return Parts.FigureCard("Last saved", value, sub, 60);
    }

    private static Border StoredCard(SyncData data)
    {
        var stack = new StackPanel { Spacing = 7 };
        stack.Children.Add(Parts.StatLabel("Stored"));
        void Row(string label, string value)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Ui.Text(label, TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            var v = Ui.Text(value, TextStyle.Small, 500, numeric: true);
            Grid.SetColumn(v, 1);
            row.Children.Add(v);
            stack.Children.Add(row);
        }
        Row("Days with data", Format.Count(data.DaysWithData));
        Row("Active", Format.Duration(data.Stored.Active));
        Row("Locked", Format.Duration(data.Stored.Locked));
        Row("Unattributed", Format.Duration(data.Stored.Unknown));
        Row("Asleep / not recording", Format.Duration(data.Stored.Gap));
        Row("Recorded", data.FirstDate is null ? "—" : $"{Format.DayShort(data.FirstDate)} – {Format.DayShort(data.LatestDate!)}");
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, 120);
        return card;
    }

    private Border RunsPanel(SyncData data)
    {
        UIElement? aside = null;

        var table = new DataTable([
            new("Started"), new("Status", Left: true), new("Spans"), new("New"), new("Already saved", Optional: true), new("Took", Optional: true), new("Backup", Left: true),
        ]) { RowPadding = 11 };
        foreach (var r in data.Runs)
        {
            var status = Ui.Badge(r.Status, r.Status == "success" ? Ui.BadgeKind.Ok : r.Status == "failed" ? Ui.BadgeKind.Bad : Ui.BadgeKind.Plain);
            table.AddRow([
                Parts.MonoCell(Format.DateTimeLocal(r.StartedAt), OnyxTheme.TextBrush),
                status,
                DataTable.Cell(Format.Count(r.RowsRead)),
                r.RowsInserted > 0 ? DataTable.Cell($"+{Format.Count(r.RowsInserted)}", OnyxTheme.AccentBrightBrush, 600) : DataTable.Cell("0", OnyxTheme.TextFaintBrush),
                DataTable.Cell(Format.Count(r.RowsSkipped), OnyxTheme.TextFaintBrush),
                DataTable.Cell(Format.Elapsed(r.DurationMs), OnyxTheme.TextDimBrush),
                DataTable.Cell(r.BackupStatus ?? "—", r.BackupStatus == "ok" ? OnyxTheme.SuccessBrush : OnyxTheme.TextDimBrush),
            ]);
        }

        var body = new StackPanel();
        body.Children.Add(table.Build());

        // Onyx's pager, newest first: the range sentence, Newest / Newer / Older / Oldest, a jump box.
        if (data.TotalRuns > PageSize)
        {
            var pager = new Pager(_page, (int)data.TotalRuns, "runs", PageOrder.Time, PageSize) { Margin = new Thickness(0, 18, 0, 0) };
            pager.PageChanged += n =>
            {
                _page = n;
                ctx.Redraw();
            };
            body.Children.Add(pager);
        }

        var errors = data.Runs.Where(r => r.Error is not null).Take(5).ToList();
        if (errors.Count > 0)
        {
            var box = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Spacing = 6 };
            var head = Parts.StatLabel("Recent errors");
            head.Margin = new Thickness(0, 0, 0, 4);
            box.Children.Add(head);
            foreach (var r in errors)
            {
                var line = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
                line.FontFamily = OnyxFonts.Mono;
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Format.DateTimeLocal(r.StartedAt), Foreground = OnyxTheme.TextDimBrush });
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " — " + r.Error });
                box.Children.Add(new Border { Background = OnyxTheme.DangerDimBrush, CornerRadius = new CornerRadius(Ui.RadiusSmall), Padding = new Thickness(13, 10, 13, 10), Child = line });
            }
            body.Children.Add(box);
        }

        return Ui.Panel("Run history",
            "Newest first. Each run folds the sampler's spans into the database; one that adds nothing is normal - the spans were already saved, which is the dedup working.",
            aside, body);
    }

    /// <summary>The one scheduled task, as Windows reports it.</summary>
    private Border TaskPanel()
    {
        var table = new DataTable([new("Task"), new("Runs as", Left: true, Optional: true), new("Started"), new("State"), new("Last result")]) { RowPadding = 11 };
        if (_task is not { Exists: true })
        {
            table.AddRow([DataTable.Cell(ScheduledTasks.SamplerTask, numeric: false), DataTable.Cell("you, not elevated", OnyxTheme.TextDimBrush, numeric: false), DataTable.Cell("not registered", OnyxTheme.DangerBrush), null, null]);
        }
        else
        {
            var t = _task;
            table.AddRow([
                DataTable.Cell(ScheduledTasks.SamplerTask, numeric: false),
                DataTable.Cell("you, not elevated", OnyxTheme.TextDimBrush, numeric: false),
                DataTable.Cell(t.LastRunUtc is { } at ? Format.DateTimeLocal(Core.Data.Time.Iso(at)) : "—", OnyxTheme.TextDimBrush),
                DataTable.Cell(t.Running ? "running" : "not running", t.Running ? OnyxTheme.SuccessBrush : OnyxTheme.DangerBrush),
                // 0x41301 is "currently running", the normal answer for a task that never finishes.
                DataTable.Cell(t.LastResult is 0 or 0x41301 ? "OK" : $"0x{t.LastResult:X}", t.LastResult is 0 or 0x41301 ? OnyxTheme.SuccessBrush : OnyxTheme.DangerBrush),
            ]);
        }
        return Ui.Panel("Scheduled task",
            "Starts the sampler at every sign-in and keeps it running, with no time limit. It needs no elevation: reading which window is in front is something any program may do.",
            null, table.Build());
    }
}
