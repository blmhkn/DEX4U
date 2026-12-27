using System.IO;
using System.Windows;
using DEXForAndroid;
using DEXForAndroid.Models;
using DEXForAndroid.Services;
using DEXForAndroid.Services.Capabilities;

var passed = 0;
var failed = 0;

void AssertTrue(bool condition, string name)
{
    if (condition)
    {
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    else
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}");
    }
}

void AssertEqual<T>(T actual, T expected, string name)
{
    if (EqualityComparer<T>.Default.Equals(actual, expected))
    {
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    else
    {
        failed++;
        Console.WriteLine($"[FAIL] {name} — expected: '{expected}', actual: '{actual}'");
    }
}

// 1. Mode Catalog & Command Arguments (matching original BAT file)
var settings = new AppSettings { Resolution = "2560x1440", Dpi = 240, BitrateMbps = 10, ShortcutMod = "lalt" };
var m1 = string.Join(' ', LaunchModeCatalog.GetById(1).BuildScrcpyArguments(settings));
AssertEqual(m1, "--new-display=2560x1440/240 --mouse=uhid --keyboard=uhid --shortcut-mod=lalt -b 10M --keep-active --audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Sanal Ekran (id=1) uses custom res/dpi/bitrate/hotkey + UHID + audio buffering");

var m2 = string.Join(' ', LaunchModeCatalog.GetById(2).BuildScrcpyArguments(settings));
AssertEqual(m2, "--new-display=2560x1440/240 --vd-desktop-mode --mouse=uhid --keyboard=uhid --shortcut-mod=lalt -b 10M --keep-active --audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Desktop Mode (id=2) includes --vd-desktop-mode + audio buffering");

AssertTrue(!LaunchModeCatalog.Modes.Any(m => m.Id == 3), "Old 16:10 option (id=3) is removed from catalog");
AssertEqual(LaunchModeCatalog.GetById(6).ShortTitle, "DeX", "Overlay DeX mode is named simply 'DeX'");

var m4 = string.Join(' ', LaunchModeCatalog.GetById(4).BuildScrcpyArguments(settings));
AssertEqual(m4, "--mouse=uhid --keyboard=uhid --shortcut-mod=lalt -b 10M --keep-active --audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Mode 4 mirrors with UHID mouse/keyboard + audio buffering");

var m5 = string.Join(' ', LaunchModeCatalog.GetById(5).BuildScrcpyArguments(settings));
AssertEqual(m5, "--audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Mode 5 stays lightweight with audio crackle fix flags");

// 2. Settings Validation & Sanitization
AssertTrue(SettingsService.IsValidResolution("1920x1080"), "Valid resolution 1920x1080");
AssertTrue(SettingsService.IsValidResolution("3840x2160"), "Valid resolution 3840x2160");
AssertTrue(!SettingsService.IsValidResolution("1920x1080 & calc"), "Rejects injection in resolution");
AssertTrue(SettingsService.IsValidShortcutMod("ralt"), "Valid shortcut ralt");
AssertTrue(SettingsService.IsValidShortcutMod("lalt,lsuper"), "Valid shortcut combo lalt,lsuper");
AssertTrue(!SettingsService.IsValidShortcutMod("ralt;whoami"), "Rejects injection in shortcut");

var dirty = SettingsService.Sanitize(new AppSettings
{
    Resolution = "bad",
    Dpi = 9999,
    BitrateMbps = 77,
    DefaultMode = 9,
    ShortcutMod = "x&y",
    MaxRetryCount = 99
});
AssertEqual(dirty.Resolution, "1920x1080", "Sanitize resets invalid resolution");
AssertEqual(dirty.Dpi, 200, "Sanitize resets invalid DPI");
AssertEqual(dirty.BitrateMbps, 16, "Sanitize resets invalid bitrate");
AssertEqual(dirty.DefaultMode, 6, "Sanitize resets invalid default mode to DeX (id=6)");
AssertEqual(SettingsService.Sanitize(new AppSettings { DefaultMode = 3 }).DefaultMode, 6, "Sanitize migrates removed mode 3 to DeX (id=6)");
AssertEqual(dirty.ShortcutMod, "lalt", "Sanitize resets invalid shortcut to lalt");
AssertEqual(dirty.MaxRetryCount, 2, "Sanitize resets invalid retry count");

// 3. Settings JSON round-trip & corrupt file recovery
var tempDir = Path.Combine(Path.GetTempPath(), "DEXForAndroidTests_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempDir);
try
{
    var settingsPath = Path.Combine(tempDir, "settings.json");
    var svc = new SettingsService(settingsPath);
    svc.Save(new AppSettings
    {
        Resolution = "1920x1200",
        Dpi = 160,
        BitrateMbps = 5,
        DefaultMode = 2,
        ShortcutMod = "lctrl",
        AutoDetectDevice = false,
        RetryOnConnectionError = true,
        MaxRetryCount = 3,
        LaunchViaBatch = true
    });
    var loaded = svc.Load();
    AssertEqual(loaded.Resolution, "1920x1200", "JSON round-trip resolution");
    AssertEqual(loaded.Dpi, 160, "JSON round-trip DPI");
    AssertEqual(loaded.BitrateMbps, 5, "JSON round-trip bitrate");
    AssertEqual(loaded.DefaultMode, 2, "JSON round-trip default mode");
    AssertEqual(loaded.ShortcutMod, "lctrl", "JSON round-trip shortcut");
    AssertEqual(loaded.AutoDetectDevice, false, "JSON round-trip autoDetect");
    AssertEqual(loaded.RetryOnConnectionError, true, "JSON round-trip retry");
    AssertEqual(loaded.MaxRetryCount, 3, "JSON round-trip maxRetry");

    File.WriteAllText(settingsPath, "{not valid json");
    var recovered = svc.Load();
    AssertEqual(recovered.Resolution, "1920x1080", "Corrupt JSON recovers cleanly to defaults");

    // 4. EnvironmentLocator portability
    var localScrcpyDir = Path.Combine(tempDir, "scrcpy");
    Directory.CreateDirectory(localScrcpyDir);
    File.WriteAllText(Path.Combine(tempDir, EnvironmentLocator.BatchFileName), "@echo off\n");
    File.WriteAllText(Path.Combine(localScrcpyDir, "scrcpy.exe"), "stub");
    File.WriteAllText(Path.Combine(localScrcpyDir, "SDL3.dll"), "stub");
    File.WriteAllText(Path.Combine(localScrcpyDir, "adb.exe"), "stub");

    var env = new EnvironmentLocator(tempDir).Locate();
    AssertTrue(env.BatchExists, "EnvironmentLocator finds BAT in arbitrary folder");
    AssertEqual(env.ScrcpySource, ExecutableSource.Local, "EnvironmentLocator prefers local ./scrcpy/scrcpy.exe");
    AssertTrue(env.Sdl3Exists, "EnvironmentLocator detects SDL3.dll beside scrcpy.exe");
    AssertEqual(env.AdbSource, ExecutableSource.Local, "EnvironmentLocator detects local adb.exe");

    // 5. Process StartInfo quoting
    var psi = ScrcpyProcessManager.BuildStartInfo(LaunchModeCatalog.GetById(2), loaded, env, useBatch: true);
    AssertTrue(psi.Arguments.Contains($"\"{env.BatchFilePath}\" --run --mode 2 --res 1920x1200/160 --bitrate 5M --hotkey lctrl"), "BAT StartInfo quotes path and passes headless flags");
    AssertEqual(psi.WorkingDirectory, env.AppDirectory, "BAT StartInfo sets working directory to EXE folder");
    AssertTrue(psi.CreateNoWindow, "BAT StartInfo suppresses console window");

    var directPsi = ScrcpyProcessManager.BuildStartInfo(LaunchModeCatalog.GetById(5), loaded, env, useBatch: false);
    AssertEqual(string.Join(' ', directPsi.ArgumentList), "--audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Direct Mode 5 StartInfo passes only anti-crackle audio flags");
}
finally
{
    try { Directory.Delete(tempDir, true); } catch { }
}

// 6. ADB & scrcpy Output Parsing
var sampleDevices = """
    * daemon not running; starting now at tcp:5037
    * daemon started successfully
    List of devices attached
    R5CX12345AB            device product:r12sxx model:SM_S721B device:r12s transport_id:1
    ABCDE99999             unauthorized transport_id:2
    """;
var parsed = AdbDeviceService.ParseDevicesOutput(sampleDevices);
AssertEqual(parsed.Count, 2, "ADB parser finds 2 device entries and skips daemon/header lines");
AssertEqual(parsed[0].Serial, "R5CX12345AB", "ADB parser reads serial");
AssertEqual(parsed[0].State, "device", "ADB parser reads device state");
AssertEqual(parsed[1].State, "unauthorized", "ADB parser reads unauthorized state");

AssertEqual(AdbDeviceService.ParseWmSizeOutput("Physical size: 1080x2340\nOverride size: 1920x1080"), "1920x1080", "wm size prefers Override size");
AssertEqual(AdbDeviceService.ParseWmSizeOutput("Physical size: 1080x2340"), "1080x2340", "wm size reads Physical size");
AssertEqual(AdbDeviceService.ParseWmDensityOutput("Physical density: 450\nOverride density: 200"), "200", "wm density prefers Override density");
AssertEqual(ScrcpyInfoService.ParseVersion("scrcpy 3.1 <https://github.com/Genymobile/scrcpy>"), "3.1", "scrcpy version parser handles standard banner");
AssertEqual(ScrcpyInfoService.ParseVersion("scrcpy 5.2\nDependencies:\nSDL 3.2"), "5.2", "scrcpy version parser handles 5.2 banner");

// 7. Real BAT headless contract check (invalid mode & unknown arg)
var dirCursor = new DirectoryInfo(AppContext.BaseDirectory);
string? realBat = null;
string workspaceRoot = AppContext.BaseDirectory;
while (dirCursor is not null)
{
    var candidate = Path.Combine(dirCursor.FullName, "DEX_for_Android_Launcher.bat");
    if (File.Exists(candidate))
    {
        realBat = candidate;
        workspaceRoot = dirCursor.FullName;
        break;
    }
    dirCursor = dirCursor.Parent;
}
if (realBat is not null)
{
    var psiBad = new System.Diagnostics.ProcessStartInfo
    {
        FileName = "cmd.exe",
        Arguments = $"/d /s /c \"\"{realBat}\" --run --mode 9\"",
        WorkingDirectory = workspaceRoot,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    using var pBad = System.Diagnostics.Process.Start(psiBad)!;
    var outBad = await pBad.StandardOutput.ReadToEndAsync();
    await pBad.WaitForExitAsync();
    AssertEqual(pBad.ExitCode, 3, "BAT --run --mode 9 exits with code 3");
    AssertTrue(outBad.Contains("Invalid mode", StringComparison.OrdinalIgnoreCase), "BAT prints invalid mode error");

    var psiUnknown = new System.Diagnostics.ProcessStartInfo
    {
        FileName = "cmd.exe",
        Arguments = $"/d /s /c \"\"{realBat}\" --run --bogus\"",
        WorkingDirectory = workspaceRoot,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    using var pUnknown = System.Diagnostics.Process.Start(psiUnknown)!;
    var outUnknown = await pUnknown.StandardOutput.ReadToEndAsync();
    await pUnknown.WaitForExitAsync();
    AssertEqual(pUnknown.ExitCode, 3, "BAT --run --bogus exits with code 3");
    AssertTrue(outUnknown.Contains("Unknown argument", StringComparison.OrdinalIgnoreCase), "BAT prints unknown argument error");
}

// 8. Universal Android Capability Probes (brand-independent!)
var fullScrcpy = new ScrcpyCapabilities
{
    IsRunnable = true,
    Version = "3.1",
    SupportsNewDisplay = true,
    SupportsVdDesktopMode = true,
    SupportsKeepActive = true,
    SupportsUhidMouse = true,
    SupportsUhidKeyboard = true,
    SupportsShortcutMod = true
};

// Case A: Google Pixel / Xiaomi / OnePlus on Android 15 (API 35) -> VD & Desktop Mode Supported, Samsung DeX Unsupported
var pixelEnv = new EnvironmentPaths { AdbExePath = "adb.exe", ScrcpyExePath = "scrcpy.exe" };
var pixelDevice = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "PIXEL15", Manufacturer = "Google", Model = "Pixel 9", AndroidVersion = "15", SdkVersion = "35" };
var pixelProbeSvc = new AndroidCapabilityService(
[
    new VirtualDisplayProbe(),
    new DesktopModeProbe(),
    new SamsungDexProbe(),
    new MirroringAndUhidProbe()
]);
// Inject fake shell via direct context test on each probe
var pixelSignals = new Dictionary<string, string>();
var pixelCtx = new CapabilityProbeContext
{
    Environment = pixelEnv,
    Device = pixelDevice,
    Scrcpy = fullScrcpy,
    ApiLevel = 35,
    Features = ["android.software.freeform_window_management"],
    Signals = pixelSignals,
    RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false))
};
var pixelVd = (await new VirtualDisplayProbe().ProbeAsync(pixelCtx, default))[0];
var pixelDm = (await new DesktopModeProbe().ProbeAsync(pixelCtx, default))[0];
var pixelDex = (await new SamsungDexProbe().ProbeAsync(pixelCtx, default))[0];
AssertEqual(pixelVd.State, CapabilityState.Supported, "Pixel API 35 supports Standard Virtual Display");
AssertEqual(pixelDm.State, CapabilityState.Limited, "Pixel API 35 honestly reports Desktop Mode Limited (requires Android 17+)");
AssertEqual(pixelDex.State, CapabilityState.Unsupported, "Pixel API 35 honestly reports Samsung DeX Unsupported");

// Case B: Samsung device WITHOUT DeX packages -> MUST still report DeX Unsupported (no brand checking!)
var samsungNoDex = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "SAM_A15", Manufacturer = "Samsung", Model = "SM-A155F", AndroidVersion = "14", SdkVersion = "34" };
var samsungNoDexCtx = new CapabilityProbeContext
{
    Environment = pixelEnv,
    Device = samsungNoDex,
    Scrcpy = fullScrcpy,
    ApiLevel = 34,
    Features = [],
    Signals = new Dictionary<string, string>(),
    RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false))
};
var samNoDexResult = (await new SamsungDexProbe().ProbeAsync(samsungNoDexCtx, default))[0];
var samNoDexDm = (await new DesktopModeProbe().ProbeAsync(samsungNoDexCtx, default))[0];
AssertEqual(samNoDexResult.State, CapabilityState.Unsupported, "Samsung without DeX packages reports DeX Unsupported (brand-independent)");
AssertEqual(samNoDexDm.State, CapabilityState.Limited, "Android 14 without force_desktop/freeform reports Desktop Mode Limited");

