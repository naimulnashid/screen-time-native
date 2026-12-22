using ScreenTime.App.Controls;
using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ScreenTime.App.Views;

/// <summary>
/// A phone's Sync Status, the web dashboard's: how far back the phone's own
/// events reach, when its last upload landed, what is stored, and every
/// upload. The phone syncs on its own schedule; this PC only receives.
/// </summary>
/// <remarks>
/// The reach is the number the phone half rests on: Android keeps about ten
/// days of events, so an upload must land well inside that or history is
/// lost for good. It is measured from when the PHONE looked, so a silent
/// phone's figure does not creep up.
/// </remarks>
public sealed class PhoneSyncPage(PageContext ctx) : IPage
{
    private const int PageSize = Pages.PageSize;
    private PhoneSyncData? _data;
    private int _page = 1;

    public void Placeholder() => _data = Views.Placeholder.PhoneSync();

    public void Load()
    {
        var q = ctx.State.PhoneQueries!;
        var first = q.Sync(PageSize, 0);
        var pages = Math.Max(1, (int)Math.Ceiling(first.TotalRuns / (double)PageSize));
        _page = Math.Clamp(_page, 1, pages);
        _data = _page == 1 ? first : q.Sync(PageSize, (_page - 1) * PageSize);
    }

    public UIElement Build()
    {
        var data = _data!;
        var device = ctx.State.Phone;
        var page = new StackPanel();
        page.Children.Add(Parts.PageHead("Sync Status", "The phone uploads on its own schedule, through the cloud inbox; this PC empties it every 15 minutes."));

        // A phone still posting to the web dashboard's LAN address never reaches
        // this app: its newest upload says which way it came.
        if (data.Runs.FirstOrDefault(r => r.Status == "success") is { Source: "android-events" })
            page.Children.Add(Parts.Alert("This phone posts straight to the web dashboard",
                "Its uploads go to the web dashboard's address on this network, not to the cloud inbox, so this app receives nothing new from it.",
                "On the phone, open Screen Time Reporter and use Set up cloud inbox once, while the web dashboard is running."));

        var cards = Parts.Grid(300, ReachCard(data), LastCard(data), StoredCard(data, device));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);
        page.Children.Add(RunsPanel(data));
        return page;
    }

    private static Border ReachCard(PhoneSyncData data)
    {
        var value = Ui.Text(data.ReachHours is { } h ? $"{Math.Round(h):0} hours" : "unknown", TextStyle.Stat, 650, OnyxTheme.AccentBrightBrush, -0.035);
        return Parts.FigureCard("How far back Android remembers",
            value, "Measured on the phone at its last sync. Older events are gone from the phone, so it must sync well inside this; if the figure falls, sync more often.");
    }

    private static Border LastCard(PhoneSyncData data)
    {
        // The phone warns itself 48 hours before its reach runs out; this
        // page says so a day earlier than that, while there is still slack.
        var stale = data.HoursSinceSuccess is { } h && data.ReachHours is { } reach && h > Math.Max(24, reach - 72);
        var value = Ui.Text(data.HoursSinceSuccess is { } hours ? Format.Relative(hours) : "never", TextStyle.Stat, 650, stale ? OnyxTheme.DangerBrush : OnyxTheme.AccentBrightBrush, -0.035);
        var sub = data.LastSuccess is { } ls
            ? $"Sent {Format.DateTimeLocal(ls.StartedAt)}{(ls.Source == "android-inbox" && ls.FinishedAt is { } f ? $", landed {Format.DateTimeLocal(f)}" : "")}."
            : "No upload has landed yet.";
        return Parts.FigureCard("Last upload", value, sub, 60);
    }

    private static Border StoredCard(PhoneSyncData data, PhoneDevice? device)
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
        if (device is not null) Row("Android", $"{device.Release} (API {device.Sdk})");
        Row("Days with data", Format.Count(data.DaysWithData));
        if (device?.ScreenEvents ?? true)
        {
            Row("Screen on", Format.Duration(data.ScreenOn));
            Row("Unlocked", Format.Duration(data.Unlocked));
        }
        else
        {
            // "Not recorded" rather than 0s, which would read as a phone never used.
            Row("Screen on", "not recorded below Android 9");
            Row("Unlocked", "not recorded below Android 9");
        }
        Row("In an app", Format.Duration(data.InApps));
        Row("Apps seen", Format.Count(data.AppCount));
        Row("Recorded", data.FirstDate is null ? "—" : $"{Format.DayShort(data.FirstDate)} – {Format.DayShort(data.LatestDate!)}");
        if (data.ProvisionalShare > 0.5)
        {
            var note = Parts.Note($"{Format.Percent(data.ProvisionalShare)} of stored screen-on is still provisional: the last sync caught the phone in use, and those spans grow on the next one.");
            note.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(note);
        }
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, 120);
        return card;
    }

    private Border RunsPanel(PhoneSyncData data)
    {
        UIElement? aside = null;

        var table = new DataTable([
            new("Sent"), new("Status", Left: true), new("Stored"), new("Rejected"), new("Took", Optional: true), new("Backup", Left: true),
        ]) { RowPadding = 11 };
        foreach (var r in data.Runs)
        {
            var sent = new StackPanel();
            sent.Children.Add(Parts.MonoCell(Format.DateTimeLocal(r.StartedAt), OnyxTheme.TextBrush));
            sent.Children.Add(Ui.Text(r.Source == "android-inbox"
                ? r.FinishedAt is { } f ? $"via inbox · landed {Format.DateTimeLocal(f)}" : "via inbox"
                : "straight to the web dashboard", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush));
            var status = Ui.Badge(r.Status, r.Status == "success" ? Ui.BadgeKind.Ok : r.Status == "failed" ? Ui.BadgeKind.Bad : Ui.BadgeKind.Plain);
            table.AddRow([
                sent,
                status,
                r.Stored > 0 ? DataTable.Cell(Format.Count(r.Stored), OnyxTheme.AccentBrightBrush, 600) : DataTable.Cell("0", OnyxTheme.TextFaintBrush),
                DataTable.Cell(Format.Count(r.Rejected), r.Rejected > 0 ? OnyxTheme.DangerBrush : OnyxTheme.TextFaintBrush),
                DataTable.Cell(Format.Elapsed(r.DurationMs), OnyxTheme.TextDimBrush),
                DataTable.Cell(r.BackupStatus ?? "—", r.BackupStatus == "ok" ? OnyxTheme.SuccessBrush : OnyxTheme.TextDimBrush),
            ]);
        }

        var body = new StackPanel();
        if (data.Runs.Count == 0) body.Children.Add(Parts.Note("No uploads recorded yet."));
        else body.Children.Add(table.Build());

        // Onyx's pager, newest first: the range sentence, Newest / Newer / Older / Oldest, a jump box.
        if (data.TotalRuns > PageSize)
        {
            var pager = new Pager(_page, (int)data.TotalRuns, "uploads", PageOrder.Time, PageSize) { Margin = new Thickness(0, 18, 0, 0) };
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
            "Newest first, this phone's uploads only. Sent is when the phone sent it; an upload through the inbox lands when this PC next empties it.",
            aside, body);
    }
}
