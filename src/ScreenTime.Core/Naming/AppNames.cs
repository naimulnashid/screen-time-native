using System.Globalization;
using System.Text.RegularExpressions;

namespace ScreenTime.Core.Naming;

/// <summary>One stored identity, resolved: a stable key, what to show, and whether it is part of Windows.</summary>
public sealed record ResolvedApp(string Key, string Name, bool System);

/// <summary>
/// Turning what the sampler recorded into what a person calls the app. It
/// began as a port of the web dashboard's <c>resolveApp</c>; since 0.12.0 the
/// fallbacks are its own, and <see cref="CurrentKey"/> brings an older key
/// over to them.
/// </summary>
/// <remarks>
/// <para>Display names are resolved HERE, in code, and never stored, so these
/// rules can be corrected without re-ingesting a row.</para>
/// <list type="number">
/// <item><b>Versioned install paths split one app into many.</b> A packaged
/// app lives under <c>WindowsApps\Claude_1.40609.0.0_x64__pzs8sxrjxfjjc\</c>;
/// the key is the package family and publisher, which survive an update.</item>
/// <item><b>Generic basenames are keyed by their folder.</b> <c>setup.exe</c>
/// is a different program in every folder it appears in.</item>
/// <item><b>A display name is unique across keys</b>: the colour and logo are
/// looked up by name, so two keys sharing one would share both.</item>
/// <item><b>The fallback reads like a name</b>: no <c>.exe</c>, version,
/// platform or random folder, and a capital first (<see cref="Humanise"/>).</item>
/// <item><b>An installer is "X Setup", one per product.</b> Its file name
/// carries the version, so each update used to add an app. It is never folded
/// into X itself: installing a program is not using it.</item>
/// <item><b>A package family is not a display name.</b> <c>OpenAI.Codex</c>
/// ships <c>ChatGPT.exe</c>; names here were read from Windows, not guessed.</item>
/// </list>
/// </remarks>
public static partial class AppNames
{
    private sealed record Known(string Name, bool System = false, string? Key = null);

