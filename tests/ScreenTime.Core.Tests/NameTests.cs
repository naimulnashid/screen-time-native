using ScreenTime.Core.Data;
using ScreenTime.Core.Naming;

namespace ScreenTime.Core.Tests;

public class NameTests
{
    private const string Apps = @"C:\Program Files\WindowsApps\";

    [Fact]
    public void AnUpdateDoesNotMakeASecondApp()
    {
        var a = AppNames.Resolve(Apps + @"Claude_1.40609.0.0_x64__pzs8sxrjxfjjc\app\Claude.exe");
        var b = AppNames.Resolve(Apps + @"Claude_2.16120.0.0_x64__pzs8sxrjxfjjc\app\claude.exe");
        Assert.Equal("appx:claude_pzs8sxrjxfjjc", a.Key);
        Assert.Equal(a.Key, b.Key);
        Assert.Equal("Claude", a.Name);
    }

    [Fact]
    public void APackageFamilyIsNotADisplayName()
    {
        Assert.Equal("ChatGPT", AppNames.Resolve(Apps + @"OpenAI.Codex_1.0.0.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe").Name);
        var unknown = AppNames.Resolve(Apps + @"B9ECED6F.SomeThingNew_1.0.0.0_x64__qmba6cd70vzyy\x.exe");
        Assert.Equal("Some Thing New", unknown.Name);
        Assert.StartsWith("appx:b9eced6f.somethingnew_", unknown.Key);
    }

    [Fact]
    public void GenericBasenamesAreKeyedByTheirFolder()
    {
        var vs = AppNames.Resolve(@"C:\Program Files (x86)\Microsoft Visual Studio\Installer\setup.exe");
        var nv = AppNames.Resolve(@"C:\Temp\NVIDIA\setup.exe");
        Assert.NotEqual(vs.Key, nv.Key);
        // "Installer" says nothing about whose it is, so the folder above names it.
        Assert.Equal("Visual Studio Setup", vs.Name);
        Assert.Equal("NVIDIA Setup", nv.Name);
        Assert.Equal("setup:nvidia", nv.Key);
        Assert.Equal(vs, AppNames.Resolve(@"C:\Program Files (x86)\Microsoft Visual Studio\Installer.4cbd5917dcc34673b22b5225d31c1bee\setup.exe"));
        // A folder made up for one run names nothing.
        Assert.Equal("Setup", AppNames.Resolve(@"C:\Users\x\AppData\Local\Temp\7zS888C3C0A\setup.exe").Name);
        Assert.Equal("Setup", AppNames.Resolve(@"C:\ProgramData\Vendor\post\2c887cb5111280659498a1a623b6d184\setup.exe").Name);
        Assert.Equal("OBS Studio Updater", AppNames.Resolve(@"C:\Users\x\AppData\Roaming\obs-studio\updates\updater.exe").Name);
        Assert.Equal("Nilesoft Shell", AppNames.Resolve(@"C:\Program Files\Nilesoft Shell\shell.exe").Name);
    }

    [Fact]
    public void TheFallbackStaysRecognisable()
    {
        Assert.Equal("Internet Speed Meter", AppNames.Resolve(@"C:\Tools\InternetSpeedMeter.exe").Name);
        Assert.Equal("HWiNFO64", AppNames.Resolve(@"C:\Tools\HWiNFO64.exe").Name);
        Assert.Equal("exe:internetspeedmeter", AppNames.Resolve(@"C:\Tools\InternetSpeedMeter.exe").Key);
        Assert.Equal("HWiNFO64 Setup", AppNames.Resolve(@"C:\Users\x\AppData\Local\Temp\is-1\hwi64_852.tmp").Name);
    }

