using ScreenTime.App.Theme;
using ScreenTime.Core.Query;
using ScreenTime.Core.View;

namespace ScreenTime.App.Charting;

/// <summary>
/// A chart's values in one unit: hours, or minutes when the tallest is under
/// an hour, or opens. Onyx's tick arithmetic (<see cref="ChartScale.NiceTicks"/>)
/// is decimal, so milliseconds handed to it raw would tick at 2,500,000.
/// </summary>
public sealed record ChartUnit(double Divisor, string Suffix, Measure Measure)
{
    /// <remarks>
    /// Under ten hours the values go in as minutes: Onyx's ticks (Recharts'
    /// algorithm) on 3.8 hours step 0.95h, on 228 minutes step a round hour.
    /// </remarks>
    public static ChartUnit For(double max, Measure measure) =>
        measure == Measure.Count ? new(1, "", measure)
        : max >= 10 * 3_600_000 ? new(3_600_000, "h", measure)
        : new(60_000, "m", measure);

    /// <summary>A stored value (milliseconds, or opens) in this unit, to hand a chart.</summary>
    public double Of(double value) => value / Divisor;

    /// <summary>A charted value back to its full figure: "2h 14m", "12 opens".</summary>
    public string Full(double value) => Axis.Value((long)Math.Round(value * Divisor), Measure);

    /// <summary>An axis tick: "2h", "2h30", "50m", "40".</summary>
    public string Tick(double value) => Measure == Measure.Count
        ? value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
        : Axis.TimeTick((long)Math.Round(value * Divisor));
}

/// <summary>Screen Time's data in the shapes Onyx's charts take.</summary>
public static class AppCharts
{
    /// <summary>
    /// A "by day" stack as Onyx's <see cref="StackedChart"/> takes it. The
    /// query already ranks the range's top eight and folds the rest into
    /// "Other", so its bands map one for one rather than through
    /// <see cref="Charts.StackDays"/>, and a recorded quiet day stays recorded.
    /// </summary>
    public static StackedChart Stack(StackData data, Measure measure, IReadOnlyDictionary<string, string> colors, double height = 340)
    {
        var unit = ChartUnit.For(data.Points.Count == 0 ? 0 : data.Points.Max(p => (double)p.Values.Sum()), measure);
        var series = data.Series.Select((band, i) =>
        {
            var other = band.Id is null;
            return new StackSeries(other ? "others" : $"s{i}", other ? Charts.OthersId : band.Id!, data.Names[i],
                other ? null : AppTheme.Hex(AppTheme.App(colors, data.Names[i])), unit.Of(band.Total), other, 1);
        }).ToList();
        var days = data.Points.Select(p =>
        {
            var values = series.Select((s, i) => (s.Key, Value: unit.Of(p.Values[i]))).ToDictionary(x => x.Key, x => x.Value);
            return new StackDay(p.Date, p.Recorded, values.Values.Sum(), values);
        }).ToList();
        return new StackedChart(series, days, unit.Full, Format.DayLong, formatTick: unit.Tick, formatAxisDay: Format.DayShort, height: height);
    }

    /// <summary>Hour of day: Onyx's column chart, every hour labelled.</summary>
    public static ColumnChart Hourly(IReadOnlyList<HourPoint> hours, Measure measure, double height = 260)
    {
        var unit = ChartUnit.For(hours.Count == 0 ? 0 : hours.Max(h => h.Value), measure);
        return new ColumnChart(
            [.. hours.Select(h => new Column(h.Hour.ToString("00"), unit.Of(h.Value), $"{Format.HourOfDay(h.Hour)} to {Format.HourOfDay((h.Hour + 1) % 24)}"))],
            unit.Full, unit.Tick, height);
    }

    /// <summary>An app's days: a column for every day it had time.</summary>
    public static ColumnChart Daily(IReadOnlyList<DailyPoint> days, Measure measure, double height = 300)
    {
        var unit = ChartUnit.For(days.Count == 0 ? 0 : days.Max(d => d.Ms ?? 0), measure);
        return new ColumnChart(
            [.. days.Select(d => new Column(Format.DayShort(d.Date), unit.Of(d.Ms ?? 0), Format.DayLong(d.Date)))],
            unit.Full, unit.Tick, height, everyLabel: false);
    }

    /// <summary>A daily series as Onyx's days, in one unit.</summary>
    public static (List<DayPoint> Days, ChartUnit Unit) DayPoints(IEnumerable<DailyPoint> daily, Measure measure = Measure.Time)
    {
        var list = daily.ToList();
        var unit = ChartUnit.For(list.Count == 0 ? 0 : list.Max(d => d.Ms ?? 0), measure);
        return ([.. list.Select(d => new DayPoint(d.Date, d.Ms is { } v ? unit.Of(v) : null))], unit);
    }
}