    /// <summary>Basenames, lowercase and without <c>.exe</c>. Checked BEFORE the packaged branch.</summary>
    private static readonly Dictionary<string, Known> KnownApps = new()
    {
        // Shell and desktop
        ["explorer"] = new("File Explorer", true),
        ["dwm"] = new("Desktop Window Manager", true),
        ["applicationframehost"] = new("Store App (unresolved)", true),
        ["searchhost"] = new("Windows Search", true),
        ["startmenuexperiencehost"] = new("Start Menu", true),
        // Three hosts draw the taskbar's flyouts, and which owns which moves
        // between Windows builds: one surface, one row.
        ["shellexperiencehost"] = new("Windows Shell", true, "exe:shellexperiencehost"),
        ["shellhost"] = new("Windows Shell", true, "exe:shellexperiencehost"),
        ["sihost"] = new("Windows Shell", true, "exe:shellexperiencehost"),
        ["textinputhost"] = new("Text Input", true),
        ["systemsettings"] = new("Windows Settings", true),
        ["taskmgr"] = new("Task Manager", true),
        ["lockapp"] = new("Lock Screen", true),
        ["logonui"] = new("Sign-in Screen", true),
        ["rundll32"] = new("Windows Host Process", true),
        ["pickerhost"] = new("File Picker", true),
        ["cleanmgr"] = new("Disk Cleanup", true),
        ["credentialuibroker"] = new("Credential Manager", true),
        ["dfrgui"] = new("Drive Optimizer", true),
        ["dllhost"] = new("COM Surrogate", true),
        ["easeofaccessdialog"] = new("Ease of Access", true),
        ["microsoft.aad.brokerplugin"] = new("Work or School Account", true),
        ["msiexec"] = new("Windows Installer", true),
        ["msinfo32"] = new("System Information", true),
        ["msrdc"] = new("Remote Desktop"),
        ["optionalfeatures"] = new("Windows Features", true),
        ["perfmon"] = new("Performance Monitor", true),
        ["printqueueactioncenter"] = new("Print Queue", true),
        ["svchost"] = new("Service Host", true),
        ["systempropertiesadvanced"] = new("System Properties", true),
        ["werfault"] = new("Windows Error Reporting", true),
        ["wslsettings"] = new("WSL Settings"),
        ["wwahost"] = new("Web App Host", true),
        ["mmc"] = new("Microsoft Management Console", true),
        ["gameinputsvc"] = new("Game Input Service", true),
        // The runtime other apps host their UI in: not Edge, and not chosen.
        ["msedgewebview2"] = new("Microsoft Edge WebView2", true),

        // Browsers
        ["msedge"] = new("Microsoft Edge"),
        ["chrome"] = new("Google Chrome"),
        ["brave"] = new("Brave"),
        ["firefox"] = new("Firefox"),

        // Editors and terminals
        ["code"] = new("VS Code"),
        ["devenv"] = new("Visual Studio"),
        ["windowsterminal"] = new("Windows Terminal"),
        ["powershell"] = new("Windows PowerShell"),
        // The Store's copy and the installed one are one app.
        ["pwsh"] = new("PowerShell 7", Key: "exe:pwsh"),
        ["cmd"] = new("Command Prompt", true),
        ["conhost"] = new("Console Host", true),

        // Everyday
        ["claude"] = new("Claude"),
        ["vlc"] = new("VLC"),
        ["qbittorrent"] = new("qBittorrent"),
        ["spotify"] = new("Spotify"),
        ["discord"] = new("Discord"),
        ["telegram"] = new("Telegram"),
        ["whatsapp"] = new("WhatsApp", Key: "appx:5319275a.whatsappdesktop_cv1g1gvanyjgm"),
        ["whatsapp.root"] = new("WhatsApp", Key: "appx:5319275a.whatsappdesktop_cv1g1gvanyjgm"),
        ["perplexity"] = new("Perplexity", Key: "exe:perplexity"),
        ["perplexity ai"] = new("Perplexity", Key: "exe:perplexity"),
        // One app, two exes: sharing a KEY merges them, sharing only a name would not.
        ["7zg"] = new("7-Zip", Key: "exe:7-zip"),
        ["7zfm"] = new("7-Zip", Key: "exe:7-zip"),
        ["notepad"] = new("Notepad"),
        ["mspaint"] = new("Paint"),
        ["winword"] = new("Word"),
        ["excel"] = new("Excel"),
        ["powerpnt"] = new("PowerPoint"),
        ["outlook"] = new("Outlook (classic)"),

        // Store apps, keyed by the exe inside the package.
        ["chatgpt"] = new("ChatGPT"),
        ["armourycrate"] = new("Armoury Crate"),
        ["winstore.app"] = new("Microsoft Store"),
        ["snippingtool"] = new("Snipping Tool"),
        ["windowscamera"] = new("Windows Camera"),
        ["photos"] = new("Microsoft Photos"),

        // Desktop apps whose exe name is not their name (their FileDescription).
        ["googledrivefs"] = new("Google Drive"),
        ["aiusage"] = new("AI Usage"),
        ["ascheckasci"] = new("ASUS Driver Check"),
        ["asusupdater"] = new("ASUS Updater"),
        ["bcuninstaller"] = new("BCUninstaller"),
        ["emulator"] = new("Android Emulator Launcher"),
        ["github"] = new("GitHub Copilot"),
        ["hwinfo64"] = new("HWiNFO64"),
        ["instcore"] = new("Ansys Setup"),
        ["java"] = new("Java", Key: "exe:java"),
        ["javaw"] = new("Java", Key: "exe:java"),
        ["licensingsettingsutilitywindows"] = new("Ansys Licensing Settings"),
        ["lightcraft"] = new("LightCraft"),
        ["localsend_app"] = new("LocalSend"),
        ["nandwatch"] = new("NAND Watch"),
        ["obs64"] = new("OBS Studio"),
        ["ollama app"] = new("Ollama"),
        ["paraview"] = new("ParaView"),
        ["pvpython"] = new("ParaView Python"),
        ["python"] = new("Python", Key: "exe:python"),
        ["pythonw"] = new("Python", Key: "exe:python"),
        ["soffice.bin"] = new("LibreOffice"),
        ["windowsserverhostingbundle"] = new(".NET Hosting Bundle"),
        ["wixstdba"] = new("WiX Setup"),
        ["zcode"] = new("ZCode"),
        ["studio64"] = new("Android Studio"),
        ["resolve"] = new("DaVinci Resolve"),
        ["powertoys.settings"] = new("PowerToys Settings"),
        ["powertoys.colorpickerui"] = new("PowerToys Color Picker"),
        // The container is recorded as a bare name (its path is refused
        // unelevated), so it is pointed at the Control Panel's package key.
        ["nvcplui"] = new("NVIDIA Control Panel", Key: "appx:nvidiacorp.nvidiacontrolpanel_56jybvy8sckqj"),
        ["nvdisplay.container"] = new("NVIDIA Control Panel", Key: "appx:nvidiacorp.nvidiacontrolpanel_56jybvy8sckqj"),
        ["qemu-system-x86_64"] = new("Android Emulator"),
    };