    [Theory]
    [InlineData("AnyDesk", "AnyDesk")]
    [InlineData("HandBrake", "HandBrake")]
    [InlineData("MiniMax Code", "MiniMax Code")]
    [InlineData("quick-look", "Quick Look")]
    [InlineData("zotero", "Zotero")]
    [InlineData("qBittorrent", "qBittorrent")]
    [InlineData("PowerToys.ImageResizer", "PowerToys Image Resizer")]
    [InlineData("AnyDeskUninst728e", "AnyDesk Uninstaller")]
    [InlineData("UniversalUninstaller", "Universal Uninstaller")]
    [InlineData("Un_A", "Uninstaller")]
    [InlineData("_unins.tmp", "Uninstaller")]
    // A portable program carries its version too, and is not an installer.
    [InlineData("rufus-4.5", "Rufus")]
    [InlineData("cpuz_x64", "Cpuz")]
    [InlineData("notepad++", "Notepad++")]
    [InlineData("python3.12", "Python3.12")]
    [InlineData("Windows Something", "Windows Something")]
    public void AFileNameReadsLikeAName(string file, string name) => Assert.Equal(name, AppNames.Resolve(file).Name);

    [Theory]
    [InlineData("qbittorrent_5.3.1_x64_setup", "qBittorrent Setup")]
    [InlineData("vlc-3.0.24-win64", "VLC Setup")]
    [InlineData("HandBrake-1.11.2-x86_64-Win_GUI", "HandBrake Setup")]
    [InlineData("DaVinci_Resolve_21.1_Windows", "DaVinci Resolve Setup")]
    [InlineData("SetupResolve", "DaVinci Resolve Setup")]
    [InlineData("CodeSetup-stable-3.21.18.tmp", "VS Code Setup")]
    [InlineData("AntigravitySetup-stable-9e3a5da5d6731effd57d47d88bbe5df14ac6ccdd.tmp", "Antigravity Setup")]
    [InlineData("GitHub Copilot-1.3.0-installer", "GitHub Copilot Setup")]
    [InlineData("windowsdesktop-runtime-8.0.30-win-x64", ".NET Desktop Runtime Setup")]
    [InlineData("BCUninstaller_6.3.0_setup.tmp", "BCUninstaller Setup")]
    [InlineData("zen.installer", "Zen Setup")]
    [InlineData("Insta360_Studio_6.0.6_beta1_insta360(RC_build98)_20260923_123213_1790138198382.tmp", "Insta360 Studio Setup")]
    public void AnInstallerIsNamedForItsProduct(string file, string name) => Assert.Equal(name, AppNames.Resolve(file).Name);

