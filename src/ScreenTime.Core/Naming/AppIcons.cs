namespace ScreenTime.Core.Naming;

/// <summary>A logo file, and whether it needs a light plate behind it.</summary>
public sealed record AppIcon(string Path, bool Plate);

/// <summary>
/// App logos: files dropped into the data folder's <c>logos\</c>, matched to
/// display names by file name, ignoring case AND spaces - <c>VS Code.svg</c>
/// and <c>VSCode.png</c> both find "VS Code", as the web dashboard's
/// <c>logoKey()</c> matched them. An app with no file shows its colour swatch:
/// the normal case, not a gap.
/// </summary>
/// <remarks>
/// <see cref="Aliases"/> exists only for names that cannot match a file: a
/// shared mark, or a file named differently from the app. Which logos need a
/// light plate is measured, not guessed; none of the laptop's do today, so
/// <see cref="PlateStems"/> holds only marks known to be near-black.
/// </remarks>
public static class AppIcons
{
    public static readonly HashSet<string> Renderable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".svg", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".ico",
    };

    public static readonly HashSet<string> PlateStems = new(StringComparer.OrdinalIgnoreCase) { "x", "github", "asus", "ansys" };

    /// <summary>Display name to file stem.</summary>
    public static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Google Chrome"] = "Chrome",
        ["NVIDIA Control Panel"] = "nvidiacontrolpanel",
        ["Command Prompt"] = "Windows Terminal",
        ["Console Host"] = "Windows Terminal",
        ["MyASUS"] = "ASUS",
        ["ASUS Driver Check"] = "ASUS",
        ["ASUS Updater"] = "ASUS",
        ["Ansys Licensing Settings"] = "Ansys",
        ["DaVinci Resolve Welcome"] = "DaVinci Resolve",
        ["Gemini App Launcher"] = "Gemini",
        ["NVIDIA Overlay"] = "Nvidia App",
        ["PowerToys Image Resizer"] = "PowerToys",
        ["PowerToys Quick Access"] = "PowerToys",
        ["ParaView Python"] = "ParaView",
        ["Android Emulator Launcher"] = "Android Emulator",
        [".NET Desktop Runtime Setup"] = "dotnet",
        [".NET Hosting Bundle"] = "dotnet",
        ["Excel"] = "Office",
        ["Outlook (classic)"] = "Office",
        ["Microsoft Teams"] = "Teams",
        ["GitHub Copilot"] = "GitHub",
        ["GitHub Copilot Setup"] = "GitHub",
        ["WSL Settings"] = "WSL",
        ["Onyx Demo"] = "Onyx",
        ["Quick Look"] = "Insta360 Studio",
        ["App Installer"] = "Microsoft Store",
        ["Windows Security"] = "Windows Defender",
        ["Print Queue"] = "Print Spooler",
        // Windows components share its mark, as in Data Usage Native.
        ["COM Surrogate"] = "Windows",
        ["Credential Manager"] = "Windows",
        ["Desktop Window Manager"] = "Windows",
        ["Disk Cleanup"] = "Windows",
        ["Drive Optimizer"] = "Windows",
        ["Ease of Access"] = "Windows",
        ["File Picker"] = "Windows",
        ["Game Input Service"] = "Windows",
        ["Lock Screen"] = "Windows",
        ["Open With"] = "Windows",
        ["Performance Monitor"] = "Windows",
        ["Service Host"] = "Windows",
        ["Sign-in Screen"] = "Windows",
        ["System Properties"] = "Windows",
        ["Text Input"] = "Windows",
        ["Voice Access"] = "Windows",
        ["Web App Host"] = "Windows",
        ["Windows Error Reporting"] = "Windows",
        ["Windows Features"] = "Windows",
        ["Windows Host Process"] = "Windows",
        ["Windows Installer"] = "Windows",
        ["Work or School Account"] = "Windows",
    };

    /// <summary>
    /// Names before 0.12.0 that a logo file or a <c>colours.json</c> entry may
    /// still carry, where <see cref="Key"/> cannot match them. Used only when
    /// nothing is filed under the name shown now.
    /// </summary>
    public static readonly Dictionary<string, string> Former = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Calculator"] = "Windows Calculator",
        ["Media Player"] = "Zune Music",
        ["Microsoft Photos"] = "Windows Photos",
        ["Microsoft Teams"] = "MSTeams",
        ["PowerToys Color Picker"] = "PowerToys.ColorPickerUI",
        ["System Information"] = "msinfo32",
        ["Windows Security"] = "Sec HealthUI",
        ["Windows Widgets"] = "Web Experience",
    };

    /// <summary>Lowercase, no spaces, dots, dashes or underscores: a logo survives a respelled name.</summary>
    public static string Key(string name) => new string(name.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '_')).ToArray()).ToLowerInvariant();

    /// <summary>Compares display names by <see cref="Key"/>.</summary>
    public static readonly IEqualityComparer<string> ByKey = EqualityComparer<string>.Create((a, b) => Key(a ?? "") == Key(b ?? ""), s => Key(s).GetHashCode());

    /// <summary>
    /// Every name that resolves to a logo, keyed by <see cref="Key"/>. File
    /// stems first, then aliases (an app's own file wins over a shared mark,
    /// or setting a logo would change nothing), then renames: a renamed app with no file of its own keeps its
    /// original's logo, and a file named for the new name still wins.
    /// </summary>
    public static Dictionary<string, AppIcon> Map(string? folder, IEnumerable<(string Name, string Base)>? renamed = null)
    {
        var map = new Dictionary<string, AppIcon>();
        if (folder is null || !Directory.Exists(folder)) return map;

        var byStem = new Dictionary<string, AppIcon>();
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!Renderable.Contains(System.IO.Path.GetExtension(file))) continue;
            var stem = System.IO.Path.GetFileNameWithoutExtension(file);
            // First wins, so an .svg sorted beside a .png of one name is stable.
            byStem.TryAdd(Key(stem), new AppIcon(file, PlateStems.Contains(stem)));
        }

        foreach (var (stem, icon) in byStem) map[stem] = icon;
        foreach (var (name, stem) in Aliases)
            if (byStem.TryGetValue(Key(stem), out var icon)) map.TryAdd(Key(name), icon);
        foreach (var (name, former) in Former)
            if (byStem.TryGetValue(Key(former), out var icon)) map.TryAdd(Key(name), icon);
        foreach (var (name, @base) in renamed ?? [])
        {
            if (OwnerOf(@base) is { } owner && map.TryGetValue(Key(owner), out var icon)) map.TryAdd(Key(@base), icon);
            if (Key(name) != Key(@base) && !map.ContainsKey(Key(name)) && map.TryGetValue(Key(@base), out var from))
                map[Key(name)] = from;
        }
        return map;
    }

    /// <summary>
    /// The app a helper belongs to, by name: "qBittorrent Setup" and "GlideX
    /// Service" wear their app's logo when they have none of their own.
    /// </summary>
    internal static string? OwnerOf(string name)
    {
        foreach (var part in new[] { " Setup", " Updater", " Uninstaller", " Service", " Host", " Tests" })
            if (name.Length > part.Length && name.EndsWith(part, StringComparison.Ordinal)) return name[..^part.Length];
        return null;
    }

    /// <summary>Whether a logo file is this app's own, under its name now or a <see cref="Former"/> one.</summary>
    public static bool IsNamedFor(string file, string displayName)
    {
        if (!Renderable.Contains(System.IO.Path.GetExtension(file))) return false;
        var stem = Key(System.IO.Path.GetFileNameWithoutExtension(file));
        return stem == Key(FileStemFor(displayName)) || (Former.TryGetValue(displayName, out var former) && stem == Key(former));
    }

    public static AppIcon? Find(IReadOnlyDictionary<string, AppIcon> map, string name) => map.GetValueOrDefault(Key(name));

    /// <summary>A file name for a logo set from the app: the display name, made safe.</summary>
    public static string FileStemFor(string displayName)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var chars = displayName.Select(c => invalid.Contains(c) ? ' ' : c).ToArray();
        return new string(chars).Trim().TrimEnd('.');
    }
}