// Case C: Device WITH DeX packages -> reports DeX Supported
var dexWithPkgCtx = new CapabilityProbeContext
{
    Environment = pixelEnv,
    Device = samsungNoDex,
    Scrcpy = fullScrcpy,
    ApiLevel = 34,
    Features = [],
    Signals = new Dictionary<string, string>(),
    RunShellAsync = (args, _) => Task.FromResult(
        args.Length >= 3 && args[0] == "pm" && args[1] == "path" && args[2] == "com.sec.android.app.desktoplauncher"
            ? new ProcessRunResult(0, "package:/system/priv-app/DesktopLauncher/DesktopLauncher.apk", "", false)
            : new ProcessRunResult(0, "", "", false))
};
var dexPkgResult = (await new SamsungDexProbe().ProbeAsync(dexWithPkgCtx, default))[0];
AssertEqual(dexPkgResult.State, CapabilityState.Supported, "Device with DeX package reports Samsung DeX Supported");

// Case D: Legacy Android 7 (API 24) -> Virtual Display & Desktop Mode Unsupported; Mod 5 recommended!
var legacyDevice = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "OLD7", Manufacturer = "Motorola", Model = "Moto G", AndroidVersion = "7.1", SdkVersion = "24" };
var legacyCaps = new DeviceCapabilities
{
    Assessments =
    [
        (await new VirtualDisplayProbe().ProbeAsync(new CapabilityProbeContext { Environment = pixelEnv, Device = legacyDevice, Scrcpy = fullScrcpy, ApiLevel = 24, Features = [], Signals = new(), RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false)) }, default))[0],
        (await new DesktopModeProbe().ProbeAsync(new CapabilityProbeContext { Environment = pixelEnv, Device = legacyDevice, Scrcpy = fullScrcpy, ApiLevel = 24, Features = [], Signals = new(), RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false)) }, default))[0],
        new(CapabilityAssessment.Ids.SamsungDeX, "Samsung DeX", CapabilityState.Unsupported, "Yok", "Yok", "ADB"),
        ..(await new MirroringAndUhidProbe().ProbeAsync(new CapabilityProbeContext { Environment = pixelEnv, Device = legacyDevice, Scrcpy = fullScrcpy, ApiLevel = 24, Features = [], Signals = new(), RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false)) }, default))
    ]
};
var legacyCompat = LaunchModeCatalog.Modes.Select(m => ModeCompatibilityEvaluator.Evaluate(m, legacyCaps, fullScrcpy, legacyDevice)).ToList();
AssertEqual(legacyCompat.First(c => c.ModeId == 1).IsLaunchable, false, "API 24 blocks Sanal Ekran (id=1)");
AssertEqual(legacyCompat.First(c => c.ModeId == 2).IsLaunchable, false, "API 24 blocks Desktop Mode (id=2)");
AssertEqual(legacyCompat.First(c => c.ModeId == 5).IsLaunchable, true, "API 24 keeps Hızlı Yansıtma (id=5) available");
AssertEqual(ModeCompatibilityEvaluator.GetEffectiveDefaultMode(new AppSettings(), legacyDevice, legacyCaps), 4, "Non-Samsung device defaults to Normal Yansıtma (id=4)");