    [Fact]
    public void AHelperWearsItsAppsLogoUnlessItHasItsOwn()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ScreenTimeNative-owner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in new[] { "VLC.svg", "Zen.svg", "Zen Setup.svg", "Windows.svg" }) File.WriteAllText(Path.Combine(dir, f), "");
            var m = AppIcons.Map(dir, [("VLC Setup", "VLC Setup"), ("Zen Setup", "Zen Setup"), ("Mine", "VLC Updater"), ("Nothing Setup", "Nothing Setup")]);
            Assert.EndsWith("VLC.svg", AppIcons.Find(m, "VLC Setup")!.Path);
            Assert.EndsWith("Zen Setup.svg", AppIcons.Find(m, "Zen Setup")!.Path);
            Assert.EndsWith("VLC.svg", AppIcons.Find(m, "Mine")!.Path);
            Assert.EndsWith("Windows.svg", AppIcons.Find(m, "COM Surrogate")!.Path);
            Assert.False(m.ContainsKey("nothingsetup"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AnInstallerIsOneAppAcrossVersionsAndNeverTheProgram()
    {
        var a = AppNames.Resolve(@"C:\Users\x\Downloads\qbittorrent_5.3.0_x64_setup.exe");
        Assert.Equal(a.Key, AppNames.Resolve("qbittorrent_5.3.1_x64_setup").Key);
        Assert.NotEqual(a.Key, AppNames.Resolve("qbittorrent").Key);
        Assert.Equal("Foo Setup", AppNames.Resolve(@"C:\Users\x\AppData\Local\foo-updater\pending\Foo-1.2.3-win-x64.exe").Name);
    }

    [Fact]
    public void ChoicesStoredUnderAnOlderKeyMoveOnce()
    {
        const string setup = "exe:antigravitysetup-stable-9e3a5da5d6731effd57d47d88bbe5df14ac6ccdd.tmp";
        Assert.Equal("setup:antigravity", AppNames.CurrentKey(setup));
        Assert.Equal("exe:pwsh", AppNames.CurrentKey("appx:microsoft.powershell_8wekyb3d8bbwe"));
        foreach (var same in new[] { "exe:code", "exe:7-zip", "exe:shellexperiencehost", "exe:installer/setup", "appx:claude_pzs8sxrjxfjjc", "exe:pwsh", "exe:python", "setup:antigravity" })
            Assert.Equal(same, AppNames.CurrentKey(same));

        using var db = new TestDb();
        UsageDb.Exec(db.Conn, "INSERT INTO app_merges VALUES ($k, 'exe:antigravity', 'x'), ('appx:microsoft.powershell_8wekyb3d8bbwe', 'exe:pwsh', 'x')", ("$k", setup));
        UsageDb.Exec(db.Conn, "INSERT INTO app_colours VALUES ('exe:pythonw', '#111111', 'x'), ('exe:python', '#222222', 'x')");
        AppPrefs.MoveKeys(db.Conn);
        Assert.Equal(new Dictionary<string, string> { ["setup:antigravity"] = "exe:antigravity" }, AppPrefs.ReadMerges(db.Conn));
        Assert.Equal(new Dictionary<string, string> { ["exe:python"] = "#222222" }, ColorOverrides.Read(db.Conn));
    }

    [Fact]
    public void ALogoAndColourSurviveARespelledName()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ScreenTimeNative-former-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "msinfo32.jpg"), "");
            File.WriteAllText(Path.Combine(dir, "Power Toys.Shortcut Guide.png"), "");
            var map = AppIcons.Map(dir);
            Assert.NotNull(AppIcons.Find(map, "System Information"));
            Assert.True(AppIcons.IsNamedFor(Path.Combine(dir, "msinfo32.jpg"), "System Information"));
            Assert.False(AppIcons.IsNamedFor(Path.Combine(dir, "msinfo32.jpg"), "Notepad"));
            Assert.NotNull(AppIcons.Find(map, "PowerToys Shortcut Guide"));

            var json = Path.Combine(dir, "colours.json");
            File.WriteAllText(json, """{ "Any Desk": "#ef443b", "msinfo32": "#2748a9" }""");
            var local = AppColors.ReadLocal(json);
            Assert.Equal("#ef443b", AppColors.Brand("AnyDesk", local));
            Assert.Equal("#2748a9", AppColors.Brand("System Information", local));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ABareProcessNameResolvesLikeItsPath()
    {
        // Windows refuses some paths unelevated; the name alone must land on the same app.
        Assert.Equal(AppNames.Resolve(@"C:\Windows\explorer.exe").Key, AppNames.Resolve("explorer").Key);
        Assert.Equal("NVIDIA Control Panel", AppNames.Resolve("NVDisplay.Container").Name);
        Assert.True(AppNames.Resolve(@"C:\Windows\System32\cmd.exe").System);
        Assert.Equal("Unknown", AppNames.Resolve("").Name);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\SomeTool.exe", true)]
    [InlineData(@"C:\WINDOWS\SystemApps\Some.Thing_cw5n1h2txyewy\SomeThing.exe", true)]
    [InlineData(@"D:\Projects\Notes\windows\artifacts\app\Notes.App.exe", false)]
    [InlineData(@"D:\Backup\system32\SomeTool.exe", false)]
    [InlineData(@"C:\Windows\Temp\{186B5913-CF7C-4F68-B543-85E9824E8D12}\.be\SomeBundle.exe", false)]
    public void OnlyWindowsOwnFolderIsSystem(string path, bool system) => Assert.Equal(system, AppNames.Resolve(path).System);

    [Fact]
    public void TwoExesCanBeOneApp()
    {
        Assert.Equal(AppNames.Resolve(@"C:\Program Files\7-Zip\7zFM.exe").Key, AppNames.Resolve(@"C:\Program Files\7-Zip\7zG.exe").Key);
        Assert.Equal(AppNames.Resolve(@"C:\Windows\sihost.exe").Key, AppNames.Resolve(@"C:\Windows\ShellHost.exe").Key);
    }

    [Fact]
    public void ADisplayNameBelongsToOneKey()
    {
        // The colour and logo are looked up by name: two keys sharing one would share both.
        var byName = AppNames.KnownEntries()
            .Select(e => (e.Name, Key: e.Key ?? "exe:" + e.Base))
            .GroupBy(e => e.Name)
            .Where(g => g.Select(e => e.Key).Distinct().Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Assert.Empty(byName);
    }

    [Fact]
    public void LogosMatchIgnoringCaseAndSpaces()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ScreenTimeNative-logos-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "VSCode.svg"), "<svg/>");
            File.WriteAllText(Path.Combine(dir, "Chrome.png"), "");
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "");
            var map = AppIcons.Map(dir, [("My Editor", "VS Code")]);
            Assert.NotNull(AppIcons.Find(map, "VS Code"));
            Assert.NotNull(AppIcons.Find(map, "vs code"));
            Assert.NotNull(AppIcons.Find(map, "Google Chrome"));    // through an alias
            Assert.NotNull(AppIcons.Find(map, "My Editor"));         // a rename keeps its original's logo
            Assert.Null(AppIcons.Find(map, "notes"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RenamesAreCheckedAgainstEveryApp()
    {
        using var db = new TestDb();
        var current = new Dictionary<string, (string, string)> { ["exe:code"] = ("VS Code", "VS Code"), ["exe:chrome"] = ("Google Chrome", "Google Chrome") };
        Assert.Equal(RenameError.Taken, Renames.Save(db.Conn, "exe:code", "google chrome", current, "VS Code").Error);
        Assert.Equal(RenameError.Reserved, Renames.Save(db.Conn, "exe:code", "Other", current, "VS Code").Error);
        Assert.Equal(RenameError.UnknownApp, Renames.Save(db.Conn, "exe:nope", "X", current, "X").Error);
        Assert.Equal(RenameError.None, Renames.Save(db.Conn, "exe:code", "  My   Editor ", current, "VS Code").Error);
        Assert.Equal("My Editor", Renames.Read(db.Conn)["exe:code"]);
        // An empty name restores the original.
        Renames.Save(db.Conn, "exe:code", "", current, "VS Code");
        Assert.Empty(Renames.Read(db.Conn));
    }

    [Fact]
    public void ResettingARenameCannotGiveTwoAppsOneName()
    {
        using var db = new TestDb();
        // Code was renamed away from "VS Code", then Chrome took that name.
        var current = new Dictionary<string, (string, string)> { ["exe:code"] = ("Editor", "VS Code"), ["exe:chrome"] = ("VS Code", "Google Chrome") };
        Assert.Equal(RenameError.Taken, Renames.Save(db.Conn, "exe:code", "", current, "VS Code").Error);
        // A clash that predates any rename still lets the reset through.
        var plain = new Dictionary<string, (string, string)> { ["exe:code"] = ("Editor", "Code"), ["exe:other"] = ("Code", "Code") };
        Assert.Equal(RenameError.None, Renames.Save(db.Conn, "exe:code", "", plain, "Code").Error);
    }

    [Fact]
    public void ColoursAreCleanedOnTheWayInAndOut()
    {
        Assert.Equal("#aabbcc", ColorOverrides.Clean("ABC"));
        Assert.Equal("#7c5cff", ColorOverrides.Clean(" #7C5CFF "));
        Assert.Null(ColorOverrides.Clean("red"));

        using var db = new TestDb();
        var known = new HashSet<string> { "exe:code" };
        Assert.Equal(ColorError.BadColor, ColorOverrides.Save(db.Conn, "exe:code", "#12", known).Error);
        Assert.Equal(ColorError.None, ColorOverrides.Save(db.Conn, "exe:code", "#f80", known).Error);
        UsageDb.Exec(db.Conn, "INSERT INTO app_colours VALUES ('exe:bad', 'javascript:', 'x')");
        var read = ColorOverrides.Read(db.Conn);
        Assert.Equal("#ff8800", read["exe:code"]);
        Assert.False(read.ContainsKey("exe:bad"));
    }
}