    /// <summary>Store packages whose family is not their name, by the family without its publisher.</summary>
    private static readonly Dictionary<string, string> Packages = new()
    {
        ["asuspcassistant"] = "MyASUS",
        ["desktopappinstaller"] = "App Installer",
        ["glidex"] = "GlideX",
        ["msteams"] = "Microsoft Teams",
        ["outlookforwindows"] = "Outlook",
        ["sechealthui"] = "Windows Security",
        ["webexperience"] = "Windows Widgets",
        ["windowscalculator"] = "Calculator",
        ["windowsfeedbackhub"] = "Feedback Hub",
        ["zunemusic"] = "Media Player",
    };

    /// <summary>
    /// What an installer or a folder calls a product, by <see cref="Letters"/>,
    /// where that is not the product's name. A product listed here or in
    /// <see cref="KnownApps"/> is one that gets installed, so its download is
    /// "X Setup" even when the file name never says setup.
    /// </summary>
    private static readonly Dictionary<string, string> Products = new()
    {
        ["davinciresolve"] = "DaVinci Resolve",
        ["dsh"] = "DSH",
        ["glidexservice"] = "GlideX Service",
        ["handbrake"] = "HandBrake",
        ["hwi64"] = "HWiNFO64",
        ["kimi"] = "Kimi",
        ["microsoftvisualstudio"] = "Visual Studio",
        ["obsstudio"] = "OBS Studio",
        ["opencodedesktop"] = "OpenCode",
        ["windowsdesktopruntime"] = ".NET Desktop Runtime",
        ["antigravity"] = "Antigravity",
    };

    /// <summary>Brands written as one word, which the word breaks would split.</summary>
    private static readonly (string Split, string Name)[] Brands =
    [
        ("Any Desk", "AnyDesk"), ("Da Vinci", "DaVinci"), ("Deep Seek", "DeepSeek"), ("Git Hub", "GitHub"),
        ("Glide X", "GlideX"), ("Hand Brake", "HandBrake"), ("Libre Office", "LibreOffice"), ("Local Send", "LocalSend"),
        ("Mini Max", "MiniMax"), ("Open Code", "OpenCode"), ("Para View", "ParaView"), ("Power Toys", "PowerToys"),
        ("Whats App", "WhatsApp"), ("You Tube", "YouTube"),
    ];

    /// <summary>Too generic to name an app alone: a folder above joins the name and the key.</summary>
    private static readonly HashSet<string> Generic =
    [
        "setup", "install", "installer", "update", "updater", "launcher",
        "app", "main", "start", "run", "host", "helper", "service", "client", "shell",
    ];