// Samsung vs Non-Samsung visibility & ordering rules
var samsungVisible = ModeCompatibilityEvaluator.GetVisibleModes(samsungNoDex, new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.SamsungDeX, "Samsung DeX", CapabilityState.Supported, "Var", "Var", "ADB")] });
AssertEqual(string.Join(',', samsungVisible.Select(m => m.Id)), "6,4,5,1,2,7", "Samsung order keeps 1-5 intact and appends DEX4U Desktop(7) as #6");
AssertEqual(ModeCompatibilityEvaluator.GetEffectiveDefaultMode(new AppSettings(), samsungNoDex, DeviceCapabilities.Empty), 6, "Samsung default mode is DeX (id=6)");

var pixelVisible = ModeCompatibilityEvaluator.GetVisibleModes(pixelDevice, DeviceCapabilities.Empty);
AssertEqual(string.Join(',', pixelVisible.Select(m => m.Id)), "4,5,1,2,7", "Non-Samsung Android 15+ shows Normal(4), Fast(5), Sanal Ekran(1), Desktop Mode(2), DEX4U Desktop(7)");

var pixel14 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "PIX14", Manufacturer = "Google", Model = "Pixel 7", AndroidVersion = "14", SdkVersion = "34" };
var pixel14Visible = ModeCompatibilityEvaluator.GetVisibleModes(pixel14, DeviceCapabilities.Empty);
AssertEqual(string.Join(',', pixel14Visible.Select(m => m.Id)), "4,5,1,7", "Non-Samsung Android 10-14 shows Normal(4), Fast(5), empty Sanal Ekran(1), and DEX4U Desktop(7)");

var pixel9 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "PIX9", Manufacturer = "Google", Model = "Pixel 3", AndroidVersion = "9", SdkVersion = "28" };
var pixel9Visible = ModeCompatibilityEvaluator.GetVisibleModes(pixel9, DeviceCapabilities.Empty);
AssertEqual(string.Join(',', pixel9Visible.Select(m => m.Id)), "4,5", "Non-Samsung Android 9 shows only Normal(4) and Fast(5) mirroring");

var pixel16 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "PIX16", Manufacturer = "Xiaomi", Model = "15 Pro", AndroidVersion = "16", SdkVersion = "36" };
LocalizationManager.Apply(LocalizationManager.Turkish);
var pixel16VdCompat = ModeCompatibilityEvaluator.Evaluate(LaunchModeCatalog.GetById(1), new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.VirtualDisplay, "VD", CapabilityState.Supported, "OK", "OK", "ADB")] }, fullScrcpy, pixel16);
var pixel16DmCompat = ModeCompatibilityEvaluator.Evaluate(LaunchModeCatalog.GetById(2), new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.VirtualDisplay, "VD", CapabilityState.Supported, "OK", "OK", "ADB"), new(CapabilityAssessment.Ids.AndroidDesktopMode, "DM", CapabilityState.Limited, "OK", "OK", "ADB")] }, fullScrcpy, pixel16);
AssertEqual(pixel16VdCompat.BadgeText, "Destekleniyor", "Non-Samsung Android 16 shows Sanal Ekran as Destekleniyor");
AssertEqual(pixel16DmCompat.BadgeText, "Android 17+", "Non-Samsung Android 16 honestly marks Desktop Mode as Android 17+");

var pixel17 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "PIX17", Manufacturer = "Google", Model = "Pixel 10", AndroidVersion = "17", SdkVersion = "37" };
var pixel17DmCompat = ModeCompatibilityEvaluator.Evaluate(LaunchModeCatalog.GetById(2), new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.VirtualDisplay, "VD", CapabilityState.Supported, "OK", "OK", "ADB"), new(CapabilityAssessment.Ids.AndroidDesktopMode, "DM", CapabilityState.Supported, "OK", "OK", "ADB")] }, fullScrcpy, pixel17);
AssertEqual(pixel17DmCompat.BadgeText, "Destekleniyor", "Non-Samsung Android 17 shows Desktop Mode as Destekleniyor");

