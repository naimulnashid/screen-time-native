using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ScreenTime.App.Theme;

/// <summary>
/// What the app adds to Onyx's theme (<see cref="OnyxTheme"/>): the device's
/// accent, the kinds of time on "Where the time went", and app colours held
/// inside a band each theme can show. Every other colour is Onyx's.
/// </summary>
/// <remarks>
/// <para><b>Each device is a scope with its own accent</b> (Onyx rulebook: ui,
/// "Foundations" 3): the PC is Onyx violet, a phone Onyx green, so which
/// device a page is about is plain at a glance; violet also tells Screen Time
/// from the blue Data Usage apps. Both are registry accents, so the heat ramp
/// and every accent role follow without a colour written here.</para>
/// <para><b>Kinds of time are shades</b> (rulebook: components, "Charts",
/// colour): locked is the accent mixed a third into the card, so it reads as
/// "in use, nobody at it"; unattributed and asleep are the dim text colour
/// mixed into the card, asleep the quieter. Absence must read as absence.</para>
/// </remarks>
public static class AppTheme
{
    /// <summary>Whether a phone's accent is applied.</summary>
    public static bool IsPhone { get; private set; }

    /// <summary>Where the time went: locked, unattributed, asleep. Retinted with the theme.</summary>
    public static readonly SolidColorBrush LockedBrush = new();
    public static readonly SolidColorBrush UnknownBrush = new();
    public static readonly SolidColorBrush AsleepBrush = new();

    /// <summary>The plate behind near-black logos on black (Onyx <c>plate</c>); transparent in light.</summary>
    public static readonly SolidColorBrush PlateBrush = new();

    static AppTheme()
    {
        OnyxTheme.Changed += Paint;
        Paint();
    }

    /// <summary>Sets the theme and the device's accent together. UI thread only.</summary>
    public static void Apply(bool light, bool phone)
    {
        IsPhone = phone;
        var accent = phone ? OnyxAccent.Green : OnyxAccent.Violet;
        // Onyx ships one heat ramp, in blue; any other accent brings its own
        // six steps through Onyx's scope accent (rulebook: tokens, "Colour roles").
        if (accent == OnyxAccent.Blue) OnyxTheme.Apply(light, accent);
        else OnyxTheme.Apply(light, ScopeOf(accent));
        Paint();
    }

    private static readonly Dictionary<OnyxAccent, OnyxScopeAccent> Scopes = [];

    private static OnyxScopeAccent ScopeOf(OnyxAccent accent)
    {
        if (!Scopes.TryGetValue(accent, out var scope))
            Scopes[accent] = scope = new OnyxScopeAccent(ScopeColors(accent, dark: true), ScopeColors(accent, dark: false));
        return scope;
    }

    /// <summary>
    /// A registry accent's six roles, and a heat ramp in its hue built the way
    /// Onyx's blue one is, from Onyx's own tokens only: from <c>hm-0</c> toward
    /// the accent in three steps, the accent itself, then a step past it
    /// toward the text colour (brighter on dark, deeper on light), so more is
    /// always more ink.
    /// </summary>
    private static OnyxScopeColors ScopeColors(OnyxAccent accent, bool dark)
    {
        var p = OnyxPalette.For(dark, accent);
        Color C(System.Drawing.Color c) => OnyxTheme.From(c);
        var a = C(p.Accent);
        var floor = dark ? C(p.Hm0) : C(p.Surface);
        Color[] heat =
        [
            C(p.Hm0),
            OnyxTheme.Mix(floor, a, dark ? 0.3 : 0.25),
            OnyxTheme.Mix(floor, a, dark ? 0.5 : 0.5),
            OnyxTheme.Mix(floor, a, dark ? 0.75 : 0.75),
            a,
            OnyxTheme.Mix(a, C(p.Text), dark ? 0.35 : 0.3),
        ];
        return new OnyxScopeColors(a, C(p.AccentBright), C(p.AccentFill), C(p.OnAccent), C(p.AccentDim), C(p.AccentGlow), heat);
    }

