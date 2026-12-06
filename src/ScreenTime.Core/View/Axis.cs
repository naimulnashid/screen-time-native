namespace ScreenTime.Core.View;

/// <summary>What a chart's value axis counts.</summary>
public enum Measure
{
    /// <summary>Milliseconds of foreground time.</summary>
    Time,

    /// <summary>A whole number: opens.</summary>
    Count,
}

/// <summary>
/// Axis and figure text for durations and counts. The ticks themselves are
/// Onyx's (<c>ChartScale.NiceTicks</c>); the app hands its charts values in
/// a unit that lands them on round hours or minutes (<c>ChartUnit</c>).
/// </summary>
public static class Axis
{
    private const long Minute = 60_000, Hour = 3_600_000;

    /// <summary>
    /// A tick label, exact rather than rounded: a 30-minute step must not print
    /// 1h30 as "2h", one tick below the real 2h with the same label.
    /// </summary>
    public static string TimeTick(long ms)
    {
        if (ms == 0) return "0";
        if (ms < Hour) return $"{Math.Round(ms / (double)Minute)}m";
        var h = ms / Hour;
        var m = (long)Math.Round(ms % Hour / (double)Minute);
        return m == 0 ? $"{h}h" : $"{h}h{m}";
    }

    /// <summary>A value as a tooltip or callout says it.</summary>
    public static string Value(long value, Measure measure) => measure == Measure.Time ? Format.Duration(value) : Format.Opens(value);
}