// Experimental badge check on Samsung
var samVdCompat = ModeCompatibilityEvaluator.Evaluate(LaunchModeCatalog.GetById(1), new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.VirtualDisplay, "VD", CapabilityState.Supported, "OK", "OK", "ADB")] }, fullScrcpy, samsungNoDex);
var samDmCompat = ModeCompatibilityEvaluator.Evaluate(LaunchModeCatalog.GetById(2), new DeviceCapabilities { Assessments = [new(CapabilityAssessment.Ids.VirtualDisplay, "VD", CapabilityState.Supported, "OK", "OK", "ADB"), new(CapabilityAssessment.Ids.AndroidDesktopMode, "DM", CapabilityState.Supported, "OK", "OK", "ADB")] }, fullScrcpy, samsungNoDex);
AssertEqual(samVdCompat.BadgeText, "Deneysel", "Sanal Ekran is labeled Deneysel on Samsung");
AssertEqual(samDmCompat.BadgeText, "Deneysel", "Desktop Mode is labeled Deneysel on Samsung");

// ComboBox display label ToString checks (prevents raw record dump in WPF template)
AssertTrue(!OverlayDexCatalog.GetById(2).ToString().Contains("OverlayDisplayProfile"), "OverlayDisplayProfile.ToString returns clean label");
AssertTrue(!LaunchModeCatalog.ShortcutOptions[0].ToString().Contains("ShortcutOption"), "ShortcutOption.ToString returns clean label");

// Case E: pm list features parser
var featuresParsed = AndroidCapabilityService.ParsePmFeatures("feature:android.software.freeform_window_management\nfeature:android.hardware.wifi=1");
AssertEqual(featuresParsed.Count, 2, "pm list features parses 2 features");
AssertTrue(featuresParsed.Contains("android.software.freeform_window_management"), "pm list features extracts freeform feature");
AssertTrue(featuresParsed.Contains("android.hardware.wifi"), "pm list features strips =version suffix");

// 9. WPF XAML & Resource Pack URI Smoke Test (catches TypeConverterMarkupExtension / missing Assets/app.ico!)
Exception? wpfError = null;
var staThread = new Thread(() =>
{
    try
    {
        var app = new App();
        app.InitializeComponent();
        var window = new MainWindow();
        window.Measure(new Size(1220, 790));
        window.Arrange(new Rect(0, 0, 1220, 790));
        window.UpdateLayout();
        // Also instantiate all page views cleanly and switch between Light & Dark orange themes
        ThemeManager.Apply(ThemeManager.LightTheme);
        _ = new DEXForAndroid.Views.DashboardView();
        _ = new DEXForAndroid.Views.ModesView();
        _ = new DEXForAndroid.Views.DiagnosticsView();
        _ = new DEXForAndroid.Views.SettingsView();
        var navBar = new DEXForAndroid.Views.VirtualDisplayNavBar(() => { }, () => { }, _ => { });
        navBar.UpdateRecents(["com.google.android.googlequicksearchbox/.SearchActivity", "com.spotify.music/.MainActivity"]);
        navBar.Measure(new Size(360, 320));
        navBar.Arrange(new Rect(0, 0, 360, 320));
        navBar.UpdateLayout();
        navBar.Close();
        var bottomBar = new DEXForAndroid.Views.VirtualDisplayBottomBar(
            () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { }, BridgeLaunchMode.Virtual);
        bottomBar.UpdateRecents(["com.android.settings/.Settings"]);
        bottomBar.Measure(new Size(1280, 44));
        bottomBar.Arrange(new Rect(0, 0, 1280, 44));
        bottomBar.UpdateLayout();
        bottomBar.Close();
        var unlockDlg = new DEXForAndroid.Views.UnlockPhoneDialog((_, _) => Task.FromResult<(bool, string?)>((true, null)), defaultTurnOffScreen: true);
        unlockDlg.Measure(new Size(400, 320));
        unlockDlg.Arrange(new Rect(0, 0, 400, 320));
        unlockDlg.UpdateLayout();
        unlockDlg.Close();
        ThemeManager.Apply(ThemeManager.DarkTheme);
        ThemeManager.Apply(ThemeManager.LightTheme);
        LocalizationManager.Apply(LocalizationManager.Turkish);
        LocalizationManager.Apply(LocalizationManager.English);
        LocalizationManager.Apply(LocalizationManager.Auto);
        window.Close();
    }
    catch (Exception ex)
    {
        wpfError = ex;
    }
});
staThread.SetApartmentState(ApartmentState.STA);
staThread.Start();
staThread.Join();
AssertTrue(wpfError is null, wpfError is null ? "WPF App + MainWindow + all Views + app.ico pack URI load cleanly" : $"WPF load failed: {wpfError}");

// 10. Official scrcpy installer security & non-destructive copy tests
AssertTrue(ScrcpyInstallerService.IsAllowedDownloadUrl("https://github.com/Genymobile/scrcpy/releases/download/v3.1/scrcpy-win64-v3.1.zip"), "Allows official GitHub release URL");
AssertTrue(!ScrcpyInstallerService.IsAllowedDownloadUrl("http://github.com/Genymobile/scrcpy/releases/download/v3.1/scrcpy-win64-v3.1.zip"), "Rejects non-HTTPS download URL");
AssertTrue(!ScrcpyInstallerService.IsAllowedDownloadUrl("https://evil.example.com/scrcpy-win64.zip"), "Rejects third-party download host");

var shaLine = "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2  scrcpy-win64-v3.1.zip";
AssertEqual(ScrcpyInstallerService.ExtractExpectedSha256(shaLine, "scrcpy-win64-v3.1.zip"),
    "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2", "Parses SHA256SUMS.txt entry");

