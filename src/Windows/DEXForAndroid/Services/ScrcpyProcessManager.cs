using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public enum BridgeLaunchMode
{
    Fullscreen = 0,
    Freeform = 1,
    Virtual = 2
}

public sealed class SessionStateChangedEventArgs : EventArgs
{
    public ScrcpySessionState State { get; init; }
    public LaunchModeInfo? ActiveMode { get; init; }
    public int? ProcessId { get; init; }
    public string StatusText { get; init; } = string.Empty;
    public int? LastExitCode { get; init; }
}

public sealed class ScrcpyProcessManager : IDisposable
{
    private readonly LogService _log;
    private readonly JobObjectManager _jobObject = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Process? _activeProcess;
    private CancellationTokenSource? _sessionCts;
    private volatile bool _stopRequested;
    private bool _disposed;

    private string? _lastNewDisplayId;
    private string? _bridgeDisplayId;
    private string[] _bridgeAdbPrefix = [];
    private EnvironmentPaths? _bridgeEnv;
    private volatile bool _bridgeSupportsFreeform;
    private volatile int _bridgeApiLevel;
    private volatile BridgeLaunchMode _bridgeLaunchMode = BridgeLaunchMode.Virtual;
    private readonly Dictionary<string, Process> _virtualAppWindows = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _recentComponents = [];
    private readonly object _recentsLock = new();

    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const int SW_SHOWNA = 8;
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private static readonly object _taskbarGuardLock = new();
    private static readonly HashSet<IntPtr> _hiddenTaskbarHwnds = [];
    private readonly Dictionary<IntPtr, NativeRect> _virtualCompactRects = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const byte VK_O = 0x4F;
    private const byte VK_LMENU = 0xA4;
    private const byte VK_RMENU = 0xA5;
    private const byte VK_LCONTROL = 0xA2;
    private const byte VK_RCONTROL = 0xA3;
    private const byte VK_LWIN = 0x5B;
    private const byte VK_RWIN = 0x5C;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    public static void RestoreWindowsTaskbar()
    {
        List<IntPtr> toRestore;
        lock (_taskbarGuardLock)
        {
            if (_hiddenTaskbarHwnds.Count == 0)
                return;
            toRestore = [.. _hiddenTaskbarHwnds];
            _hiddenTaskbarHwnds.Clear();
        }
        foreach (var tray in toRestore)
        {
            try { ShowWindow(tray, SW_SHOWNA); } catch { }
        }
    }

    private static void HideWindowsTaskbarForMonitor(IntPtr targetWindow)
    {
        try
        {
            var tray = FindWindowW("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero)
                return;

            var targetMon = MonitorFromWindow(targetWindow, MONITOR_DEFAULTTONEAREST);
            var trayMon = MonitorFromWindow(tray, MONITOR_DEFAULTTONEAREST);
            if (targetMon == IntPtr.Zero || targetMon != trayMon)
                return;

            if (IsWindowVisible(tray))
            {
                ShowWindow(tray, SW_HIDE);
                lock (_taskbarGuardLock)
                    _hiddenTaskbarHwnds.Add(tray);
            }
        }
        catch
        {
        }
    }

    private static bool IsWindowCoveringMonitor(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !GetWindowRect(hwnd, out var rect))
            return false;

        var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (mon == IntPtr.Zero)
            return false;

        var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(mon, ref mi))
            return false;