    /// <summary>A device's accent and its bright step on the current theme, for the sidebar's rows.</summary>
    public static (Color Accent, Color Bright) AccentOf(bool phone)
    {
        var p = OnyxPalette.For(!OnyxTheme.IsLight, phone ? OnyxAccent.Green : OnyxAccent.Violet);
        return (OnyxTheme.From(p.Accent), OnyxTheme.From(p.AccentBright));
    }

    private static void Paint()
    {
        var surface = OnyxTheme.SurfaceColor;
        var dim = OnyxTheme.TextDimBrush.Color;
        var light = OnyxTheme.IsLight;
        LockedBrush.Color = OnyxTheme.Mix(surface, OnyxTheme.AccentColor, light ? 0.38 : 0.34);
        UnknownBrush.Color = OnyxTheme.Mix(surface, dim, light ? 0.45 : 0.55);
        AsleepBrush.Color = OnyxTheme.Mix(surface, dim, light ? 0.22 : 0.28);
        PlateBrush.Color = OnyxTheme.From(OnyxPalette.For(!light, OnyxTheme.Accent).Plate);
    }

    /// <summary>"#rrggbb", for a chart that takes a thing's own colour as hex.</summary>
    public static string Hex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    /// <summary>An app's colour as PAINTED on the current theme: see <see cref="Ink(string)"/>.</summary>
    public static Color App(IReadOnlyDictionary<string, string> map, string name) =>
        Ink(Core.Naming.AppColors.Of(map, name));

    /// <summary>An app's colour for TEXT, which needs a darker band on white than a fill does.</summary>
    public static Color AppText(IReadOnlyDictionary<string, string> map, string name) =>
        InkText(Core.Naming.AppColors.Of(map, name));

    /// <summary>
    /// A stored colour as painted: its CIE L* held inside the theme's band,
    /// its hue kept. Brand colours were chosen against black, and seven are
    /// near-white (Ollama, Cursor, OpenCode, X, Threads, OBS, GitHub) - white
    /// bars on a white card. A user's colour can fail the other way, black on
    /// black. Fills: light at most L* 74, dark at least 38.
    /// </summary>
    public static Color Ink(string hex) => OnyxTheme.IsLight ? Clamp(hex, 0, 74) : Clamp(hex, 38, 100);

    /// <summary>The same for text in a stored colour: light at most L* 50, dark at least 55.</summary>
    public static Color InkText(string hex) => OnyxTheme.IsLight ? Clamp(hex, 0, 50) : Clamp(hex, 55, 100);

    public static Color HexOrOther(string hex) =>
        OnyxTheme.Parse(Core.Naming.AppColors.TryParse(hex, out _) ? hex : Core.Naming.AppColors.Other) ?? OnyxTheme.SeriesOtherColor;

    private static Color Clamp(string hex, double min, double max)
    {
        // An unreadable stored colour paints as Onyx's remainder grey.
        var other = OnyxTheme.SeriesOtherColor;
        if (!Core.Naming.AppColors.TryParse(hex, out var rgb)) rgb = (other.R, other.G, other.B);
        var l = Core.Naming.AppColors.Lightness(rgb);
        if (l >= min && l <= max) return Color.FromArgb(255, (byte)rgb.R, (byte)rgb.G, (byte)rgb.B);
        // Blend toward black (too light) or white (too dark) by the least that
        // lands inside the band: a bisection on the blend fraction.
        var toward = l > max ? 0 : 255;
        var target = l > max ? max : min;
        double lo = 0, hi = 1;
        (int R, int G, int B) Blend(double t) => (
            (int)Math.Round(rgb.R + (toward - rgb.R) * t),
            (int)Math.Round(rgb.G + (toward - rgb.G) * t),
            (int)Math.Round(rgb.B + (toward - rgb.B) * t));
        for (var i = 0; i < 18; i++)
        {
            var mid = (lo + hi) / 2;
            var lm = Core.Naming.AppColors.Lightness(Blend(mid));
            if (toward == 0 ? lm > target : lm < target) lo = mid; else hi = mid;
        }
        var c = Blend(hi);
        return Color.FromArgb(255, (byte)c.R, (byte)c.G, (byte)c.B);
    }
}