var installSrc = Path.Combine(Path.GetTempPath(), "DEXInstallSrc_" + Guid.NewGuid().ToString("N"));
var installDst = Path.Combine(Path.GetTempPath(), "DEXInstallDst_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(installSrc);
Directory.CreateDirectory(installDst);
try
{
    File.WriteAllText(Path.Combine(installSrc, "scrcpy.exe"), "NEW_VER");
    File.WriteAllText(Path.Combine(installSrc, "SDL3.dll"), "NEW_DLL");
    File.WriteAllText(Path.Combine(installDst, "scrcpy.exe"), "EXISTING_USER_FILE");

    var copied = ScrcpyInstallerService.CopyMissingFilesOnly(installSrc, installDst);
    AssertEqual(copied, 1, "CopyMissingFilesOnly copies only missing file");
    AssertEqual(File.ReadAllText(Path.Combine(installDst, "scrcpy.exe")), "EXISTING_USER_FILE", "CopyMissingFilesOnly never overwrites existing user file");
    AssertTrue(File.Exists(Path.Combine(installDst, "SDL3.dll")), "CopyMissingFilesOnly adds missing SDL3.dll");
}
finally
{
    try { Directory.Delete(installSrc, true); } catch { }
    try { Directory.Delete(installDst, true); } catch { }
}

// 11. LogService multi-thread burst stress test (guards against ItemsControl re-entrancy regression)
var burstLog = new LogService();
var burstError = (Exception?)null;
var burstTasks = Enumerable.Range(0, 4).Select(tid => Task.Run(() =>
{
    try
    {
        for (var i = 0; i < 60; i++)
            burstLog.Info($"T{tid}", $"Burst log line {i}");
    }
    catch (Exception ex) { burstError = ex; }
})).ToArray();
await Task.WhenAll(burstTasks);
AssertTrue(burstError is null, "LogService handles concurrent multi-thread bursts without throwing");

// 12. Mod 6 (Overlay DeX / DEX-KONTROL-UYANIK.ps1) profile, parser & argument tests
AssertEqual(OverlayDexCatalog.Profiles.Count, 8, "OverlayDexCatalog has all 8 profiles from DEX-KONTROL-UYANIK.ps1");
var p3 = OverlayDexCatalog.GetById(3);
AssertEqual(p3.BuildOverlaySetting(), "1920x1080/320,unique_id=1920x1080,external,secure", "Default overlay setting matches PS1 script");
AssertEqual(p3.BuildOverlaySetting(240), "1920x1080/240,unique_id=1920x1080_dpi240,external,secure", "Custom DPI overlay appends _dpi240 unique_id");

var displaySampleSingle = """
    scrcpy 5.2
      --display-id=0    (1080x2340)
      --display-id=14   (1920x1080, external, "Yer Paylaşımı #1")
    """;
AssertEqual(OverlayDexSessionService.ExtractExternalDisplayId(displaySampleSingle), "14", "Extracts single external display id");

var displaySampleMulti = """
      --display-id=5    (1280x720, external, "HDMI")
      --display-id=9    (1920x1080, external, "Overlay #1")
      --display-id=12   (2560x1440, external, "Yer Paylaşımı #2")
    """;
AssertEqual(OverlayDexSessionService.ExtractExternalDisplayId(displaySampleMulti), "12", "Prefers last Yer Paylaşımı/Overlay when multiple external displays exist");

var overlayArgs = string.Join(' ', OverlayDexSessionService.BuildOverlayScrcpyArguments("14", 16, "lalt"));
AssertEqual(overlayArgs, "--display-id=14 --mouse=uhid --keyboard=uhid --shortcut-mod=lalt -b 16M --keep-active --stay-awake --audio-codec=opus --audio-buffer=120 --audio-output-buffer=20 --audio-bit-rate=192K", "Overlay scrcpy args match DEX-KONTROL-UYANIK.ps1 + audio buffering");

// 13. OverlayDisplayProbe brand-independent honesty check
var overlayProbe = new OverlayDisplayProbe();
var ovDex = (await overlayProbe.ProbeAsync(dexWithPkgCtx, default))[0];
var ovNoDex = (await overlayProbe.ProbeAsync(pixelCtx, default))[0];
var ovLegacy = (await overlayProbe.ProbeAsync(new CapabilityProbeContext { Environment = pixelEnv, Device = legacyDevice, Scrcpy = fullScrcpy, ApiLevel = 24, Features = [], Signals = new(), RunShellAsync = (_, _) => Task.FromResult(new ProcessRunResult(0, "", "", false)) }, default))[0];
AssertEqual(ovDex.State, CapabilityState.Supported, "OverlayDisplayProbe reports Supported when DeX packages present");
AssertEqual(ovNoDex.State, CapabilityState.Limited, "OverlayDisplayProbe reports Limited/experimental on non-DeX API 35 device");
AssertEqual(ovLegacy.State, CapabilityState.Unsupported, "OverlayDisplayProbe reports Unsupported on API 24");

// 14. Localization auto-detection tests (English default, Turkish on Turkish Windows)
AssertEqual(LocalizationManager.ResolveLanguage("auto", "tr"), "tr", "Auto language selects Turkish on Turkish Windows");
AssertEqual(LocalizationManager.ResolveLanguage("auto", "en"), "en", "Auto language selects English on English Windows");
AssertEqual(LocalizationManager.ResolveLanguage("auto", "de"), "en", "Auto language falls back to English on non-Turkish Windows");
AssertEqual(LocalizationManager.ResolveLanguage("tr", "en"), "tr", "Explicit Turkish overrides system culture");
AssertEqual(LocalizationManager.ResolveLanguage("en", "tr"), "en", "Explicit English overrides system culture");

// 15. Virtual display --start-app & safe APK/XAPK helper tests
AssertTrue(SettingsService.IsValidPackageName("com.bluelight.computer.winlauncher.prolauncher"), "Accepts valid Play Store launcher package");
AssertTrue(SettingsService.IsValidPackageName("com.android.settings"), "Accepts com.android.settings");
AssertTrue(!SettingsService.IsValidPackageName("com.bad;whoami"), "Rejects injection in package name");
AssertTrue(!SettingsService.IsValidPackageName("notapackage"), "Rejects single-token package name");

var startAppSettings = new AppSettings { Resolution = "1920x1080", Dpi = 200, BitrateMbps = 16, ShortcutMod = "lalt", VirtualDisplayStartApp = "com.android.settings" };
var m1StartApp = string.Join(' ', LaunchModeCatalog.GetById(1).BuildScrcpyArguments(startAppSettings));
AssertTrue(m1StartApp.Contains("--start-app=com.android.settings", StringComparison.Ordinal), "Sanal Ekran appends --start-app when configured");
var m4StartApp = string.Join(' ', LaunchModeCatalog.GetById(4).BuildScrcpyArguments(startAppSettings));
AssertTrue(!m4StartApp.Contains("--start-app", StringComparison.Ordinal), "Normal Mirror does NOT append --start-app");

var briefOut = """
    priority=0 preferredOrder=0 match=0x108000
      com.bluelight.computer.winlauncher.prolauncher/.MainActivity
      com.miui.home/.launcher.Launcher
    """;
var parsedPkgs = AndroidPackageService.ParsePackageNamesFromBrief(briefOut);
AssertEqual(parsedPkgs.Count, 2, "Parses 2 launcher package names from brief activity output");
AssertTrue(parsedPkgs.Contains("com.bluelight.computer.winlauncher.prolauncher"), "Finds desktop launcher package");

AssertEqual(AndroidPackageService.ParseManifestPackageName("""{"package_name":"com.bluelight.computer.winlauncher.prolauncher","version_code":"12"}"""),
    "com.bluelight.computer.winlauncher.prolauncher", "Parses package_name from XAPK manifest.json");
AssertTrue(!new StartAppOption("com.android.settings", "Settings").ToString().Contains("StartAppOption"), "StartAppOption.ToString returns clean label");

// 16. DEX4U Launcher APK card visibility across Android versions (Android 10+ only)
var xiaomi12 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "MI12", Manufacturer = "Xiaomi", Model = "Redmi", AndroidVersion = "12", SdkVersion = "31" };
var xiaomi9 = new DeviceInfo { State = DeviceConnectionState.Connected, Serial = "MI9", Manufacturer = "Xiaomi", Model = "Redmi", AndroidVersion = "9", SdkVersion = "28" };
AssertTrue(ModeCompatibilityEvaluator.ShouldShowDex4uLauncherOption(true, xiaomi12), "Android 12 shows DEX4U Desktop Launcher");
AssertTrue(ModeCompatibilityEvaluator.ShouldShowLauncherCard(hasNewDisplayMode: true, showDex4uLauncher: true), "Android 12 displays launcher card");
AssertTrue(!ModeCompatibilityEvaluator.ShouldShowDex4uLauncherOption(true, xiaomi9), "Android 9 hides DEX4U Desktop Launcher");
AssertTrue(ModeCompatibilityEvaluator.ShouldShowDex4uLauncherOption(true, pixel16), "Android 16 shows DEX4U Desktop Launcher");
AssertTrue(SettingsService.IsValidPackageName(AndroidPackageService.Dex4uLauncherPackage), "DEX4U Launcher package name is valid");
AssertTrue(AndroidPackageService.FormatInstallError("Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]").Contains("USB üzerinden yükle", StringComparison.OrdinalIgnoreCase) || AndroidPackageService.FormatInstallError("Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]").Contains("Install via USB", StringComparison.OrdinalIgnoreCase), "Formats Xiaomi INSTALL_FAILED_USER_RESTRICTED with actionable tip");