        return rect.Left <= mi.rcMonitor.Left + 2
            && rect.Top <= mi.rcMonitor.Top + 2
            && rect.Right >= mi.rcMonitor.Right - 2
            && rect.Bottom >= mi.rcMonitor.Bottom - 2;
    }

    private bool IsOurDesktopForeground(Process? mainProc)
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return false;

        GetWindowThreadProcessId(fg, out var fgPid);
        if (fgPid == 0)
            return false;

        if (fgPid == (uint)Environment.ProcessId)
            return true;

        if (mainProc is not null)
        {
            try
            {
                if (!mainProc.HasExited && fgPid == (uint)mainProc.Id)
                    return true;
            }
            catch { }
        }

        lock (_recentsLock)
        {
            foreach (var vp in _virtualAppWindows.Values)
            {
                try
                {
                    if (!vp.HasExited && fgPid == (uint)vp.Id)
                        return true;
                }
                catch { }
            }
        }

        return false;
    }

    public ScrcpySessionState State { get; private set; } = ScrcpySessionState.Idle;
    public LaunchModeInfo? ActiveMode { get; private set; }
    public int? ActiveProcessId => TryGetActivePid();
    public bool IsRunning => State is ScrcpySessionState.Starting or ScrcpySessionState.Running or ScrcpySessionState.Retrying or ScrcpySessionState.Stopping;

    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;
    public event EventHandler<string>? BridgeReady;
    public event EventHandler? BridgeStopped;
    public event EventHandler<bool>? FreeformModeChanged;
    public event EventHandler<bool>? WindowModeAvailabilityChanged;
    public event EventHandler<BridgeLaunchMode>? BridgeLaunchModeChanged;
    public event EventHandler<IReadOnlyList<string>>? RecentAppsChanged;
    public event EventHandler? UnlockPromptRequested;

    public ScrcpyProcessManager(LogService log)
    {
        _log = log;
    }

    public async Task<bool> StartAsync(LaunchModeInfo mode, AppSettings settings, EnvironmentPaths env, string? deviceSerial = null)
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsRunning || (_activeProcess is not null && !_activeProcess.HasExited))
            {
                _log.Warn("Süreç", "Zaten çalışan bir scrcpy oturumu var. Yeni oturum başlatılmadan önce mevcut oturumu durdurun.");
                return false;
            }

            if (HasExternalScrcpyProcess(out var externalPid))
            {
                _log.Warn("Süreç", $"Sistemde halihazırda çalışan bir scrcpy.exe süreci tespit edildi (PID: {externalPid}). Çift başlatma engellendi.");
                RaiseState(ScrcpySessionState.Error, null, null, $"Harici scrcpy çalışıyor (PID: {externalPid})");
                return false;
            }

            // Strictly validate user settings before passing to BAT or scrcpy
            var safeSettings = SettingsService.Sanitize(settings.Clone());

            var useBatch = safeSettings.LaunchViaBatch && env.BatchExists && !mode.UsesDex4uLauncher;
            if (!useBatch && string.IsNullOrWhiteSpace(env.ScrcpyExePath))
            {
                _log.Error("Süreç", "Başlatma başarısız: scrcpy.exe bulunamadı.");
                RaiseState(ScrcpySessionState.Error, null, null, "scrcpy.exe bulunamadı");
                return false;
            }

            if (useBatch && string.IsNullOrWhiteSpace(env.ScrcpyExePath))
            {
                _log.Warn("Süreç", "scrcpy.exe önceden algılanamadı. BAT dosyası üzerinden kontrol edilecek.");
            }

            _stopRequested = false;
            _sessionCts?.Dispose();
            _sessionCts = new CancellationTokenSource();
            var ct = _sessionCts.Token;

            _ = Task.Run(() => RunWithRetryAsync(mode, safeSettings, env, useBatch, deviceSerial, ct), ct);
            return true;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            _stopRequested = true;
            _sessionCts?.Cancel();

            var proc = _activeProcess;
            if (proc is null || SafeHasExited(proc))
            {
                _activeProcess = null;
                ActiveMode = null;
                RaiseState(ScrcpySessionState.Idle, null, null, "Hazır");
                return;
            }

            RaiseState(ScrcpySessionState.Stopping, ActiveMode, SafeGetPid(proc), "Durduruluyor...");
            _log.Process("Süreç", $"Oturum durduruluyor (PID: {SafeGetPid(proc)})...");

            try
            {
                proc.Kill(entireProcessTree: true);
                using var waitCts = new CancellationTokenSource(4000);
                await proc.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
                _log.Success("Süreç", "scrcpy süreci güvenli şekilde sonlandırıldı.");
            }
            catch (Exception ex)
            {
                _log.Warn("Süreç", $"Süreç kapatılırken uyarı: {ex.Message}");
            }
            finally
            {
                _activeProcess = null;
                ActiveMode = null;
                proc.Dispose();
                RaiseState(ScrcpySessionState.Idle, null, null, "Durduruldu");
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public void ShutdownImmediately()
    {
        _stopRequested = true;
        _sessionCts?.Cancel();

        var proc = _activeProcess;
        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                    proc.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best-effort cleanup on window close; JobObject also enforces cleanup.
            }
            finally
            {
                proc.Dispose();
                _activeProcess = null;
            }
        }

        ActiveMode = null;
    }

    private async Task RunWithRetryAsync(LaunchModeInfo mode, AppSettings settings, EnvironmentPaths env, bool useBatch, string? deviceSerial, CancellationToken ct)
    {
        var maxAttempts = settings.RetryOnConnectionError ? settings.MaxRetryCount + 1 : 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (_stopRequested || ct.IsCancellationRequested)
                break;

            var stateLabel = attempt == 1
                ? $"{mode.ShortTitle} başlatılıyor..."
                : $"Yeniden deneniyor ({attempt}/{maxAttempts})...";
            RaiseState(attempt == 1 ? ScrcpySessionState.Starting : ScrcpySessionState.Retrying, mode, null, stateLabel);

            var exitCode = await RunSingleAttemptAsync(mode, settings, env, useBatch, deviceSerial, ct).ConfigureAwait(false);

            if (_stopRequested || ct.IsCancellationRequested)
            {
                RaiseState(ScrcpySessionState.Idle, null, null, "Durduruldu", exitCode);
                return;
            }

            if (exitCode == 0)
            {
                _log.Info("Süreç", $"{mode.ShortTitle} normal şekilde kapatıldı (çıkış kodu: 0).");
                RaiseState(ScrcpySessionState.Idle, null, null, "Hazır", 0);
                return;
            }

            _log.Error("Süreç", $"{mode.ShortTitle} hata ile sonlandı (çıkış kodu: {exitCode}).");

            // Do not retry on missing/invalid config errors returned by headless BAT (1,2,3)
            var isConfigError = useBatch && exitCode is 1 or 2 or 3;
            if (!settings.RetryOnConnectionError || isConfigError || attempt >= maxAttempts)
            {
                RaiseState(ScrcpySessionState.Error, null, null, $"Hata ile kapandı (Kod: {exitCode})", exitCode);
                return;
            }

            _log.Warn("Süreç", $"Bağlantı hatası sonrası 3 saniye içinde yeniden denenecek ({attempt + 1}/{maxAttempts})...");
            try
            {
                await Task.Delay(3000, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                RaiseState(ScrcpySessionState.Idle, null, null, "Durduruldu");
                return;
            }
        }
    }

    private async Task<int> RunSingleAttemptAsync(LaunchModeInfo mode, AppSettings settings, EnvironmentPaths env, bool useBatch, string? deviceSerial, CancellationToken ct)
    {
        var psi = BuildStartInfo(mode, settings, env, useBatch);
        var startAppPkg = mode.UsesDex4uLauncher
            ? AndroidPackageService.Dex4uLauncherPackage
            : (mode.RequiresNewDisplay && SettingsService.IsValidPackageName(settings.VirtualDisplayStartApp)
                ? settings.VirtualDisplayStartApp!.Trim()
                : string.Empty);
        var startAppNote = startAppPkg.Length > 0 ? $", start-app={startAppPkg}" : string.Empty;
        _log.Process("Süreç", useBatch
            ? $"BAT başlatıcısı üzerinden {mode.ShortTitle} başlatılıyor (Mod {mode.Id}, {settings.FormatResolutionArg()}, {settings.FormatBitrateArg()}, {settings.ShortcutMod}{startAppNote})."
            : $"scrcpy doğrudan başlatılıyor: {mode.BuildCommandPreview(settings)}");

        if (mode.RequiresNewDisplay || mode.UsesDex4uLauncher)
            await WarnIfDeviceLockedAsync(env, deviceSerial, ct).ConfigureAwait(false);

        var fullscreenApplied = 0;
        using var bridgeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Process? process = null;
        try
        {
            process = new Process { StartInfo = psi, EnableRaisingEvents = true };

            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    ClassifyAndLog(useBatch ? "BAT/scrcpy" : "scrcpy", e.Data);
                    TryTriggerFullscreenLaunch(e.Data, startAppPkg, env, deviceSerial, ref fullscreenApplied, bridgeCts.Token);
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    if (e.Data.Contains("WARN:", StringComparison.OrdinalIgnoreCase) || e.Data.StartsWith("[WARNING]", StringComparison.OrdinalIgnoreCase))
                        _log.Warn(useBatch ? "BAT/scrcpy" : "scrcpy", e.Data);
                    else if (e.Data.Contains("INFO:", StringComparison.OrdinalIgnoreCase) ||
                             e.Data.Contains("file pushed", StringComparison.OrdinalIgnoreCase) ||
                             e.Data.Contains("files pushed", StringComparison.OrdinalIgnoreCase))
                    {
                        _log.Info(useBatch ? "BAT/scrcpy" : "scrcpy", e.Data);
                        TryTriggerFullscreenLaunch(e.Data, startAppPkg, env, deviceSerial, ref fullscreenApplied, bridgeCts.Token);
                    }
                    else
                        _log.Error(useBatch ? "BAT/scrcpy" : "scrcpy", e.Data);
                }
            };

            if (!process.Start())
            {
                _log.Error("Süreç", "İşlem başlatılamadı.");
                return -1;
            }

            _jobObject.TryAssignProcess(process);
            _activeProcess = process;
            ActiveMode = mode;

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var pid = SafeGetPid(process);
            RaiseState(ScrcpySessionState.Running, mode, pid, $"Çalışıyor: {mode.ShortTitle}");
            _log.Success("Süreç", $"{mode.ShortTitle} başlatıldı (PID: {pid}).");

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            return -1;
        }
        catch (Exception ex)
        {
            _log.Error("Süreç", $"Başlatma hatası: {ex.Message}");
            return -1;
        }
        finally
        {
            bridgeCts.Cancel();
            _lastNewDisplayId = null;
            if (process is not null)
            {
                if (ReferenceEquals(_activeProcess, process))
                    _activeProcess = null;
                if (!_stopRequested)
                    ActiveMode = null;
                process.Dispose();
            }
        }
    }

    public static ProcessStartInfo BuildStartInfo(LaunchModeInfo mode, AppSettings settings, EnvironmentPaths env, bool useBatch)
    {
        if (useBatch)
        {
            var comSpec = Environment.GetEnvironmentVariable("COMSPEC");
            if (string.IsNullOrWhiteSpace(comSpec))
                comSpec = Path.Combine(Environment.SystemDirectory, "cmd.exe");

            // Use safe validated tokens only; quote the batch path via Arguments for cmd.exe /c compatibility.
            var modeArg = mode.Id.ToString();
            var resArg = mode.UsesFixedResolution1610 ? "1920x1200/200" : settings.FormatResolutionArg();
            var bitrateArg = settings.FormatBitrateArg();
            var hotkeyArg = settings.ShortcutMod;
            var startAppSwitch = mode.RequiresNewDisplay && SettingsService.IsValidPackageName(settings.VirtualDisplayStartApp)
                ? $" --start-app {settings.VirtualDisplayStartApp.Trim()}"
                : string.Empty;
            var useSdkMouse = mode.RequiresNewDisplay &&
                string.Equals(settings.VirtualDisplayStartApp?.Trim(), AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase);
            var mouseSwitch = useSdkMouse ? " --mouse sdk" : string.Empty;
            var audioCodec = SettingsService.NormalizeAudioCodec(settings.AudioCodec);
            var audioSwitch = $" --audio-codec {audioCodec} --audio-buffer {settings.AudioBufferMs} --audio-out-buffer {settings.AudioOutputBufferMs} --audio-bitrate {settings.AudioBitRateKbps}K";

            return new ProcessStartInfo
            {
                FileName = comSpec,
                Arguments = $"/d /s /c \"\"{env.BatchFilePath}\" --run --mode {modeArg} --res {resArg} --bitrate {bitrateArg} --hotkey {hotkeyArg}{startAppSwitch}{mouseSwitch}{audioSwitch}\"",
                WorkingDirectory = env.AppDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
        }

        var directPsi = new ProcessStartInfo
        {
            FileName = env.ScrcpyExePath ?? throw new InvalidOperationException("scrcpy.exe yolu boş."),
            WorkingDirectory = env.ScrcpyDirectory ?? env.AppDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in mode.BuildScrcpyArguments(settings))
            directPsi.ArgumentList.Add(arg);

        return directPsi;
    }

    private void TryTriggerFullscreenLaunch(string line, string startAppPkg, EnvironmentPaths env, string? deviceSerial, ref int fullscreenApplied, CancellationToken ct)
    {
        var displayId = ExtractNewDisplayId(line);
        if (displayId is null)
            return;

        _lastNewDisplayId = displayId;
        if (string.IsNullOrEmpty(startAppPkg) || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        if (Interlocked.Exchange(ref fullscreenApplied, 1) != 0)
            return;

        _ = Task.Run(() => EnsureStartAppFullscreenAsync(displayId, startAppPkg, env, deviceSerial, ct), ct);
    }

    private async Task EnsureStartAppFullscreenAsync(string displayId, string packageName, EnvironmentPaths env, string? deviceSerial, CancellationToken ct)
    {
        try
        {
            await Task.Delay(700, ct).ConfigureAwait(false);
            var adbArgsPrefix = string.IsNullOrWhiteSpace(deviceSerial) ? Array.Empty<string>() : ["-s", deviceSerial.Trim()];

            var resolveArgs = new List<string>(adbArgsPrefix) { "shell", "cmd", "package", "resolve-activity", "--brief", packageName };
            var resolveRes = await ProcessRunner.RunAsync(env.AdbExePath!, resolveArgs, env.AppDirectory, 5000, ct).ConfigureAwait(false);
            var component = ExtractResolvedComponent(resolveRes.StandardOutput);
            if (component is null && packageName.Equals(AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase))
                component = $"{AndroidPackageService.Dex4uLauncherPackage}/.MainActivity";

            if (component is null)
                return;

            var isDex4uLauncher = packageName.Equals(AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase);

            // Clear any stale persisted wm override strictly on the virtual display so scrcpy's native resolution matches 1:1.
            var resetSizeArgs = new List<string>(adbArgsPrefix) { "shell", "wm", "size", "reset", "-d", displayId };
            await ProcessRunner.RunAsync(env.AdbExePath!, resetSizeArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
            var resetDpiArgs = new List<string>(adbArgsPrefix) { "shell", "wm", "density", "reset", "-d", displayId };
            await ProcessRunner.RunAsync(env.AdbExePath!, resetDpiArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);

            // Best-effort landscape unlock strictly on the virtual display (helps MIUI Settings etc.)
            var ignoreOriArgs = new List<string>(adbArgsPrefix) { "shell", "wm", "set-ignore-orientation-request", "-d", displayId, "true" };
            await ProcessRunner.RunAsync(env.AdbExePath!, ignoreOriArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);

            if (isDex4uLauncher)
            {
                // Allow real Android widgets (e.g. Google Search bar) to bind silently inside DEX4U Desktop Launcher.
                var grantBindArgs = new List<string>(adbArgsPrefix) { "shell", "appwidget", "grantbind", "--package", AndroidPackageService.Dex4uLauncherPackage, "--user", "0" };
                await ProcessRunner.RunAsync(env.AdbExePath!, grantBindArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                // Best-effort grant READ_PHONE_STATE so taskbar displays accurate 5G/4G & dual-SIM bars.
                var grantPhoneArgs = new List<string>(adbArgsPrefix) { "shell", "pm", "grant", AndroidPackageService.Dex4uLauncherPackage, "android.permission.READ_PHONE_STATE" };
                await ProcessRunner.RunAsync(env.AdbExePath!, grantPhoneArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
            }

            var startArgs = new List<string>(adbArgsPrefix) { "shell", "am", "start", "--display", displayId, "--windowingMode", "1", "-n", $"'{component}'" };
            if (isDex4uLauncher)
            {
                startArgs.Add("--ez");
                startArgs.Add("dex4u_bridge");
                startArgs.Add("true");
                startArgs.Add("--ei");
                startArgs.Add("dex4u_display_id");
                startArgs.Add(displayId);
            }
            var startRes = await ProcessRunner.RunAsync(env.AdbExePath!, startArgs, env.AppDirectory, 5000, ct).ConfigureAwait(false);
            if (startRes.Succeeded)
                _log.Success("Süreç", $"Sanal ekran tam ekran moduna alındı (display #{displayId}, {component}).");
            else
                _log.Warn("Süreç", $"Tam ekran modu uygulanamadı (display #{displayId}): {startRes.CombinedOutput}");

            if (isDex4uLauncher && !ct.IsCancellationRequested)
                await RunLaunchBridgeAsync(displayId, env, adbArgsPrefix, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _log.Warn("Süreç", $"Tam ekran geçiş uyarısı: {ex.Message}");
        }
    }

    private async Task RunLaunchBridgeAsync(string displayId, EnvironmentPaths env, string[] adbArgsPrefix, CancellationToken ct)
    {
        _bridgeDisplayId = displayId;
        _bridgeAdbPrefix = adbArgsPrefix;
        _bridgeEnv = env;
        _bridgeSupportsFreeform = false;
        _bridgeApiLevel = 0;
        _bridgeLaunchMode = BridgeLaunchMode.Virtual;
        lock (_recentsLock)
            _recentComponents.Clear();

        _ = Task.Run(() => ProbeFreeformSupportAsync(env, adbArgsPrefix, ct), ct);

        var psi = new ProcessStartInfo
        {
            FileName = env.AdbExePath!,
            WorkingDirectory = env.AppDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var a in adbArgsPrefix)
            psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("logcat");
        psi.ArgumentList.Add("-T");
        psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add("DEX4U_LAUNCH:I");
        psi.ArgumentList.Add("DEX4U_ACTION:I");

        using var logcat = new Process { StartInfo = psi };
        logcat.OutputDataReceived += (_, e) =>
        {
            var line = e.Data ?? string.Empty;
            var action = ExtractBridgeAction(line);
            if (action is not null && !ct.IsCancellationRequested)
            {
                if (action == "BACK")
                    _ = Task.Run(() => SendBackAsync(), ct);
                else if (action == "HOME")
                    _ = Task.Run(() => SendHomeAsync(), ct);
                else if (action == "RECENTS")
                    _ = Task.Run(() => SendRecentsKeyAsync(), ct);
                else if (action == "SCREENSHOT")
                    _ = Task.Run(() => CaptureScreenshotAsync(), ct);
                else if (action == "THEME_DARK")
                    _ = Task.Run(() => SetSystemNightModeAsync(dark: true, ct), ct);
                else if (action == "THEME_LIGHT")
                    _ = Task.Run(() => SetSystemNightModeAsync(dark: false, ct), ct);
                else if (action == "DATA_ON")
                    _ = Task.Run(() => RunBridgeShellActionAsync("svc data enable", "Mobil veri açıldı", ct), ct);
                else if (action == "DATA_OFF")
                    _ = Task.Run(() => RunBridgeShellActionAsync("svc data disable", "Mobil veri kapatıldı", ct), ct);
                else if (action == "USB_TETHER_ON")
                    _ = Task.Run(() => RunBridgeShellActionAsync("svc usb setFunctions rndis", "USB internet paylaşımı açılıyor", ct), ct);
                else if (action == "USB_TETHER_OFF")
                    _ = Task.Run(() => RunBridgeShellActionAsync("svc usb setFunctions", "USB internet paylaşımı kapatılıyor", ct), ct);
                else if (action == "POWER_SAVE_ON")
                    _ = Task.Run(() => RunBridgeShellActionAsync("settings put global low_power 1; cmd power set-mode 1", "Güç tasarrufu açıldı", ct), ct);
                else if (action == "POWER_SAVE_OFF")
                    _ = Task.Run(() => RunBridgeShellActionAsync("settings put global low_power 0; cmd power set-mode 0", "Güç tasarrufu kapatıldı", ct), ct);
                else if (action == "LOCK_PHONE")
                    _ = Task.Run(() => RunBridgeShellActionAsync("input -d 0 keyevent 223", "Telefon kilitlendi", ct), ct);
                else if (action == "PROMPT_UNLOCK")
                    UnlockPromptRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            var widgetPkg = ExtractBridgeWidgetTapPackage(line);
            if (widgetPkg is not null && !ct.IsCancellationRequested)
            {
                _ = Task.Run(() => RedirectWidgetLaunchToBridgeAsync(widgetPkg, ct), ct);
                return;
            }

            var hidePkg = ExtractBridgeHidePackage(line);
            if (hidePkg is not null && !ct.IsCancellationRequested)
            {
                _ = Task.Run(() => HideRecentAsync(hidePkg), ct);
                return;
            }

            var killPkg = ExtractBridgeKillPackage(line);
            if (killPkg is not null && !ct.IsCancellationRequested)
            {
                _ = Task.Run(() => KillRecentAsync(killPkg), ct);
                return;
            }

            var component = ExtractBridgeLaunchComponent(line);
            if (component is null || ct.IsCancellationRequested)
                return;

            _ = Task.Run(() => LaunchOnBridgeDisplayAsync(component, ct), ct);
        };

        try
        {
            if (!logcat.Start())
                return;
            _jobObject.TryAssignProcess(logcat);
            logcat.BeginOutputReadLine();
            _log.Info("Köprü", $"DEX4U Desktop uygulama köprüsü etkin (display #{displayId}).");
            // Keep portrait-locked apps (e.g. Spotify NowPlaying) stretched/fullscreen on the landscape virtual display.
            _ = Task.Run(async () =>
            {
                try
                {
                    var ignArgs = new List<string>(adbArgsPrefix) { "shell", "wm", "set-ignore-orientation-request", "-d", displayId, "true" };
                    await ProcessRunner.RunAsync(env.AdbExePath!, ignArgs, env.AppDirectory, 2500, ct).ConfigureAwait(false);
                }
                catch { }
            }, ct);
            BridgeReady?.Invoke(this, displayId);
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(500, ct).ConfigureAwait(false);
                    if (await CheckDeviceLockedAsync(env, adbArgsPrefix.Length > 1 ? adbArgsPrefix[1] : null, ct).ConfigureAwait(false))
                        UnlockPromptRequested?.Invoke(this, EventArgs.Empty);
                }
                catch { }
            }, ct);
            await logcat.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            RestoreWindowsTaskbar();
            _bridgeDisplayId = null;
            _bridgeEnv = null;
            _bridgeSupportsFreeform = false;
            _bridgeApiLevel = 0;
            CloseAllVirtualAppWindows();
            BridgeStopped?.Invoke(this, EventArgs.Empty);
            try
            {
                var offArgs = new List<string>(adbArgsPrefix)
                {
                    "shell", "am", "broadcast", "-a", "com.blmhkn.dex4u.launcher.BRIDGE_OFF", "-p", AndroidPackageService.Dex4uLauncherPackage
                };
                await ProcessRunner.RunAsync(env.AdbExePath!, offArgs, env.AppDirectory, 2000).ConfigureAwait(false);
            }
            catch
            {
            }
            try
            {
                if (!logcat.HasExited)
                    logcat.Kill(entireProcessTree: true);
            }
            catch
            {
            }
        }
    }

    public async Task SendBackAsync(EnvironmentPaths? fallbackEnv = null, string? fallbackSerial = null)
    {
        var env = _bridgeEnv ?? fallbackEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var prefix = _bridgeDisplayId is not null
            ? _bridgeAdbPrefix
            : (string.IsNullOrWhiteSpace(fallbackSerial) ? Array.Empty<string>() : ["-s", fallbackSerial.Trim()]);
        var disp = _bridgeDisplayId ?? _lastNewDisplayId;
        var args = new List<string>(prefix) { "shell", "input" };
        if (!string.IsNullOrWhiteSpace(disp))
        {
            args.Add("-d");
            args.Add(disp);
        }
        args.Add("keyevent");
        args.Add("4");
        await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 3000).ConfigureAwait(false);
    }

    public async Task SendHomeAsync(EnvironmentPaths? fallbackEnv = null, string? fallbackSerial = null)
    {
        var disp = _bridgeDisplayId;
        var env = _bridgeEnv;
        if (disp is not null && env is not null && !string.IsNullOrWhiteSpace(env.AdbExePath))
        {
            var comp = $"{AndroidPackageService.Dex4uLauncherPackage}/.MainActivity";
            var args = new List<string>(_bridgeAdbPrefix)
            {
                "shell", "am", "start", "--display", disp, "--windowingMode", "1", "-n", comp,
                "--ez", "dex4u_bridge", "true", "--ei", "dex4u_display_id", disp
            };
            await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 5000).ConfigureAwait(false);
            return;
        }

        if (fallbackEnv is null || string.IsNullOrWhiteSpace(fallbackEnv.AdbExePath))
            return;

        var prefix = string.IsNullOrWhiteSpace(fallbackSerial) ? Array.Empty<string>() : ["-s", fallbackSerial.Trim()];
        var homeArgs = new List<string>(prefix) { "shell", "input" };
        if (!string.IsNullOrWhiteSpace(_lastNewDisplayId))
        {
            homeArgs.Add("-d");
            homeArgs.Add(_lastNewDisplayId);
        }
        homeArgs.Add("keyevent");
        homeArgs.Add("3");
        await ProcessRunner.RunAsync(fallbackEnv.AdbExePath, homeArgs, fallbackEnv.AppDirectory, 3000).ConfigureAwait(false);
    }

    public bool IsBridgeActive => _bridgeDisplayId is not null;
    public bool BridgeSupportsFreeform => _bridgeSupportsFreeform;
    public bool BridgeAllowsWindowMode => _bridgeApiLevel == 0 || IsWindowModeAllowed(_bridgeApiLevel);
    public BridgeLaunchMode CurrentBridgeLaunchMode => _bridgeLaunchMode;

    public static bool IsWindowModeAllowed(int apiLevel) => apiLevel >= 35;

    public void SetBridgeFreeformEnabled(bool enabled)
        => SetBridgeLaunchMode(BridgeLaunchMode.Fullscreen);

    public void SetBridgeLaunchMode(BridgeLaunchMode mode)
    {
        if (mode == BridgeLaunchMode.Freeform)
            mode = BridgeLaunchMode.Fullscreen;
        if (mode == BridgeLaunchMode.Virtual && _bridgeApiLevel > 0 && !IsWindowModeAllowed(_bridgeApiLevel))
            mode = BridgeLaunchMode.Fullscreen;
        _bridgeLaunchMode = mode;
        _bridgeSupportsFreeform = false;
        BridgeLaunchModeChanged?.Invoke(this, mode);
        var label = mode == BridgeLaunchMode.Virtual
            ? "Pencere (ayrı Windows penceresi)"
            : "Tam Ekran";
        _log.Info("Köprü", $"Uygulama açılış modu: {label}.");
    }

    public static List<string> BuildVirtualWindowArguments(string? serial, string packageName, string windowTitle)
    {
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(serial))
        {
            args.Add("-s");
            args.Add(serial.Trim());
        }
        // Start compact in exact 16:9 (1024x576, multiples of 16) and let --flex-display continuously resize
        // the virtual display to match any window resize or maximize size with zero black bars.
        args.Add("--new-display=1024x576/190");
        args.Add("--flex-display");
        args.Add("--no-window-aspect-ratio-lock");
        args.Add("--no-vd-system-decorations");
        args.Add($"--start-app={packageName}");
        args.Add($"--window-title={windowTitle}");
        args.Add("--mouse=sdk");
        args.Add("--no-audio");
        args.Add("--stay-awake");
        args.Add("--display-ime-policy=hide");
        return args;
    }

    private static void CloseVirtualProcessSafely(Process? p)
    {
        if (p is null)
            return;
        try
        {
            if (!p.HasExited)
                p.Kill(entireProcessTree: true);
        }
        catch { }
        try { p.Dispose(); } catch { }
    }

    private void CloseAllVirtualAppWindows()
    {
        List<Process> procs;
        lock (_recentsLock)
        {
            procs = [.. _virtualAppWindows.Values];
            _virtualAppWindows.Clear();
            _virtualCompactRects.Clear();
        }
        foreach (var p in procs)
            CloseVirtualProcessSafely(p);
    }

    public async Task LaunchPackageAsync(string[] candidatePackages)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath) || _bridgeDisplayId is null)
            return;

        foreach (var pkg in candidatePackages)
        {
            if (!SettingsService.IsValidPackageName(pkg))
                continue;
            var args = new List<string>(_bridgeAdbPrefix)
            {
                "shell", "cmd", "package", "resolve-activity", "--brief", pkg
            };
            var res = await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 3000).ConfigureAwait(false);
            var comp = ExtractResolvedComponent(res.StandardOutput);
            if (!string.IsNullOrWhiteSpace(comp))
            {
                await LaunchOnBridgeDisplayAsync(comp, CancellationToken.None).ConfigureAwait(false);
                return;
            }
        }
        _log.Warn("Köprü", $"Uygulama cihazda bulunamadı: {string.Join(", ", candidatePackages)}");
    }

    public async Task SendVolumeKeyAsync(bool volumeUp)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;
        var args = new List<string>(_bridgeAdbPrefix) { "shell", "input", "keyevent", volumeUp ? "24" : "25" };
        await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 2500).ConfigureAwait(false);
    }

    public async Task SendRecentsKeyAsync(EnvironmentPaths? fallbackEnv = null, string? fallbackSerial = null)
    {
        var env = _bridgeEnv ?? fallbackEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var prefix = string.IsNullOrWhiteSpace(fallbackSerial) ? Array.Empty<string>() : ["-s", fallbackSerial.Trim()];
        var args = new List<string>(prefix) { "shell", "input" };
        var disp = _bridgeDisplayId ?? _lastNewDisplayId;
        if (!string.IsNullOrWhiteSpace(disp))
        {
            args.Add("-d");
            args.Add(disp);
        }
        args.Add("keyevent");
        args.Add("187");
        await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 3000).ConfigureAwait(false);
    }

    public Task LaunchRecentAsync(string component)
        => LaunchOnBridgeDisplayAsync(component, CancellationToken.None);

    private Task NotifyLauncherRecentSyncAsync(string? packageName)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return Task.CompletedTask;

        List<string> args;
        if (string.IsNullOrWhiteSpace(packageName))
        {
            args = new List<string>(_bridgeAdbPrefix)
            {
                "shell", "am", "broadcast", "-a", "com.blmhkn.dex4u.launcher.CLEAR_RECENTS",
                "-p", AndroidPackageService.Dex4uLauncherPackage
            };
        }
        else if (SettingsService.IsValidPackageName(packageName))
        {
            args = new List<string>(_bridgeAdbPrefix)
            {
                "shell", "am", "broadcast", "-a", "com.blmhkn.dex4u.launcher.REMOVE_RECENT",
                "--es", "package", packageName,
                "-p", AndroidPackageService.Dex4uLauncherPackage
            };
        }
        else
        {
            return Task.CompletedTask;
        }

        return ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 2500);
    }

    public async Task HideRecentAsync(string component)
    {
        var env = _bridgeEnv;
        var disp = _bridgeDisplayId;
        if (env is null || disp is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var pkg = component.Split('/')[0].Trim();
        if (!SettingsService.IsValidPackageName(pkg) || string.Equals(pkg, AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase))
            return;

        List<string> snapshot;
        lock (_recentsLock)
        {
            _recentComponents.RemoveAll(x => x.Equals(component, StringComparison.OrdinalIgnoreCase)
                || x.StartsWith(pkg + "/", StringComparison.OrdinalIgnoreCase));
            snapshot = [.. _recentComponents];
        }
        RecentAppsChanged?.Invoke(this, snapshot);
        _ = NotifyLauncherRecentSyncAsync(pkg);

        // If this app is open in a Virtual Windows scrcpy window, minimize it cleanly (keeps process & widgets alive)
        lock (_recentsLock)
        {
            if (_virtualAppWindows.TryGetValue(pkg, out var vProc) && !vProc.HasExited)
            {
                var vHwnd = Views.VirtualDisplayNavBar.FindMainScrcpyWindow(vProc.Id, out _);
                if (vHwnd != IntPtr.Zero)
                {
                    ShowWindow(vHwnd, SW_MINIMIZE);
                    _log.Info("Köprü", $"Virtual pencere gizlendi (süreç/widget korundu): {pkg}");
                    return;
                }
            }
        }

        var listArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "stack", "list" };
        var listRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 4000).ConfigureAwait(false);
        var taskIds = ParseRootTaskIdsForPackage(listRes.StandardOutput, disp, pkg);

        if (taskIds.Count > 0)
        {
            foreach (var tid in taskIds)
            {
                var rmArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "stack", "remove", tid };
                await ProcessRunner.RunAsync(env.AdbExePath, rmArgs, env.AppDirectory, 4000).ConfigureAwait(false);
            }
            _log.Info("Köprü", $"Pencere gizlendi (süreç/widget korundu): {pkg}");
        }
        else
        {
            // Fallback: bring launcher forward on the virtual display
            await SendHomeAsync(env, _bridgeAdbPrefix.Length >= 2 ? _bridgeAdbPrefix[1] : null).ConfigureAwait(false);
        }
    }

    public async Task HideAllRecentsAsync()
    {
        lock (_recentsLock)
        {
            _recentComponents.Clear();
            foreach (var vProc in _virtualAppWindows.Values)
            {
                try
                {
                    if (!vProc.HasExited && vProc.MainWindowHandle != IntPtr.Zero)
                        ShowWindow(vProc.MainWindowHandle, SW_MINIMIZE);
                }
                catch { }
            }
        }
        RecentAppsChanged?.Invoke(this, []);
        _ = NotifyLauncherRecentSyncAsync(null);

        var env = _bridgeEnv;
        var disp = _bridgeDisplayId;
        if (env is null || disp is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var listArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "stack", "list" };
        var listRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 4000).ConfigureAwait(false);
        var taskIds = ParseRootTaskIdsForPackage(listRes.StandardOutput, disp, targetPackage: null);

        foreach (var tid in taskIds)
        {
            var rmArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "stack", "remove", tid };
            await ProcessRunner.RunAsync(env.AdbExePath, rmArgs, env.AppDirectory, 4000).ConfigureAwait(false);
        }
        await SendHomeAsync(env, _bridgeAdbPrefix.Length >= 2 ? _bridgeAdbPrefix[1] : null).ConfigureAwait(false);
        _log.Info("Köprü", "Tüm pencereler gizlendi (widget'lar korundu).");
    }

    public static long ParseMemAvailableKb(string? memInfoOutput)
    {
        if (string.IsNullOrWhiteSpace(memInfoOutput))
            return 0;
        var m = Regex.Match(memInfoOutput, @"^\s*MemAvailable:\s*(\d+)\s*kB", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success && long.TryParse(m.Groups[1].Value, out var kb) ? kb : 0;
    }

    public static List<string> ParseRunningUserPackages(
        string? thirdPartyPackagesOutput,
        string? psNamesOutput,
        IReadOnlyCollection<string>? extraHiddenCandidates,
        IReadOnlyCollection<string>? excludedPackages)
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "com.blmhkn.dex4u.launcher",
            "com.android.systemui",
            "com.android.settings",
            "com.android.phone",
            "com.sec.android.app.launcher",
            "android"
        };
        if (excludedPackages is not null)
        {
            foreach (var p in excludedPackages)
            {
                var trimmed = p?.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    excluded.Add(trimmed);
            }
        }

        var installedThirdParty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(thirdPartyPackagesOutput))
        {
            foreach (var line in thirdPartyPackagesOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var t = line.Trim();
                if (t.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
                    t = t["package:".Length..].Trim();
                if (SettingsService.IsValidPackageName(t))
                    installedThirdParty.Add(t);
            }
        }

        var targets = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? pkg)
        {
            if (string.IsNullOrWhiteSpace(pkg)) return;
            var clean = pkg.Trim();
            var colon = clean.IndexOf(':');
            if (colon > 0) clean = clean[..colon];
            if (!SettingsService.IsValidPackageName(clean)) return;
            if (excluded.Contains(clean)) return;
            if (clean.StartsWith("com.android.inputmethod", StringComparison.OrdinalIgnoreCase)) return;
            if (clean.Contains(".honeyboard", StringComparison.OrdinalIgnoreCase)) return;
            if (clean.Contains(".inputmethod.", StringComparison.OrdinalIgnoreCase)) return;
            if (seen.Add(clean))
                targets.Add(clean);
        }

        // 1. Tracked recent / hidden apps
        if (extraHiddenCandidates is not null)
        {
            foreach (var pkg in extraHiddenCandidates)
                TryAdd(pkg);
        }

        // 2. Running 3rd-party background processes
        if (!string.IsNullOrWhiteSpace(psNamesOutput))
        {
            foreach (var line in psNamesOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var name = line.Trim();
                var colon = name.IndexOf(':');
                var basePkg = colon > 0 ? name[..colon] : name;
                if (installedThirdParty.Contains(basePkg))
                    TryAdd(basePkg);
            }
        }

        return targets;
    }

    public async Task<List<string>> GetRamBoostCandidatesAsync(CancellationToken ct = default)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? pkg)
        {
            if (string.IsNullOrWhiteSpace(pkg)) return;
            var clean = pkg.Trim();
            if (!SettingsService.IsValidPackageName(clean)) return;
            if (clean.Equals("com.blmhkn.dex4u.launcher", StringComparison.OrdinalIgnoreCase)) return;
            if (seen.Add(clean)) results.Add(clean);
        }

        lock (_recentsLock)
        {
            foreach (var comp in _recentComponents)
                Add(comp.Split('/')[0]);
        }

        var env = _bridgeEnv;
        if (env is not null && !string.IsNullOrWhiteSpace(env.AdbExePath))
        {
            var pmRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "pm", "list", "packages", "-3"], env.AppDirectory, 4000, ct).ConfigureAwait(false);
            var psRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "ps", "-A", "-o", "NAME"], env.AppDirectory, 4000, ct).ConfigureAwait(false);
            var running = ParseRunningUserPackages(pmRes.StandardOutput, psRes.StandardOutput, null, null);
            foreach (var pkg in running)
                Add(pkg);
        }

        return results.OrderBy(x => Views.VirtualDisplayNavBar.FormatFriendlyName(x + "/.Main"), StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<(int ClosedCount, long FreedMb)> CleanBackgroundRamAsync(
        IReadOnlyCollection<string> excludedPackages,
        CancellationToken ct = default)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return (0, 0);

        var memBeforeRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "cat", "/proc/meminfo"], env.AppDirectory, 3000, ct).ConfigureAwait(false);
        var beforeKb = ParseMemAvailableKb(memBeforeRes.StandardOutput);

        var pmRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "pm", "list", "packages", "-3"], env.AppDirectory, 4000, ct).ConfigureAwait(false);
        var psRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "ps", "-A", "-o", "NAME"], env.AppDirectory, 4000, ct).ConfigureAwait(false);

        List<string> trackedPkgs;
        lock (_recentsLock)
        {
            trackedPkgs = _recentComponents
                .Select(c => c.Split('/')[0].Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var targets = ParseRunningUserPackages(pmRes.StandardOutput, psRes.StandardOutput, trackedPkgs, excludedPackages);
        if (targets.Count == 0)
            return (0, 0);

        var closed = 0;
        var changedRecents = false;
        List<string>? snapshot = null;

        foreach (var pkg in targets)
        {
            if (ct.IsCancellationRequested) break;
            var stopRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "am", "force-stop", pkg], env.AppDirectory, 3000, ct).ConfigureAwait(false);
            if (!stopRes.Succeeded) continue;
            closed++;

            lock (_recentsLock)
            {
                if (_recentComponents.RemoveAll(c => c.StartsWith(pkg + "/", StringComparison.OrdinalIgnoreCase)) > 0)
                    changedRecents = true;
            }
            var rmBroadcast = new List<string>(_bridgeAdbPrefix)
            {
                "shell", "am", "broadcast", "-a", "com.blmhkn.dex4u.launcher.REMOVE_RECENT", "--es", "package", pkg
            };
            _ = ProcessRunner.RunAsync(env.AdbExePath, rmBroadcast, env.AppDirectory, 2000, CancellationToken.None);
        }

        if (changedRecents)
        {
            lock (_recentsLock) { snapshot = [.. _recentComponents]; }
            RecentAppsChanged?.Invoke(this, snapshot);
        }

        await Task.Delay(350, ct).ConfigureAwait(false);
        var memAfterRes = await ProcessRunner.RunAsync(env.AdbExePath, [.. _bridgeAdbPrefix, "shell", "cat", "/proc/meminfo"], env.AppDirectory, 3000, ct).ConfigureAwait(false);
        var afterKb = ParseMemAvailableKb(memAfterRes.StandardOutput);
        var freedMb = beforeKb > 0 && afterKb > beforeKb ? (afterKb - beforeKb) / 1024 : 0;

        _log.Info("RAM", $"Arka plan temizlendi: {closed} uygulama kapatıldı (~{freedMb} MB açıldı).");
        return (closed, freedMb);
    }

    public static List<string> ParseRootTaskIdsForPackage(string? stackListOutput, string displayId, string? targetPackage)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(stackListOutput) || string.IsNullOrWhiteSpace(displayId))
            return results;

        string? currentRootId = null;
        string? currentDisplayId = null;
        var currentContainsLauncher = false;
        var currentMatchesTarget = false;

        void FlushCurrent()
        {
            if (currentRootId is not null
                && string.Equals(currentDisplayId, displayId, StringComparison.Ordinal)
                && !currentContainsLauncher
                && currentMatchesTarget
                && !results.Contains(currentRootId))
            {
                results.Add(currentRootId);
            }
        }

        foreach (var raw in stackListOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Regex.Match(raw, @"^\s*(?:RootTask|Stack)\s+id=(\d+)\b.*\bdisplayId=(\d+)\b", RegexOptions.IgnoreCase);
            if (header.Success)
            {
                FlushCurrent();
                currentRootId = header.Groups[1].Value;
                currentDisplayId = header.Groups[2].Value;
                currentContainsLauncher = false;
                currentMatchesTarget = false;
                continue;
            }

            if (currentRootId is null)
                continue;

            var task = Regex.Match(raw, @"\btaskId=\d+:\s*([a-zA-Z0-9_.]+)/");
            if (!task.Success)
                continue;

            var pkg = task.Groups[1].Value;
            if (string.Equals(pkg, AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase))
            {
                currentContainsLauncher = true;
                continue;
            }

            if (string.Equals(pkg, "com.sec.android.app.launcher", StringComparison.OrdinalIgnoreCase))
                continue;

            if (targetPackage is null || string.Equals(pkg, targetPackage, StringComparison.OrdinalIgnoreCase))
                currentMatchesTarget = true;
        }

        FlushCurrent();
        return results;
    }

    public const string GoogleQuickSearchPackage = "com.google.android.googlequicksearchbox";

    public static bool ShouldHideInsteadOfKill(string? packageName)
        => string.Equals(packageName?.Trim(), GoogleQuickSearchPackage, StringComparison.OrdinalIgnoreCase);

    public async Task KillRecentAsync(string component)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var pkg = component.Split('/')[0].Trim();
        if (!SettingsService.IsValidPackageName(pkg)
            || string.Equals(pkg, AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase)
            || string.Equals(pkg, "com.sec.android.app.launcher", StringComparison.OrdinalIgnoreCase))
            return;

        // Protect the Google Search widget: hide Google instead of force-stopping its widget provider process.
        if (ShouldHideInsteadOfKill(pkg))
        {
            await HideRecentAsync(component).ConfigureAwait(false);
            _log.Info("Köprü", "Google widget'ını korumak için sonlandırmak yerine gizlendi.");
            return;
        }

        List<string> snapshot;
        Process? vProc = null;
        lock (_recentsLock)
        {
            _recentComponents.RemoveAll(x => x.Equals(component, StringComparison.OrdinalIgnoreCase) || x.StartsWith(pkg + "/", StringComparison.OrdinalIgnoreCase));
            snapshot = [.. _recentComponents];
            if (_virtualAppWindows.Remove(pkg, out var found))
                vProc = found;
        }
        RecentAppsChanged?.Invoke(this, snapshot);
        _ = NotifyLauncherRecentSyncAsync(pkg);

        // Kill & dispose virtual window process outside _recentsLock to avoid deadlock with proc.Exited
        CloseVirtualProcessSafely(vProc);

        var args = new List<string>(_bridgeAdbPrefix) { "shell", "am", "force-stop", pkg };
        await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 4000).ConfigureAwait(false);
        _log.Info("Köprü", $"Uygulama sonlandırıldı: {pkg}");
    }

    public async Task KillAllRecentsAsync()
    {
        List<string> toKill;
        lock (_recentsLock)
        {
            toKill = [.. _recentComponents];
            _recentComponents.Clear();
        }
        RecentAppsChanged?.Invoke(this, []);
        _ = NotifyLauncherRecentSyncAsync(null);

        foreach (var comp in toKill)
            await KillRecentAsync(comp).ConfigureAwait(false);
    }

    private async Task LaunchOnBridgeDisplayAsync(string component, CancellationToken ct)
    {
        var disp = _bridgeDisplayId;
        var env = _bridgeEnv;
        if (disp is null || env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        if (!Regex.IsMatch(component, @"^[a-zA-Z0-9_.]+/[a-zA-Z0-9_.$]+$"))
            return;

        List<string> snapshot;
        lock (_recentsLock)
        {
            _recentComponents.RemoveAll(x => x.Equals(component, StringComparison.OrdinalIgnoreCase));
            _recentComponents.Insert(0, component);
            if (_recentComponents.Count > 8)
                _recentComponents.RemoveAt(_recentComponents.Count - 1);
            snapshot = [.. _recentComponents];
        }
        RecentAppsChanged?.Invoke(this, snapshot);

        var pkg = component.Split('/')[0].Trim();
        // If this app already has a live Virtual window, restore & focus it regardless of current mode
        lock (_recentsLock)
        {
            if (_virtualAppWindows.TryGetValue(pkg, out var existing))
            {
                if (!existing.HasExited)
                {
                    var eHwnd = Views.VirtualDisplayNavBar.FindMainScrcpyWindow(existing.Id, out _);
                    if (eHwnd != IntPtr.Zero)
                    {
                        if (IsIconic(eHwnd))
                            ShowWindow(eHwnd, SW_RESTORE);
                        SetForegroundWindow(eHwnd);
                        return;
                    }
                    return;
                }
                _virtualAppWindows.Remove(pkg);
                try { existing.Dispose(); } catch { }
            }
        }

        var forceMainFullscreen =
            component.StartsWith("com.android.settings/com.android.settings.Settings$", StringComparison.OrdinalIgnoreCase)
            || component.Equals("com.android.settings/com.android.settings.TetherSettings", StringComparison.OrdinalIgnoreCase);

        if (_bridgeLaunchMode == BridgeLaunchMode.Virtual && !forceMainFullscreen)
        {
            LaunchVirtualAppWindow(pkg, component, env);
            return;
        }

        // Always enforce fullscreen (--windowingMode 1) on the virtual display; never freeform (5).
        _log.Info("Köprü", $"Sanal ekranda açılıyor (display #{disp}, mode=fullscreen): {component}");
        // Single-quote component so Android shell never expands '$' in inner-class names (e.g. YouTube Shell$HomeActivity)
        var safeShellComponent = $"'{component}'";
        var launchArgs = new List<string>(_bridgeAdbPrefix)
        {
            "shell", "am", "start", "--display", disp, "--windowingMode", "1", "-n", safeShellComponent
        };
        var res = await ProcessRunner.RunAsync(env.AdbExePath, launchArgs, env.AppDirectory, 5000, ct).ConfigureAwait(false);
        if (!res.Succeeded)
            _log.Warn("Köprü", $"Başlatılamadı ({component}): {res.CombinedOutput}");
        else
            await WarnIfDeviceLockedAsync(env, _bridgeAdbPrefix.Length >= 2 ? _bridgeAdbPrefix[1] : null, ct).ConfigureAwait(false);
    }

    private void LaunchVirtualAppWindow(string pkg, string component, EnvironmentPaths env)
    {
        if (string.IsNullOrWhiteSpace(env.ScrcpyExePath) || !File.Exists(env.ScrcpyExePath))
        {
            _log.Warn("Köprü", "Virtual pencere için scrcpy.exe bulunamadı.");
            return;
        }

        var serial = _bridgeAdbPrefix.Length >= 2 ? _bridgeAdbPrefix[1] : null;
        var title = Views.VirtualDisplayNavBar.FormatFriendlyName(component);
        var psi = new ProcessStartInfo
        {
            FileName = env.ScrcpyExePath,
            WorkingDirectory = env.AppDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in BuildVirtualWindowArguments(serial, pkg, title))
            psi.ArgumentList.Add(arg);

        try
        {
            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.Exited += (_, _) =>
            {
                List<string>? snap = null;
                var removed = false;
                lock (_recentsLock)
                {
                    if (_virtualAppWindows.TryGetValue(pkg, out var cur) && ReferenceEquals(cur, proc))
                    {
                        _virtualAppWindows.Remove(pkg);
                        removed = true;
                        _recentComponents.RemoveAll(x => x.StartsWith(pkg + "/", StringComparison.OrdinalIgnoreCase));
                        snap = [.. _recentComponents];
                    }
                }
                if (removed)
                {
                    try { proc.Dispose(); } catch { }
                    if (snap is not null)
                        RecentAppsChanged?.Invoke(this, snap);
                    _ = Task.Run(() => NotifyLauncherRecentSyncAsync(pkg));
                }
            };

            if (!proc.Start())
            {
                proc.Dispose();
                return;
            }
            _jobObject.TryAssignProcess(proc);
            lock (_recentsLock)
                _virtualAppWindows[pkg] = proc;

            _log.Info("Köprü", $"Pencere açıldı ({title}): {pkg} (PID: {proc.Id})");
            _ = BringProcessWindowToFrontAsync(proc);
        }
        catch (Exception ex)
        {
            _log.Warn("Köprü", $"Pencere açılamadı ({pkg}): {ex.Message}");
        }
    }

    public static (int X, int Y, int Width, int Height) ComputeVirtualFitRect(int clientOriginX, int clientOriginY, int clientWidth, int clientHeight)
    {
        // Leave exact room for DEX4U Launcher's bottom taskbar (~56-62px at 1080p) so it stays visible and clickable.
        var taskbarH = Math.Clamp((int)Math.Round(clientHeight * 0.056), 44, 72);
        var fitW = Math.Max(320, clientWidth);
        var fitH = Math.Max(260, clientHeight - taskbarH);
        return (clientOriginX, clientOriginY, fitW, fitH);
    }

    private static bool IsRectClose(NativeRect a, int x, int y, int w, int h, int tolerance = 18)
        => Math.Abs(a.Left - x) <= tolerance
            && Math.Abs(a.Top - y) <= tolerance
            && Math.Abs((a.Right - a.Left) - w) <= tolerance
            && Math.Abs((a.Bottom - a.Top) - h) <= tolerance;

    private async Task BringProcessWindowToFrontAsync(Process proc)
    {
        for (var i = 0; i < 40; i++)
        {
            try
            {
                if (proc.HasExited)
                    return;
                var hwnd = Views.VirtualDisplayNavBar.FindMainScrcpyWindow(proc.Id, out _);
                if (hwnd != IntPtr.Zero)
                {
                    if (IsIconic(hwnd))
                        ShowWindow(hwnd, SW_RESTORE);
                    else
                        ShowWindow(hwnd, SW_SHOW);
                    // Pulse TOPMOST -> NOTOPMOST so the new window always opens in front
                    // without locking itself above every app forever.
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetForegroundWindow(hwnd);
                    if (GetWindowRect(hwnd, out var initRect))
                    {
                        lock (_recentsLock)
                            _virtualCompactRects[hwnd] = initRect;
                    }
                    _ = MonitorVirtualMaximizeAsync(proc, hwnd);
                    return;
                }
            }
            catch
            {
                return;
            }
            await Task.Delay(150).ConfigureAwait(false);
        }
    }

    private async Task MonitorVirtualMaximizeAsync(Process proc, IntPtr hwnd)
    {
        try
        {
            NativeRect lastNormal = default;
            var hasLastNormal = false;
            var isFitActive = false;

            while (!proc.HasExited && _bridgeDisplayId is not null)
            {
                var mainProc = _activeProcess;
                var mainHwnd = IntPtr.Zero;
                try
                {
                    if (mainProc is not null && !mainProc.HasExited)
                        mainHwnd = Views.VirtualDisplayNavBar.FindMainScrcpyWindow(mainProc.Id, out _);
                }
                catch { }

                // Hide the Windows taskbar while a Pencere window is focused over fullscreen DEX4U Desktop,
                // and immediately restore it when leaving fullscreen or Alt-Tabbing to another Windows app.
                if (mainHwnd != IntPtr.Zero && IsWindowCoveringMonitor(mainHwnd) && IsOurDesktopForeground(mainProc))
                    HideWindowsTaskbarForMonitor(mainHwnd);
                else
                    RestoreWindowsTaskbar();

                if (!IsIconic(hwnd))
                {
                    if (IsZoomed(hwnd))
                    {
                        if (mainHwnd != IntPtr.Zero && GetClientRect(mainHwnd, out var mainClient))
                        {
                            var origin = new NativePoint { X = 0, Y = 0 };
                            if (ClientToScreen(mainHwnd, ref origin))
                            {
                                var fit = ComputeVirtualFitRect(
                                    origin.X,
                                    origin.Y,
                                    mainClient.Right - mainClient.Left,
                                    mainClient.Bottom - mainClient.Top);

                                ShowWindow(hwnd, SW_RESTORE);

                                if (isFitActive && hasLastNormal)
                                {
                                    NativeRect compact;
                                    lock (_recentsLock)
                                        compact = _virtualCompactRects.TryGetValue(hwnd, out var saved) ? saved : lastNormal;
                                    var cw = Math.Max(320, compact.Right - compact.Left);
                                    var ch = Math.Max(220, compact.Bottom - compact.Top);
                                    SetWindowPos(hwnd, HWND_TOP, compact.Left, compact.Top, cw, ch, SWP_SHOWWINDOW);
                                    isFitActive = false;
                                }
                                else
                                {
                                    if (hasLastNormal && !IsRectClose(lastNormal, fit.X, fit.Y, fit.Width, fit.Height))
                                    {
                                        lock (_recentsLock)
                                            _virtualCompactRects[hwnd] = lastNormal;
                                    }
                                    // Snap Pencere window cleanly to full width above DEX4U Launcher's taskbar.
                                    SetWindowPos(hwnd, HWND_TOP, fit.X, fit.Y, fit.Width, fit.Height, SWP_SHOWWINDOW);
                                    isFitActive = true;
                                }
                            }
                        }
                    }
                    else if (GetWindowRect(hwnd, out var curRect))
                    {
                        lastNormal = curRect;
                        hasLastNormal = true;
                        if (mainHwnd != IntPtr.Zero && GetClientRect(mainHwnd, out var mainClient))
                        {
                            var origin = new NativePoint { X = 0, Y = 0 };
                            if (ClientToScreen(mainHwnd, ref origin))
                            {
                                var fit = ComputeVirtualFitRect(
                                    origin.X,
                                    origin.Y,
                                    mainClient.Right - mainClient.Left,
                                    mainClient.Bottom - mainClient.Top);
                                isFitActive = IsRectClose(curRect, fit.X, fit.Y, fit.Width, fit.Height);
                            }
                        }
                    }
                }
                await Task.Delay(80).ConfigureAwait(false);
            }
        }
        catch
        {
        }
        finally
        {
            RestoreWindowsTaskbar();
            lock (_recentsLock)
                _virtualCompactRects.Remove(hwnd);
        }
    }

    public static bool ParseSupportsFreeform(int apiLevel, string? featuresOutput, string? enableFreeformSetting)
    {
        if (apiLevel < 35)
            return false;

        if (!string.IsNullOrWhiteSpace(featuresOutput)
            && featuresOutput.Contains("android.software.freeform_window_management", StringComparison.OrdinalIgnoreCase))
            return true;

        return string.Equals(enableFreeformSetting?.Trim(), "1", StringComparison.Ordinal);
    }

    private async Task ProbeFreeformSupportAsync(EnvironmentPaths env, string[] adbArgsPrefix, CancellationToken ct)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(env.AdbExePath))
                return;

            var sdkArgs = new List<string>(adbArgsPrefix) { "shell", "getprop", "ro.build.version.sdk" };
            var sdkRes = await ProcessRunner.RunAsync(env.AdbExePath, sdkArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
            if (!int.TryParse(sdkRes.StandardOutput.Trim(), out var apiLevel))
            {
                _bridgeSupportsFreeform = false;
                return;
            }

            _bridgeApiLevel = apiLevel;
            var windowModeAllowed = IsWindowModeAllowed(apiLevel);
            WindowModeAvailabilityChanged?.Invoke(this, windowModeAllowed);

            if (!windowModeAllowed)
            {
                _bridgeSupportsFreeform = false;
                _bridgeLaunchMode = BridgeLaunchMode.Fullscreen;
                BridgeLaunchModeChanged?.Invoke(this, BridgeLaunchMode.Fullscreen);
                _log.Info("Köprü", $"Android 15 altı cihaz algılandı (API {apiLevel}) — Pencere modu gizlendi, Tam Ekran kullanılacak.");
                return;
            }

            var featArgs = new List<string>(adbArgsPrefix) { "shell", "pm", "list", "features" };
            var featRes = await ProcessRunner.RunAsync(env.AdbExePath, featArgs, env.AppDirectory, 4000, ct).ConfigureAwait(false);

            var setArgs = new List<string>(adbArgsPrefix) { "shell", "settings", "get", "global", "enable_freeform_support" };
            var setRes = await ProcessRunner.RunAsync(env.AdbExePath, setArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);

            var supported = ParseSupportsFreeform(apiLevel, featRes.StandardOutput, setRes.StandardOutput);
            _bridgeSupportsFreeform = supported;
            FreeformModeChanged?.Invoke(this, supported);
            _log.Info("Köprü", supported
                ? $"Freeform pencere modu etkin (API {apiLevel}) — uygulamalar launcher üzerinde pencere olarak açılacak."
                : $"Freeform pencere modu bulunamadı (API {apiLevel}) — uygulamalar tam ekran açılacak.");
        }
        catch
        {
            _bridgeSupportsFreeform = false;
        }
    }

    public static bool ParseIsDeviceLocked(string? windowPolicyOutput, string? powerOutput)
    {
        if (!string.IsNullOrWhiteSpace(windowPolicyOutput))
        {
            if (Regex.IsMatch(windowPolicyOutput, @"\b(?:showing|isKeyguardShowing)\s*=\s*true\b", RegexOptions.IgnoreCase))
                return true;
        }

        if (!string.IsNullOrWhiteSpace(powerOutput))
        {
            if (Regex.IsMatch(powerOutput, @"\bmWakefulness\s*=\s*(?:Dozing|Asleep)\b", RegexOptions.IgnoreCase))
                return true;
        }

        return false;
    }

    public static async Task<bool> CheckDeviceLockedAsync(EnvironmentPaths env, string? deviceSerial, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(env.AdbExePath))
            return false;

        try
        {
            var args = new List<string>();
            if (!string.IsNullOrWhiteSpace(deviceSerial))
            {
                args.Add("-s");
                args.Add(deviceSerial.Trim());
            }
            args.Add("shell");
            args.Add("dumpsys window policy; dumpsys power");
            var res = await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 3500, ct).ConfigureAwait(false);
            if (!res.Succeeded)
                return false;
            return ParseIsDeviceLocked(res.StandardOutput, res.StandardOutput);
        }
        catch
        {
            return false;
        }
    }

    private async Task WarnIfDeviceLockedAsync(EnvironmentPaths env, string? deviceSerial, CancellationToken ct)
    {
        if (!await CheckDeviceLockedAsync(env, deviceSerial, ct).ConfigureAwait(false))
            return;

        _log.Warn(
            "Kilit Ekranı",
            LocalizationManager.Text(
                "Telefon kilit ekranında veya uyku modunda. Parola penceresiyle kilidi açabilir veya telefonun kilidini açabilirsiniz.",
                "Phone is locked or asleep. Use the unlock prompt or unlock your phone directly."));
    }

    public static string EscapeForInputText(string? password)
    {
        if (string.IsNullOrEmpty(password))
            return string.Empty;

        // Strip CR/LF to guarantee single-command input over stdin.
        var cleaned = password.Replace("\r", string.Empty).Replace("\n", string.Empty);
        // Android `input text` interprets spaces as %s.
        cleaned = cleaned.Replace(" ", "%s");
        // Single-quote shell escaping: ' -> '\''
        var escaped = cleaned.Replace("'", "'\\''");
        return $"'{escaped}'";
    }

    public static string BuildUnlockShellScript(string? password, bool wakeScreen = true)
    {
        var sb = new StringBuilder();
        if (wakeScreen)
        {
            sb.Append("input -d 0 keyevent 224\n");
            sb.Append("sleep 0.45\n");
        }
        sb.Append("wm dismiss-keyguard >/dev/null 2>&1 || input -d 0 keyevent 82\n");
        sb.Append("sleep 0.7\n");
        if (!string.IsNullOrEmpty(password))
        {
            // Explicitly target display 0 so keystrokes always hit the phone's lock-screen Bouncer,
            // never the active virtual display (#N) where DEX4U Desktop runs.
            sb.Append("input -d 0 text ");
            sb.Append(EscapeForInputText(password));
            sb.Append('\n');
            sb.Append("sleep 0.25\n");
            sb.Append("input -d 0 keyevent 66\n");
        }
        sb.Append("exit\n");
        return sb.ToString();
    }

    public async Task<(bool Unlocked, string? ErrorMessage)> UnlockDeviceAsync(
        string? password,
        bool turnOffScreenAfter,
        string shortcutMod,
        EnvironmentPaths? fallbackEnv = null,
        string? fallbackSerial = null,
        CancellationToken ct = default)
    {
        var env = _bridgeEnv ?? fallbackEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return (false, LocalizationManager.Text("ADB bulunamadı.", "ADB executable not found."));

        var adbPrefix = _bridgeAdbPrefix.Length > 0
            ? _bridgeAdbPrefix
            : (string.IsNullOrWhiteSpace(fallbackSerial) ? Array.Empty<string>() : ["-s", fallbackSerial.Trim()]);
        var serial = adbPrefix.Length > 1 ? adbPrefix[1] : null;

        try
        {
            var script = BuildUnlockShellScript(password, wakeScreen: true);
            var psi = new ProcessStartInfo
            {
                FileName = env.AdbExePath,
                WorkingDirectory = env.AppDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false)
            };
            foreach (var a in adbPrefix)
                psi.ArgumentList.Add(a);
            psi.ArgumentList.Add("shell");

            using (var proc = Process.Start(psi))
            {
                if (proc is null)
                    return (false, LocalizationManager.Text("ADB shell başlatılamadı.", "Could not start ADB shell."));

                await proc.StandardInput.WriteAsync(script.AsMemory(), ct).ConfigureAwait(false);
                await proc.StandardInput.FlushAsync(ct).ConfigureAwait(false);
                proc.StandardInput.Close();

                using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                waitCts.CancelAfter(8000);
                var outTask = proc.StandardOutput.ReadToEndAsync(waitCts.Token);
                var errTask = proc.StandardError.ReadToEndAsync(waitCts.Token);
                await proc.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
                try { _ = await outTask.ConfigureAwait(false); _ = await errTask.ConfigureAwait(false); } catch { }
            }

            await Task.Delay(900, ct).ConfigureAwait(false);
            var stillLocked = await CheckDeviceLockedAsync(env, serial, ct).ConfigureAwait(false);
            if (stillLocked)
            {
                return (false, LocalizationManager.Text(
                    "Kilit açılamadı. PIN/parolanızı kontrol edin (desen kilidi için telefondan çizin).",
                    "Could not unlock. Check your PIN/password (draw pattern directly on the phone)."));
            }

            _log.Success("Kilit Ekranı", LocalizationManager.Text(
                "Telefon kilidi açıldı.",
                "Phone unlocked."));

            if (turnOffScreenAfter)
            {
                await Task.Delay(250, ct).ConfigureAwait(false);
                TryTurnOffPhoneScreenViaScrcpy(shortcutMod);
            }

            return (true, null);
        }
        catch (OperationCanceledException)
        {
            return (false, LocalizationManager.Text("İşlem iptal edildi.", "Cancelled."));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public bool TryTurnOffPhoneScreenViaScrcpy(string? shortcutMod)
    {
        var proc = _activeProcess;
        if (proc is null || SafeHasExited(proc))
            return false;

        try
        {
            var hwnd = Views.VirtualDisplayNavBar.FindMainScrcpyWindow(proc.Id, out _);
            if (hwnd == IntPtr.Zero)
                return false;

            var modVk = ResolveShortcutModVk(shortcutMod);
            SetForegroundWindow(hwnd);
            Thread.Sleep(80);
            keybd_event(modVk, 0, 0, UIntPtr.Zero);
            keybd_event(VK_O, 0, 0, UIntPtr.Zero);
            Thread.Sleep(35);
            keybd_event(VK_O, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(modVk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            _log.Info("Kilit Ekranı", LocalizationManager.Text(
                "Telefon ekranı kapatıldı (cihaz kilitsiz ve uyanık kalır — açmak için MOD+Shift+O).",
                "Phone screen turned off (device remains unlocked — press MOD+Shift+O to turn on)."));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static byte ResolveShortcutModVk(string? shortcutMod) =>
        (shortcutMod?.Trim().ToLowerInvariant()) switch
        {
            "ralt" => VK_RMENU,
            "lctrl" => VK_LCONTROL,
            "rctrl" => VK_RCONTROL,
            "lsuper" => VK_LWIN,
            "rsuper" => VK_RWIN,
            _ => VK_LMENU
        };

    public static string? ExtractBridgeLaunchComponent(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"DEX4U_LAUNCH\s*:\s*([a-zA-Z0-9_.]+/[a-zA-Z0-9_.$]+)\s*$");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string BuildRemoteDownloadPath(string localFilePath)
    {
        var name = Path.GetFileName(localFilePath);
        if (string.IsNullOrWhiteSpace(name))
            name = "file.bin";
        return $"/sdcard/Download/{name}";
    }

    public async Task<(int Succeeded, int Failed, string? LastError)> PushFilesToDownloadsAsync(
        IReadOnlyList<string> filePaths,
        Action<int, int, string>? onProgress = null,
        CancellationToken ct = default)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return (0, filePaths.Count, LocalizationManager.Text("ADB bağlantısı hazır değil.", "ADB connection is not ready."));

        var succeeded = 0;
        var failed = 0;
        string? lastError = null;

        for (var i = 0; i < filePaths.Count; i++)
        {
            var localPath = filePaths[i];
            if (!File.Exists(localPath))
            {
                failed++;
                lastError = $"Dosya bulunamadı: {Path.GetFileName(localPath)}";
                continue;
            }

            var fileName = Path.GetFileName(localPath);
            var remotePath = BuildRemoteDownloadPath(localPath);
            onProgress?.Invoke(i + 1, filePaths.Count, fileName);

            try
            {
                var pushArgs = new List<string>(_bridgeAdbPrefix) { "push", localPath, remotePath };
                var res = await ProcessRunner.RunAsync(env.AdbExePath, pushArgs, env.AppDirectory, 120_000, ct).ConfigureAwait(false);
                if (!res.Succeeded)
                {
                    failed++;
                    lastError = res.CombinedOutput;
                    _log.Warn("Dosya Gönder", $"{fileName} gönderilemedi: {res.CombinedOutput}");
                    continue;
                }

                // Notify Android MediaStore so the file appears immediately in Downloads / Gallery / My Files.
                var scanUri = $"file://{remotePath}".Replace(" ", "%20").Replace("'", "'\\''");
                var scanArgs = new List<string>(_bridgeAdbPrefix)
                {
                    "shell",
                    $"am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d '{scanUri}' >/dev/null 2>&1"
                };
                await ProcessRunner.RunAsync(env.AdbExePath, scanArgs, env.AppDirectory, 4000, ct).ConfigureAwait(false);

                succeeded++;
                _log.Success("Dosya Gönder", $"İndirilenler klasörüne gönderildi: {remotePath}");
            }
            catch (Exception ex)
            {
                failed++;
                lastError = ex.Message;
                _log.Warn("Dosya Gönder", $"{fileName} gönderim hatası: {ex.Message}");
            }
        }

        return (succeeded, failed, lastError);
    }

    public async Task CaptureScreenshotAsync()
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        try
        {
            var picturesDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "DEX4U");
            Directory.CreateDirectory(picturesDir);
            var filePath = Path.Combine(picturesDir, $"DEX4U_{DateTime.Now:yyyyMMdd_HHmmss}.png");

            var psi = new ProcessStartInfo
            {
                FileName = env.AdbExePath,
                WorkingDirectory = env.AppDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var a in _bridgeAdbPrefix)
                psi.ArgumentList.Add(a);
            psi.ArgumentList.Add("exec-out");
            psi.ArgumentList.Add("screencap");
            psi.ArgumentList.Add("-p");
            if (!string.IsNullOrWhiteSpace(_bridgeDisplayId))
            {
                psi.ArgumentList.Add("-d");
                psi.ArgumentList.Add(_bridgeDisplayId);
            }

            using var proc = Process.Start(psi);
            if (proc is null) return;
            await using (var fs = File.Create(filePath))
            {
                await proc.StandardOutput.BaseStream.CopyToAsync(fs).ConfigureAwait(false);
            }
            await proc.WaitForExitAsync().ConfigureAwait(false);

            var size = new FileInfo(filePath).Length;
            if (size > 0)
                _log.Success("Ekran Görüntüsü", $"Kaydedildi: {filePath}");
            else
            {
                try { File.Delete(filePath); } catch { }
                _log.Warn("Ekran Görüntüsü", "Ekran görüntüsü alınamadı (boş çıktı).");
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Ekran Görüntüsü", $"Hata: {ex.Message}");
        }
    }

    private async Task SetSystemNightModeAsync(bool dark, CancellationToken ct)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var modeVal = dark ? "yes" : "no";
        var args = new List<string>(_bridgeAdbPrefix) { "shell", "cmd", "uimode", "night", modeVal };
        var res = await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 3500, ct).ConfigureAwait(false);
        if (res.Succeeded)
            _log.Info("Köprü", $"Android sistem teması güncellendi: {(dark ? "Koyu" : "Açık")}.");
        else
            _log.Warn("Köprü", $"Android sistem teması değiştirilemedi: {res.CombinedOutput}");
    }

    private async Task RunBridgeShellActionAsync(string shellCmd, string successLabel, CancellationToken ct)
    {
        var env = _bridgeEnv;
        if (env is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        var args = new List<string>(_bridgeAdbPrefix) { "shell", shellCmd };
        var res = await ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 4500, ct).ConfigureAwait(false);
        if (res.Succeeded)
            _log.Info("Köprü", successLabel);
        else
            _log.Warn("Köprü", $"{shellCmd} başarısız: {res.CombinedOutput}");
    }

    public static string? ExtractBridgeAction(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"DEX4U_ACTION\s*:\s*(BACK|HOME|RECENTS|SCREENSHOT|THEME_DARK|THEME_LIGHT|DATA_ON|DATA_OFF|USB_TETHER_ON|USB_TETHER_OFF|POWER_SAVE_ON|POWER_SAVE_OFF|LOCK_PHONE|PROMPT_UNLOCK)\s*$");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string? ExtractBridgeWidgetTapPackage(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"DEX4U_ACTION\s*:\s*WIDGET_TAP:([a-zA-Z0-9_.]+)\s*$");
        if (!m.Success)
            return null;
        var pkg = m.Groups[1].Value;
        return SettingsService.IsValidPackageName(pkg) ? pkg : null;
    }

    public static (string RootTaskId, string Component)? FindVisibleRootTaskOnDisplay(string? stackListOutput, string sourceDisplayId, string targetPackage)
    {
        if (string.IsNullOrWhiteSpace(stackListOutput) || string.IsNullOrWhiteSpace(sourceDisplayId) || string.IsNullOrWhiteSpace(targetPackage))
            return null;

        string? currentRootId = null;
        string? currentDisplayId = null;
        foreach (var raw in stackListOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Regex.Match(raw, @"^\s*(?:RootTask|Stack)\s+id=(\d+)\b.*\bdisplayId=(\d+)\b", RegexOptions.IgnoreCase);
            if (header.Success)
            {
                currentRootId = header.Groups[1].Value;
                currentDisplayId = header.Groups[2].Value;
                continue;
            }

            if (currentRootId is null || !string.Equals(currentDisplayId, sourceDisplayId, StringComparison.Ordinal))
                continue;

            if (!raw.Contains("visible=true", StringComparison.OrdinalIgnoreCase))
                continue;

            var task = Regex.Match(raw, @"\btaskId=\d+:\s*([a-zA-Z0-9_.]+/[a-zA-Z0-9_.$]+)\b");
            if (!task.Success)
                continue;

            var comp = task.Groups[1].Value;
            var pkg = comp.Split('/')[0];
            if (!string.Equals(pkg, targetPackage, StringComparison.OrdinalIgnoreCase))
                continue;

            // Prefer topActivity component when available (e.g. WidgetsProxyActivity -> actual target activity)
            var topMatch = Regex.Match(raw, @"topActivity=ComponentInfo\{([a-zA-Z0-9_.]+/[a-zA-Z0-9_.$]+)\}");
            var resolved = topMatch.Success ? topMatch.Groups[1].Value : comp;
            return (currentRootId, resolved);
        }

        return null;
    }

    public static (int Width, int Height)? ExtractDisplayBounds(string? stackListOutput, string displayId)
    {
        if (string.IsNullOrWhiteSpace(stackListOutput) || string.IsNullOrWhiteSpace(displayId))
            return null;

        var inTargetDisplay = false;
        foreach (var raw in stackListOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Regex.Match(raw, @"^\s*(?:RootTask|Stack)\s+id=\d+\b.*\bdisplayId=(\d+)\b", RegexOptions.IgnoreCase);
            if (header.Success)
            {
                inTargetDisplay = string.Equals(header.Groups[1].Value, displayId, StringComparison.Ordinal);
                continue;
            }

            if (!inTargetDisplay)
                continue;

            var maxMatch = Regex.Match(raw, @"mMaxBounds=Rect\(\s*0\s*,\s*0\s*-\s*(\d+)\s*,\s*(\d+)\s*\)", RegexOptions.IgnoreCase);
            if (maxMatch.Success
                && int.TryParse(maxMatch.Groups[1].Value, out var mw) && mw > 0
                && int.TryParse(maxMatch.Groups[2].Value, out var mh) && mh > 0)
            {
                return (mw, mh);
            }
        }

        // Fallback: use the largest RootTask header bounds on that display
        int bestW = 0, bestH = 0;
        foreach (var raw in stackListOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Regex.Match(raw, @"^\s*(?:RootTask|Stack)\s+id=\d+\b.*bounds=\[0,0\]\[(\d+),(\d+)\].*\bdisplayId=(\d+)\b", RegexOptions.IgnoreCase);
            if (header.Success
                && string.Equals(header.Groups[3].Value, displayId, StringComparison.Ordinal)
                && int.TryParse(header.Groups[1].Value, out var w)
                && int.TryParse(header.Groups[2].Value, out var h)
                && (long)w * h > (long)bestW * bestH)
            {
                bestW = w;
                bestH = h;
            }
        }

        return bestW > 0 && bestH > 0 ? (bestW, bestH) : null;
    }

    public static bool IsTaskFullscreenOnDisplay(string? stackListOutput, string displayId, string rootTaskId)
    {
        if (string.IsNullOrWhiteSpace(stackListOutput) || string.IsNullOrWhiteSpace(displayId) || string.IsNullOrWhiteSpace(rootTaskId))
            return false;

        var displayBounds = ExtractDisplayBounds(stackListOutput, displayId);
        var matchedRoot = false;
        var rootW = 0;
        var rootH = 0;
        var isFullscreenMode = false;

        foreach (var raw in stackListOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var header = Regex.Match(raw, @"^\s*(?:RootTask|Stack)\s+id=(\d+)\b.*\bdisplayId=(\d+)\b", RegexOptions.IgnoreCase);
            if (header.Success)
            {
                if (matchedRoot)
                    break;

                matchedRoot = string.Equals(header.Groups[1].Value, rootTaskId, StringComparison.Ordinal)
                    && string.Equals(header.Groups[2].Value, displayId, StringComparison.Ordinal);
                if (matchedRoot)
                {
                    var bm = Regex.Match(raw, @"bounds=\[0,0\]\[(\d+),(\d+)\]", RegexOptions.IgnoreCase);
                    if (bm.Success)
                    {
                        _ = int.TryParse(bm.Groups[1].Value, out rootW);
                        _ = int.TryParse(bm.Groups[2].Value, out rootH);
                    }
                }
                continue;
            }

            if (!matchedRoot)
                continue;

            if (raw.Contains("mWindowingMode=fullscreen", StringComparison.OrdinalIgnoreCase))
                isFullscreenMode = true;
            else if (raw.Contains("mWindowingMode=freeform", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        if (!matchedRoot || !isFullscreenMode)
            return false;

        if (displayBounds is { } db && rootW > 0 && rootH > 0)
            return rootW >= db.Width && rootH >= db.Height;

        return true;
    }

    private async Task RedirectWidgetLaunchToBridgeAsync(string pkg, CancellationToken ct)
    {
        var env = _bridgeEnv;
        var disp = _bridgeDisplayId;
        if (env is null || disp is null || string.IsNullOrWhiteSpace(env.AdbExePath))
            return;

        // Ignore DEX4U launcher itself and Google Search widget (Google widget already opens cleanly on virtual display)
        if (string.Equals(pkg, AndroidPackageService.Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase)
            || ShouldHideInsteadOfKill(pkg))
            return;

        // Briefly watch display #0 for the exact tapped widget's package becoming visible,
        // then move that task stack onto the DEX4U virtual display and force true fullscreen.
        for (var attempt = 0; attempt < 10 && !ct.IsCancellationRequested; attempt++)
        {
            await Task.Delay(attempt == 0 ? 220 : 250, ct).ConfigureAwait(false);
            var listArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "stack", "list" };
            var listRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
            var found = FindVisibleRootTaskOnDisplay(listRes.StandardOutput, "0", pkg);
            if (found is null)
                continue;

            var rootId = found.Value.RootTaskId;
            var moveArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "display", "move-stack", rootId, disp };
            var moveRes = await ProcessRunner.RunAsync(env.AdbExePath, moveArgs, env.AppDirectory, 4000, ct).ConfigureAwait(false);
            if (!moveRes.Succeeded)
            {
                _log.Warn("Köprü", $"Widget uygulaması taşınamadı ({pkg}, stack #{rootId}): {moveRes.CombinedOutput}");
                return;
            }

            // Force moved portrait/phone task to be resizeable and unlock orientation on the virtual display.
            var resizeArgs = new List<string>(_bridgeAdbPrefix) { "shell", "am", "task", "resizeable", rootId, "2" };
            await ProcessRunner.RunAsync(env.AdbExePath, resizeArgs, env.AppDirectory, 2500, ct).ConfigureAwait(false);

            var ignArgs = new List<string>(_bridgeAdbPrefix) { "shell", "wm", "set-ignore-orientation-request", "-d", disp, "true" };
            await ProcessRunner.RunAsync(env.AdbExePath, ignArgs, env.AppDirectory, 2500, ct).ConfigureAwait(false);

            string? resolvedLauncherComp = null;
            var recentComp = found.Value.Component;

            if (_bridgeLaunchMode == BridgeLaunchMode.Fullscreen)
            {
                await Task.Delay(120, ct).ConfigureAwait(false);
                var isFullscreen = false;

                // Try the exact topActivity first only if it doesn't look like a transient proxy activity
                // (preserves deep-linked screens like search when exported).
                var topComp = found.Value.Component;
                if (!topComp.Contains("Proxy", StringComparison.OrdinalIgnoreCase))
                {
                    var fsTopArgs = new List<string>(_bridgeAdbPrefix)
                    {
                        "shell", "am", "start", "--display", disp, "--windowingMode", "1", "-n", $"'{topComp}'"
                    };
                    var fsTopRes = await ProcessRunner.RunAsync(env.AdbExePath, fsTopArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                    var topOk = fsTopRes.Succeeded
                        && !fsTopRes.CombinedOutput.Contains("SecurityException", StringComparison.OrdinalIgnoreCase)
                        && !fsTopRes.CombinedOutput.Contains("Error:", StringComparison.OrdinalIgnoreCase);
                    if (topOk)
                    {
                        await Task.Delay(160, ct).ConfigureAwait(false);
                        var checkRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                        isFullscreen = IsTaskFullscreenOnDisplay(checkRes.StandardOutput, disp, rootId);
                    }
                }

                // If topActivity was unexported (e.g. Spotify NowPlayingActivity -> SecurityException) or stayed freeform,
                // invoke the package's exported launcher activity with --windowingMode 1 to flip MIUI/Android 12 into true fullscreen.
                if (!isFullscreen)
                {
                    var resolveArgs = new List<string>(_bridgeAdbPrefix) { "shell", "cmd", "package", "resolve-activity", "--brief", pkg };
                    var resolveRes = await ProcessRunner.RunAsync(env.AdbExePath, resolveArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                    resolvedLauncherComp = ExtractResolvedComponent(resolveRes.StandardOutput);
                    if (!string.IsNullOrWhiteSpace(resolvedLauncherComp))
                    {
                        recentComp = resolvedLauncherComp;
                        var fsArgs = new List<string>(_bridgeAdbPrefix)
                        {
                            "shell", "am", "start", "--display", disp, "--windowingMode", "1", "-n", $"'{resolvedLauncherComp}'"
                        };
                        var fsRes = await ProcessRunner.RunAsync(env.AdbExePath, fsArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                        await Task.Delay(180, ct).ConfigureAwait(false);
                        var checkRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                        isFullscreen = IsTaskFullscreenOnDisplay(checkRes.StandardOutput, disp, rootId);

                        // Final fallback: force explicit virtual display bounds if windowing mode/bounds still lag.
                        if (!isFullscreen)
                        {
                            var dispBounds = ExtractDisplayBounds(checkRes.StandardOutput, disp);
                            if (dispBounds is { } db)
                            {
                                var rszBoundsArgs = new List<string>(_bridgeAdbPrefix)
                                {
                                    "shell", "am", "task", "resize", rootId, "0", "0", db.Width.ToString(), db.Height.ToString()
                                };
                                await ProcessRunner.RunAsync(env.AdbExePath, rszBoundsArgs, env.AppDirectory, 2500, ct).ConfigureAwait(false);
                                await Task.Delay(120, ct).ConfigureAwait(false);
                                await ProcessRunner.RunAsync(env.AdbExePath, fsArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                                var finalRes = await ProcessRunner.RunAsync(env.AdbExePath, listArgs, env.AppDirectory, 3000, ct).ConfigureAwait(false);
                                isFullscreen = IsTaskFullscreenOnDisplay(finalRes.StandardOutput, disp, rootId);
                            }
                        }

                        if (!fsRes.Succeeded && !isFullscreen)
                            _log.Warn("Köprü", $"Tam ekran zorlama uyarısı ({pkg}): {fsRes.CombinedOutput}");
                    }
                }
            }

            _log.Info("Köprü", $"Widget uygulaması tam ekran olarak DEX4U ekranına taşındı (display #{disp}): {pkg}");
            List<string> snapshot;
            lock (_recentsLock)
            {
                _recentComponents.RemoveAll(x => x.StartsWith(pkg + "/", StringComparison.OrdinalIgnoreCase));
                _recentComponents.Insert(0, recentComp);
                if (_recentComponents.Count > 8)
                    _recentComponents.RemoveAt(_recentComponents.Count - 1);
                snapshot = [.. _recentComponents];
            }
            RecentAppsChanged?.Invoke(this, snapshot);
            return;
        }
    }

    public static string? ExtractBridgeHidePackage(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"DEX4U_ACTION\s*:\s*HIDE:([a-zA-Z0-9_.]+)\s*$");
        if (!m.Success)
            return null;
        var pkg = m.Groups[1].Value;
        return SettingsService.IsValidPackageName(pkg) ? pkg : null;
    }

    public static string? ExtractBridgeKillPackage(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"DEX4U_ACTION\s*:\s*KILL:([a-zA-Z0-9_.]+)\s*$");
        if (!m.Success)
            return null;
        var pkg = m.Groups[1].Value;
        return SettingsService.IsValidPackageName(pkg) ? pkg : null;
    }

    public static string? ExtractNewDisplayId(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;
        var m = Regex.Match(line, @"New display:.*?\(id=(\d+)\)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string? ExtractResolvedComponent(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;
        string? last = null;
        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Contains('/') && !line.Contains(' ') && Regex.IsMatch(line, @"^[a-zA-Z0-9_.]+/[a-zA-Z0-9_.$]+$"))
                last = line;
        }
        return last;
    }

    private void ClassifyAndLog(string source, string line)
    {
        if (line.StartsWith("[ERROR]", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
        {
            _log.Error(source, line);
        }
        else if (line.StartsWith("[WARNING]", StringComparison.OrdinalIgnoreCase) ||
                 line.StartsWith("WARN:", StringComparison.OrdinalIgnoreCase))
        {
            _log.Warn(source, line);
        }
        else
        {
            _log.Info(source, line);
        }
    }

    private static bool HasExternalScrcpyProcess(out int pid)
    {
        pid = 0;
        try
        {
            var running = Process.GetProcessesByName("scrcpy");
            if (running.Length > 0)
            {
                pid = running[0].Id;
                foreach (var p in running)
                    p.Dispose();
                return true;
            }
        }
        catch
        {
            // Ignore process enumeration permission errors.
        }
        return false;
    }

    private int? TryGetActivePid() => _activeProcess is null ? null : SafeGetPid(_activeProcess);

    private static bool SafeHasExited(Process p)
    {
        try { return p.HasExited; }
        catch { return true; }
    }

    private static int? SafeGetPid(Process p)
    {
        try { return p.Id; }
        catch { return null; }
    }

    private void RaiseState(ScrcpySessionState state, LaunchModeInfo? activeMode, int? pid, string statusText, int? exitCode = null)
    {
        State = state;
        ActiveMode = activeMode;
        StateChanged?.Invoke(this, new SessionStateChangedEventArgs
        {
            State = state,
            ActiveMode = activeMode,
            ProcessId = pid,
            StatusText = statusText,
            LastExitCode = exitCode
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ShutdownImmediately();
        _sessionCts?.Dispose();
        _jobObject.Dispose();
        _lifecycleLock.Dispose();
    }
}