    /// <summary>Folders that say nothing about whose program it is: the one above might.</summary>
    private static readonly HashSet<string> Structural = new(StringComparer.OrdinalIgnoreCase)
    {
        "app", "bin", "current", "install", "installer", "setup", "tools", "update", "updates", "x64", "x86", "win64", "win-x64",
    };

    /// <summary>Folders with everyone's programs in: nothing above them names one.</summary>
    private static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "temp", "tmp", "downloads", "desktop", "users", "program files", "program files (x86)", "programs", "appdata", "local", "roaming",
        "programdata", "windows", "system32", "syswow64",
    };

    // The Windows folder itself, at the root of a drive: a project's own
    // "windows" folder is not part of Windows, nor is an installer unpacked
    // into Windows' TEMP.
    [GeneratedRegex(@"^[a-z]:\\windows\\(?!temp\\)", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsFolder();

    public const string UnknownKey = "unknown";

    /// <summary>Every known basename's resolution, for the duplicate-name check in <c>screentime names</c> and the tests.</summary>
    public static IEnumerable<(string Base, string Name, string? Key)> KnownEntries() =>
        KnownApps.Select(kv => (kv.Key, kv.Value.Name, kv.Value.Key));

    [GeneratedRegex(@"([a-z0-9])([A-Z])(?=[a-z])")]
    private static partial Regex WordBreak();

    [GeneratedRegex(@"\\windowsapps\\([^\\]+)\\", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsApps();

    [GeneratedRegex(@"[-_]+")]
    private static partial Regex Separators();

    /// <summary>
    /// CamelCase word breaks WITHOUT wrecking acronyms: a break only where a
    /// capital is followed by a lowercase letter, so <c>HWiNFO64</c> survives
    /// while <c>InternetSpeedMeter</c> becomes "Internet Speed Meter".
    /// </summary>
    public static string SplitWords(string s) => WordBreak().Replace(s, "$1 $2");

    // A folder or file name made up on the spot: a hash, a GUID, or an unpacker's temp folder.
    [GeneratedRegex(@"^(?=[a-z]*\d)[0-9a-f]{8,}$|^\{?[0-9a-f]{8}-[0-9a-f]{4}-|^7z[so][0-9a-f]{6,}$|\.tmp$|_\d{6,}$", RegexOptions.IgnoreCase)]
    private static partial Regex Random();

    [GeneratedRegex(@"\.[0-9a-f]{16,}$", RegexOptions.IgnoreCase)]
    private static partial Regex HashSuffix();

    // Where a file name stops being the product and starts being the build.
    [GeneratedRegex(@"^(v?\d+(\.\d+)+\w*|v\d+|\d{3,}|x64|x86|amd64|arm64|win32|win64|windows|win|stable|latest|(?=[a-z]*\d)[0-9a-f]{8,}|setup|install|installer)$", RegexOptions.IgnoreCase)]
    private static partial Regex BuildToken();

    [GeneratedRegex(@"[-_ ]+|\.(?!\d)")]
    private static partial Regex TokenBreak();

    [GeneratedRegex(@"(?<!un)(setup|installer)$|^setup(?=[A-Z])", RegexOptions.IgnoreCase)]
    private static partial Regex GluedSetup();

    // An uninstaller copied to TEMP under a random suffix.
    [GeneratedRegex(@"^(.+?)[-_ ]?uninst(all(er)?)?(?=[a-f]*\d)[0-9a-f]{3,8}$", RegexOptions.IgnoreCase)]
    private static partial Regex RandomUninstaller();

    /// <summary>Letters and digits only, lowercase: the same product however a file spells it.</summary>
    private static string Letters(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>
    /// A file or folder name as a person would write it: word breaks, no
    /// underscores, dashes or dots, a capital first, and brands in one piece.
    /// </summary>
    private static string Humanise(string s)
    {
        var words = Separators().Replace(Regex.Replace(s, @"\.(?=\D)", " "), " ").Trim();
        // Only an all-lowercase name is given capitals: qBittorrent means its own.
        words = words.Any(char.IsUpper)
            ? SplitWords(words)
            : Regex.Replace(words, @"(?<!\S)\p{Ll}", m => m.Value.ToUpper(CultureInfo.InvariantCulture));
        foreach (var (split, name) in Brands) words = words.Replace(split, name, StringComparison.Ordinal);
        return words;
    }

    private static string? ListedProduct(string stem) =>
        Products.GetValueOrDefault(Letters(stem)) ?? KnownApps.GetValueOrDefault(stem.ToLowerInvariant())?.Name;

    private static ResolvedApp Setup(string product, bool system = false) =>
        product.Length == 0 ? new("setup:", "Setup", system) : new($"setup:{Letters(product)}", product + " Setup", system);

    /// <summary>The nearest folder that names a product, or "" when none does.</summary>
    private static string OwnerFolder(string path)
    {
        var parts = path.Split('\\', '/').Where(p => p.Length > 0).ToArray();
        for (var i = parts.Length - 2; i >= 0; i--)
        {
            var dir = HashSuffix().Replace(parts[i], "");
            if (dir.EndsWith(':') || Shared.Contains(dir) || Random().IsMatch(dir)) return "";
            if (!Structural.Contains(dir)) return dir;
        }
        return "";
    }

    /// <summary>
    /// An installer or a versioned download, or null when the name is neither.
    /// A version alone is not proof of an installer (a portable program carries
    /// one too), so such a file is a Setup only for a product known to be
    /// installed, or in an updater's folder; otherwise it is the program itself.
    /// </summary>
    private static ResolvedApp? Build(string raw, string stem, bool system)
    {
        var temp = stem.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
        if (temp) stem = stem[..^4];
        if (temp && stem.TrimStart('_').StartsWith("unins", StringComparison.OrdinalIgnoreCase)) return new("exe:uninstaller", "Uninstaller", system);

        var tokens = TokenBreak().Split(stem.Replace("x86_64", "x64", StringComparison.OrdinalIgnoreCase)).Where(t => t.Length > 0).ToList();
        var cut = tokens.FindIndex(t => BuildToken().IsMatch(t));
        // "Windows Something" is a name; so is anything with no build after its first word.
        if (cut == 0) cut = -1;
        var product = string.Join(" ", cut < 0 ? tokens : tokens.Take(cut));
        var bare = GluedSetup().Replace(product, "").Trim();
        var says = temp || bare != product || tokens.Skip(Math.Max(cut, 1)).Any(t => t.ToLowerInvariant() is "setup" or "install" or "installer");
        if (cut < 0 && !says) return null;
        if (bare.Length == 0) return Setup("", system);

        var listed = ListedProduct(bare);
        if (says || listed is not null || raw.Contains(@"\pending\", StringComparison.OrdinalIgnoreCase)) return Setup(listed ?? Humanise(bare), system);
        // A trailing platform word alone ("Foo Windows") is part of the name.
        if (!tokens.Skip(cut).Any(t => t.Any(char.IsDigit))) return null;
        return new($"exe:{bare.ToLowerInvariant()}", Humanise(bare), system);
    }

    /// <summary>
    /// A key stored by an earlier version (a rename, colour, hide or merge), as
    /// it is now. A folder that no longer names anything leaves the key alone:
    /// the path that would say more is not in it.
    /// </summary>
    public static string CurrentKey(string key)
    {
        if (MovedPackages.TryGetValue(key, out var moved)) return moved;
        if (!key.StartsWith("exe:", StringComparison.Ordinal)) return key;
        var id = key[4..];
        var slash = id.IndexOf('/');
        if (slash < 0) return id is "" or "7-zip" ? key : Resolve(id).Key;
        var path = id.Replace('/', '\\');
        return OwnerFolder(path).Length == 0 && !Random().IsMatch(id[..slash]) ? key : Resolve(path).Key;
    }

    /// <summary>Store packages now sharing a key with the installed program.</summary>
    private static readonly Dictionary<string, string> MovedPackages = new()
    {
        ["appx:microsoft.powershell_8wekyb3d8bbwe"] = "exe:pwsh",
        ["appx:perplexityai.perplexityapp_3jh4kjrg4dzr2"] = "exe:perplexity",
    };

    private static string Basename(string path)
    {
        var cleaned = path.TrimEnd('\\', '/');
        var last = cleaned.Split('\\', '/').Last();
        return last.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? last[..^4] : last;
    }

    /// <summary><c>Name_Version_Arch__Publisher</c>: name and publisher survive an update.</summary>
    private static (string Key, string Name)? Packaged(string path)
    {
        var m = WindowsApps().Match(path);
        if (!m.Success) return null;
        var parts = m.Groups[1].Value.Split('_');
        if (parts.Length < 2) return null;
        var family = parts[0];
        var publisher = parts[^1];
        // Everything before the last dot is a publisher namespace, not the name.
        var leaf = family.Split('.').Last();
        if (leaf.Length == 0) leaf = family;
        return ($"appx:{family.ToLowerInvariant()}_{publisher.ToLowerInvariant()}", Packages.GetValueOrDefault(leaf.ToLowerInvariant()) ?? Humanise(leaf));
    }

    /// <summary>
    /// Resolve one stored identity: a full path, or a bare process name where
    /// Windows refused the path.
    /// </summary>
    public static ResolvedApp Resolve(string? identity)
    {
        var raw = (identity ?? "").Trim();
        if (raw.Length == 0) return new ResolvedApp(UnknownKey, "Unknown", true);

        var isPath = raw.Contains('\\') || raw.Contains('/');
        var baseName = Basename(raw).ToLowerInvariant();
        var packaged = isPath ? Packaged(raw) : null;
        var inSystemDir = isPath && WindowsFolder().IsMatch(raw);

        if (KnownApps.TryGetValue(baseName, out var known))
            return new ResolvedApp(known.Key ?? packaged?.Key ?? $"exe:{baseName}", known.Name, known.System);

        if (packaged is { } p) return new ResolvedApp(p.Key, p.Name, false);

        if (Generic.Contains(baseName))
        {
            var dir = isPath ? OwnerFolder(raw) : "";
            var owner = dir.Length > 0 ? ListedProduct(dir) ?? Humanise(dir) : "";
            if (baseName is "setup" or "install" or "installer") return Setup(owner, inSystemDir);
            var role = baseName == "update" ? "Updater" : Humanise(baseName);
            if (dir.Length == 0) return new ResolvedApp($"exe:{baseName}", role, inSystemDir);
            var name = owner.EndsWith(role, StringComparison.OrdinalIgnoreCase) ? owner : $"{owner} {role}";
            return new ResolvedApp($"exe:{dir.ToLowerInvariant()}/{baseName}", name, inSystemDir);
        }

        // NSIS copies its uninstaller to TEMP as Un.exe, Un_A.exe, Un_B.exe...
        if (baseName == "un" || (baseName.Length == 4 && baseName.StartsWith("un_", StringComparison.Ordinal)))
            return new ResolvedApp("exe:uninstaller", "Uninstaller", inSystemDir);
        if (RandomUninstaller().Match(Basename(raw)) is { Success: true } u)
        {
            var product = u.Groups[1].Value;
            return new ResolvedApp($"exe:{product.ToLowerInvariant()} uninstaller", $"{ListedProduct(product) ?? Humanise(product)} Uninstaller", inSystemDir);
        }

        if (Build(raw, Basename(raw), inSystemDir) is { } build) return build;

        return new ResolvedApp($"exe:{baseName}", Humanise(Basename(raw)), inSystemDir);
    }
}