// 17. Virtual display fullscreen launcher helpers
AssertEqual(ScrcpyProcessManager.ExtractNewDisplayId("[server] INFO: New display: 1920x1080/200 (id=8)"), "8", "Extracts display id from scrcpy New display line");
AssertEqual(ScrcpyProcessManager.ExtractNewDisplayId("INFO: Texture (D3D11VA): 1920x1088"), null, "Returns null when line is not New display");
AssertEqual(ScrcpyProcessManager.ExtractResolvedComponent("priority=0 preferredOrder=0\ncom.blmhkn.dex4u.launcher/.MainActivity"), "com.blmhkn.dex4u.launcher/.MainActivity", "Extracts resolved component from brief output");
AssertEqual(ScrcpyProcessManager.ExtractBridgeLaunchComponent("12-26 23:40:01.123 11180 11180 I DEX4U_LAUNCH: com.android.settings/.MainSettings"), "com.android.settings/.MainSettings", "Extracts bridge launch component from logcat");
AssertEqual(ScrcpyProcessManager.ExtractBridgeLaunchComponent("12-27 00:39:27.389 25271 25271 I DEX4U_LAUNCH: com.google.android.youtube/com.google.android.youtube.app.honeycomb.Shell$HomeActivity"), "com.google.android.youtube/com.google.android.youtube.app.honeycomb.Shell$HomeActivity", "Extracts YouTube inner-class component with $");
AssertEqual(ScrcpyProcessManager.ExtractBridgeLaunchComponent("12-26 23:40:01.123 11180 11180 I DEX4U_LAUNCH: com.bad;reboot/.Main"), null, "Rejects injection in bridge launch line");
AssertEqual(DEXForAndroid.Views.VirtualDisplayNavBar.FormatFriendlyName("com.google.android.googlequicksearchbox/.SearchActivity"), "Google", "Formats Google Search name cleanly");
AssertEqual(DEXForAndroid.Views.VirtualDisplayNavBar.FormatFriendlyName("com.whatsapp/.Main"), "WhatsApp", "Formats WhatsApp name for recents popup");
AssertEqual(DEXForAndroid.Views.VirtualDisplayNavBar.FormatFriendlyName("com.android.chrome/com.google.android.apps.chrome.Main"), "Chrome", "Formats Chrome name for recents popup");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-26 23:49:00.123 11180 11180 I DEX4U_ACTION: BACK"), "BACK", "Extracts BACK action from launcher overlay logcat");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-26 23:49:00.123 11180 11180 I DEX4U_ACTION: HOME"), "HOME", "Extracts HOME action from launcher overlay logcat");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 02:15:00.123 11180 11180 I DEX4U_ACTION: RECENTS"), "RECENTS", "Extracts RECENTS action from DeX taskbar");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 02:56:00.123 11180 11180 I DEX4U_ACTION: SCREENSHOT"), "SCREENSHOT", "Extracts SCREENSHOT action from DeX taskbar");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 06:43:00.123 11180 11180 I DEX4U_ACTION: THEME_LIGHT"), "THEME_LIGHT", "Extracts THEME_LIGHT action to sync Android night mode");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 06:43:05.123 11180 11180 I DEX4U_ACTION: THEME_DARK"), "THEME_DARK", "Extracts THEME_DARK action to sync Android night mode");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-26 23:49:00.123 11180 11180 I DEX4U_ACTION: REBOOT"), null, "Rejects unknown bridge action");
var sanitizedAudio = SettingsService.Sanitize(new AppSettings { AudioBufferMs = 10, AudioOutputBufferMs = 5, AudioCodec = "bad", AudioBitRateKbps = 99 });
AssertTrue(sanitizedAudio.AudioBufferMs == 120 && sanitizedAudio.AudioOutputBufferMs == 20 && sanitizedAudio.AudioCodec == "opus" && sanitizedAudio.AudioBitRateKbps == 192, "Sanitize resets invalid audio settings to anti-crackle defaults");
AssertEqual(ScrcpyProcessManager.ExtractBridgeHidePackage("12-27 04:10:00.123 11180 11180 I DEX4U_ACTION: HIDE:com.android.vending"), "com.android.vending", "Extracts valid HIDE package from taskbar context menu");
AssertEqual(ScrcpyProcessManager.ExtractBridgeWidgetTapPackage("12-27 04:58:00.123 11180 11180 I DEX4U_ACTION: WIDGET_TAP:com.spotify.music"), "com.spotify.music", "Extracts valid WIDGET_TAP package");
AssertEqual(ScrcpyProcessManager.ExtractBridgeWidgetTapPackage("12-27 04:58:00.123 11180 11180 I DEX4U_ACTION: WIDGET_TAP:com.bad;rm"), null, "Rejects injection in WIDGET_TAP package");
var spotifyStack = """
    RootTask id=6162 bounds=[0,0][1080,2400] displayId=0 userId=0
      taskId=6162: com.spotify.music/com.spotify.music.SpotifyMainActivity bounds=[0,0][1080,2400] userId=0 visible=true topActivity=ComponentInfo{com.spotify.music/com.spotify.nowplaying.musicinstallation.NowPlayingActivity}
    RootTask id=6158 bounds=[0,0][1080,2400] displayId=0 userId=0
      taskId=6158: com.google.android.youtube/com.google.android.youtube.InternalUrlActivity bounds=[0,0][1080,2400] userId=0 visible=false
    """;
var foundSpotify = ScrcpyProcessManager.FindVisibleRootTaskOnDisplay(spotifyStack, "0", "com.spotify.music");
AssertTrue(foundSpotify is not null && foundSpotify.Value.RootTaskId == "6162" && foundSpotify.Value.Component.Contains("NowPlayingActivity", StringComparison.Ordinal), "Finds visible Spotify widget launch task on display 0");
AssertTrue(ScrcpyProcessManager.FindVisibleRootTaskOnDisplay(spotifyStack, "0", "com.google.android.youtube") is null, "Ignores non-visible tasks on display 0");
var vdMovedFreeformStack = """
    RootTask id=6186 bounds=[0,0][1080,2400] displayId=51 userId=0
     configuration={mBounds=Rect(0, 0 - 1080, 2400) mMaxBounds=Rect(0, 0 - 1920, 1080) mWindowingMode=freeform mDisplayWindowingMode=freeform}
      taskId=6186: com.spotify.music/com.spotify.music.MainActivity bounds=[0,0][1080,2400] userId=0 visible=true
    RootTask id=6185 bounds=[0,0][1920,1080] displayId=51 userId=0
     configuration={mBounds=Rect(0, 0 - 1920, 1080) mMaxBounds=Rect(0, 0 - 1920, 1080) mWindowingMode=fullscreen mDisplayWindowingMode=freeform}
    """;
var vdBounds = ScrcpyProcessManager.ExtractDisplayBounds(vdMovedFreeformStack, "51");
AssertTrue(vdBounds is not null && vdBounds.Value.Width == 1920 && vdBounds.Value.Height == 1080, "Extracts virtual display max bounds");
AssertTrue(!ScrcpyProcessManager.IsTaskFullscreenOnDisplay(vdMovedFreeformStack, "51", "6186"), "Detects moved freeform portrait task is not fullscreen");
AssertTrue(ScrcpyProcessManager.IsTaskFullscreenOnDisplay(vdMovedFreeformStack, "51", "6185"), "Detects fullscreen task filling virtual display");
AssertEqual(ScrcpyProcessManager.ExtractBridgeHidePackage("12-27 04:10:00.123 11180 11180 I DEX4U_ACTION: HIDE:com.bad;reboot"), null, "Rejects injection in HIDE package action");
AssertEqual(ScrcpyProcessManager.ExtractBridgeKillPackage("12-27 01:35:00.123 11180 11180 I DEX4U_ACTION: KILL:com.whatsapp"), "com.whatsapp", "Extracts valid KILL package from taskbar context menu");
AssertTrue(ScrcpyProcessManager.ShouldHideInsteadOfKill("com.google.android.googlequicksearchbox"), "Protects Google Search widget by hiding instead of killing");
AssertTrue(!ScrcpyProcessManager.ShouldHideInsteadOfKill("com.whatsapp"), "Allows normal force-stop for other apps");
AssertEqual(ScrcpyProcessManager.ExtractBridgeKillPackage("12-27 01:35:00.123 11180 11180 I DEX4U_ACTION: KILL:com.bad;reboot"), null, "Rejects injection in KILL package action");
var dexLauncherArgs = string.Join(' ', LaunchModeCatalog.GetById(7).BuildScrcpyArguments(new AppSettings { Resolution = "1920x1080", Dpi = 200, BitrateMbps = 16, ShortcutMod = "lalt" }));
AssertTrue(dexLauncherArgs.Contains("--mouse=sdk", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) disables UHID mouse capture with --mouse=sdk");
AssertTrue(dexLauncherArgs.Contains("--mouse-bind=++++:++++", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) forwards right-click for desktop context menu");
AssertTrue(dexLauncherArgs.Contains("--stay-awake", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) keeps phone awake while USB connected");
AssertTrue(dexLauncherArgs.Contains("--no-vd-system-decorations", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) disables system home/taskbar decorations on virtual display");
AssertTrue(dexLauncherArgs.Contains("--display-ime-policy=hide", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) hides phone soft keyboard while typing with PC keyboard");
AssertTrue(dexLauncherArgs.Contains("--window-width=1576", StringComparison.Ordinal) && dexLauncherArgs.Contains("--window-height=886", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) opens at compact 1576x886 initial window size");
AssertTrue(dexLauncherArgs.Contains($"--start-app={AndroidPackageService.Dex4uLauncherPackage}", StringComparison.Ordinal), "DEX4U Desktop mode (id=7) launches DEX4U Desktop Launcher");
AssertEqual(new AppSettings().Theme, ThemeManager.SystemTheme, "Default theme follows Windows system theme");
AssertEqual(ThemeManager.ResolveTheme(ThemeManager.SystemTheme, systemUsesLight: true), ThemeManager.LightTheme, "System theme resolves Light on light Windows");
AssertEqual(ThemeManager.ResolveTheme(ThemeManager.SystemTheme, systemUsesLight: false), ThemeManager.DarkTheme, "System theme resolves Dark on dark Windows");
AssertEqual(ThemeManager.ResolveTheme(ThemeManager.DarkTheme, systemUsesLight: true), ThemeManager.DarkTheme, "Explicit Dark overrides light Windows");
AssertEqual(ThemeManager.ResolveTheme(ThemeManager.LightTheme, systemUsesLight: false), ThemeManager.LightTheme, "Explicit Light overrides dark Windows");
AssertTrue(ScrcpyProcessManager.ParseIsDeviceLocked("KeyguardServiceDelegate\n  showing=true", "mWakefulness=Awake"), "Detects locked device when Keyguard showing=true");
AssertTrue(ScrcpyProcessManager.ParseIsDeviceLocked("showing=false", "mWakefulness=Dozing"), "Detects locked/asleep device when mWakefulness=Dozing");
AssertTrue(!ScrcpyProcessManager.ParseIsDeviceLocked("showing=false", "mWakefulness=Awake"), "Detects unlocked awake device");
AssertTrue(!ScrcpyProcessManager.ParseSupportsFreeform(34, "feature:android.software.freeform_window_management", "1"), "Freeform mode requires Android 15 (API 35+)");
AssertTrue(ScrcpyProcessManager.ParseSupportsFreeform(35, "feature:android.software.freeform_window_management", "0"), "Freeform mode enables on API 35+ with system feature");
AssertTrue(ScrcpyProcessManager.ParseSupportsFreeform(37, "", "1"), "Freeform mode enables on API 35+ with global enable_freeform_support=1");
AssertTrue(!ScrcpyProcessManager.IsWindowModeAllowed(34), "Hides Pencere mode on Android 14 and below");
AssertTrue(ScrcpyProcessManager.IsWindowModeAllowed(35), "Allows Pencere mode on Android 15 (API 35+)");
AssertTrue(!ScrcpyProcessManager.ParseSupportsFreeform(36, "feature:android.hardware.wifi", "0"), "Freeform mode disables on API 35+ without feature or global flag");
var sampleStackList = """
    RootTask id=34206 bounds=[0,0][1920,1080] displayId=180 userId=0
      taskId=34206: com.blmhkn.dex4u.launcher/com.blmhkn.dex4u.launcher.MainActivity bounds=[0,0][1920,1080]
    RootTask id=34211 bounds=[400,60][1400,960] displayId=180 userId=0
      taskId=34211: com.google.android.googlequicksearchbox/.SearchActivity bounds=[400,60][1400,960]
    RootTask id=34212 bounds=[0,0][1080,2340] displayId=0 userId=0
      taskId=34212: com.google.android.googlequicksearchbox/.SearchActivity bounds=[0,0][1080,2340]
    """;
var hiddenOne = ScrcpyProcessManager.ParseRootTaskIdsForPackage(sampleStackList, "180", "com.google.android.googlequicksearchbox");
AssertTrue(hiddenOne.Count == 1 && hiddenOne[0] == "34211", "ParseRootTaskIdsForPackage targets only matching package on target display");
var hiddenAll = ScrcpyProcessManager.ParseRootTaskIdsForPackage(sampleStackList, "180", null);
AssertTrue(hiddenAll.Count == 1 && hiddenAll[0] == "34211", "ParseRootTaskIdsForPackage excludes DEX4U launcher and other displays");
var vWinArgs = string.Join(' ', ScrcpyProcessManager.BuildVirtualWindowArguments("R5CXA209T1K", "com.android.settings", "Settings"));
AssertTrue(vWinArgs.Contains("--new-display=1024x576/190", StringComparison.Ordinal) && vWinArgs.Contains("--flex-display", StringComparison.Ordinal) && vWinArgs.Contains("--no-window-aspect-ratio-lock", StringComparison.Ordinal) && vWinArgs.Contains("--no-vd-system-decorations", StringComparison.Ordinal) && vWinArgs.Contains("--start-app=com.android.settings", StringComparison.Ordinal) && vWinArgs.Contains("--no-audio", StringComparison.Ordinal) && vWinArgs.Contains("--mouse=sdk", StringComparison.Ordinal), "BuildVirtualWindowArguments builds clean flex-display virtual window args");
var fit1080 = ScrcpyProcessManager.ComputeVirtualFitRect(0, 0, 1920, 1080);
AssertTrue(fit1080.X == 0 && fit1080.Y == 0 && fit1080.Width == 1920 && fit1080.Height == 1020, "ComputeVirtualFitRect fills desktop cleanly above 1080p DEX4U taskbar");
AssertEqual(StartupRegistrationService.BuildRunCommand(@"C:\Apps\DEX4U.exe", startMinimized: false), "\"C:\\Apps\\DEX4U.exe\"", "Startup command quotes executable path");
AssertEqual(StartupRegistrationService.BuildRunCommand(@"C:\Apps\DEX4U.exe", startMinimized: true), "\"C:\\Apps\\DEX4U.exe\" --minimized", "Startup command appends --minimized when enabled");
var trayDefaults = new AppSettings();
AssertTrue(!trayDefaults.StartWithWindows && !trayDefaults.StartMinimizedToTray && !trayDefaults.MinimizeToTrayOnClose && !trayDefaults.MinimizeToTrayOnMinimize && trayDefaults.ConfirmBeforeExit, "Windows & tray defaults are safe and non-intrusive");
var plainVdArgs = string.Join(' ', LaunchModeCatalog.GetById(1).BuildScrcpyArguments(new AppSettings { Resolution = "1920x1080", Dpi = 200, BitrateMbps = 16, ShortcutMod = "lalt" }));
AssertTrue(plainVdArgs.Contains("--mouse=uhid", StringComparison.Ordinal) && !plainVdArgs.Contains("--mouse-bind", StringComparison.Ordinal), "Sanal Ekran mode (id=1) stays clean UHID empty virtual display");
AssertEqual(ScrcpyProcessManager.EscapeForInputText("1234"), "'1234'", "EscapeForInputText quotes plain PIN");
AssertEqual(ScrcpyProcessManager.EscapeForInputText("my pass'1\r\n"), "'my%spass'\\''1'", "EscapeForInputText escapes spaces, quotes, and strips CRLF");
var unlockScript = ScrcpyProcessManager.BuildUnlockShellScript("2468", wakeScreen: true);
AssertTrue(unlockScript.Contains("input -d 0 keyevent 224", StringComparison.Ordinal) && unlockScript.Contains("wm dismiss-keyguard", StringComparison.Ordinal) && unlockScript.Contains("input -d 0 text '2468'", StringComparison.Ordinal) && unlockScript.Contains("input -d 0 keyevent 66", StringComparison.Ordinal), "BuildUnlockShellScript wakes, dismisses keyguard, inputs password on display 0, and submits");
var swipeOnlyScript = ScrcpyProcessManager.BuildUnlockShellScript("", wakeScreen: true);
AssertTrue(swipeOnlyScript.Contains("wm dismiss-keyguard", StringComparison.Ordinal) && !swipeOnlyScript.Contains("input -d 0 text", StringComparison.Ordinal), "BuildUnlockShellScript skips input text for empty password");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 06:55:00.000 11180 11180 I DEX4U_ACTION: PROMPT_UNLOCK"), "PROMPT_UNLOCK", "ExtractBridgeAction parses PROMPT_UNLOCK signal");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 14:02:00.000 11180 11180 I DEX4U_ACTION: LOCK_PHONE"), "LOCK_PHONE", "ExtractBridgeAction parses LOCK_PHONE signal");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 14:36:00.000 11180 11180 I DEX4U_ACTION: POWER_SAVE_ON"), "POWER_SAVE_ON", "ExtractBridgeAction parses POWER_SAVE_ON signal");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 14:36:01.000 11180 11180 I DEX4U_ACTION: POWER_SAVE_OFF"), "POWER_SAVE_OFF", "ExtractBridgeAction parses POWER_SAVE_OFF signal");

// RAM Boost parsing & exclusion safety tests
AssertEqual(ScrcpyProcessManager.ParseMemAvailableKb("MemTotal: 8000000 kB\nMemAvailable: 2048000 kB\n"), 2048000L, "ParseMemAvailableKb reads MemAvailable");
var ramTargets = ScrcpyProcessManager.ParseRunningUserPackages(
    "package:com.spotify.music\npackage:com.whatsapp\npackage:com.instagram.android\npackage:com.blmhkn.dex4u.launcher\n",
    "com.spotify.music\ncom.whatsapp:push\ncom.instagram.android\ncom.blmhkn.dex4u.launcher\ncom.android.systemui\n",
    ["com.example.hidden"],
    ["com.spotify.music"]);
AssertTrue(!ramTargets.Contains("com.spotify.music"), "ParseRunningUserPackages excludes protected app");
AssertTrue(!ramTargets.Contains("com.blmhkn.dex4u.launcher"), "ParseRunningUserPackages always protects DEX4U launcher");
AssertTrue(!ramTargets.Contains("com.android.systemui"), "ParseRunningUserPackages skips systemui");
AssertTrue(ramTargets.Contains("com.whatsapp"), "ParseRunningUserPackages includes running 3rd-party app process");
AssertTrue(ramTargets.Contains("com.instagram.android"), "ParseRunningUserPackages includes non-excluded background app");
AssertTrue(ramTargets.Contains("com.example.hidden"), "ParseRunningUserPackages includes hidden recent candidate");
var exclSan = SettingsService.Sanitize(new AppSettings { RamBoostExclusions = [" com.spotify.music ", "COM.SPOTIFY.MUSIC", "bad;cmd", "com.whatsapp"] });
AssertEqual(exclSan.RamBoostExclusions.Count, 2, "Sanitize deduplicates and drops invalid RAM exclusions");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 07:40:00.000 11180 11180 I DEX4U_ACTION: DATA_ON"), "DATA_ON", "ExtractBridgeAction parses DATA_ON");
AssertEqual(ScrcpyProcessManager.ExtractBridgeAction("12-27 07:40:01.000 11180 11180 I DEX4U_ACTION: USB_TETHER_ON"), "USB_TETHER_ON", "ExtractBridgeAction parses USB_TETHER_ON");
AssertEqual(ScrcpyProcessManager.BuildRemoteDownloadPath(@"C:\Users\Test\Desktop\photo 1.jpg"), "/sdcard/Download/photo 1.jpg", "BuildRemoteDownloadPath targets Android Downloads folder");
var screenOffArgs = string.Join(' ', LaunchModeCatalog.GetById(7).BuildScrcpyArguments(new AppSettings { TurnOffPhoneScreen = true }));
var screenOnArgs = string.Join(' ', LaunchModeCatalog.GetById(7).BuildScrcpyArguments(new AppSettings { TurnOffPhoneScreen = false }));
AssertTrue(screenOffArgs.Contains("--turn-screen-off", StringComparison.Ordinal) && !screenOnArgs.Contains("--turn-screen-off", StringComparison.Ordinal), "DEX4U Desktop appends --turn-screen-off only when enabled");

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
