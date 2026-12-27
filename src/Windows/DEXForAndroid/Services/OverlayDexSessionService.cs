using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

/// <summary>
/// Native C# port of DEX-KONTROL-UYANIK.ps1:
/// creates an external/secure simulated overlay display via ADB, discovers its display-id from scrcpy --list-displays,
/// runs scrcpy with UHID + --keep-active + --stay-awake, and ALWAYS removes overlay_display_devices on stop/exit/error.
/// </summary>
public sealed partial class OverlayDexSessionService : IDisposable
{
    private readonly LogService _log;
    private readonly JobObjectManager _jobObject = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Process? _activeProcess;
    private CancellationTokenSource? _sessionCts;
    private volatile bool _stopRequested;
    private volatile bool _overlayEnabledByUs;
    private string? _lastAdbPath;
    private string? _lastWorkDir;
    private string? _lastSerial;
    private bool _disposed;

    public bool IsRunning => _activeProcess is not null || _sessionCts is not null;

    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    public OverlayDexSessionService(LogService log)
    {
        _log = log;
    }

    public static string? ExtractExternalDisplayId(string displayOutput)
    {
        if (string.IsNullOrWhiteSpace(displayOutput))
            return null;

        var matches = ExternalDisplayRegex().Matches(displayOutput);
        if (matches.Count == 1)
            return matches[0].Groups[1].Value;

        if (matches.Count > 1)
        {
            string? selected = null;
            foreach (Match candidate in matches)
            {
                if (OverlayNameRegex().IsMatch(candidate.Groups[3].Value))
                    selected = candidate.Groups[1].Value;
            }
            return selected;
        }

        return null;
    }

    public static string[] BuildOverlayScrcpyArguments(
        string displayId,
        int bitrateMbps,
        string shortcutMod,
        int audioBufferMs = 120,
        int audioOutputBufferMs = 20,
        string audioCodec = "opus",
        int audioBitRateKbps = 192)
    {
        var safeShortcut = SettingsService.IsValidShortcutMod(shortcutMod) ? shortcutMod : "lalt";
        var safeBitrate = bitrateMbps is 5 or 10 or 16 ? bitrateMbps : 16;
        var safeCodec = SettingsService.NormalizeAudioCodec(audioCodec);
        var safeBuf = audioBufferMs is >= 50 and <= 500 ? audioBufferMs : 120;
        var safeOutBuf = audioOutputBufferMs is >= 10 and <= 60 ? audioOutputBufferMs : 20;
        var safeAudioKbps = audioBitRateKbps is 128 or 192 or 256 or 320 ? audioBitRateKbps : 192;

        var args = new List<string>
        {
            $"--display-id={displayId}",
            "--mouse=uhid",
            "--keyboard=uhid",
            $"--shortcut-mod={safeShortcut}",
            "-b",
            $"{safeBitrate}M",
            "--keep-active",
            "--stay-awake",
            $"--audio-codec={safeCodec}",
            $"--audio-buffer={safeBuf}",
            $"--audio-output-buffer={safeOutBuf}"
        };
        if (safeCodec is "opus" or "aac")
            args.Add($"--audio-bit-rate={safeAudioKbps}K");
        return args.ToArray();
    }

    public async Task<bool> StartAsync(
        OverlayDisplayProfile profile,
        int? customDpi,
        AppSettings settings,
        EnvironmentPaths env,
        DeviceInfo device)
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (string.IsNullOrWhiteSpace(env.AdbExePath))
            {
                _log.Error("Uyanık DeX", "adb.exe bulunamadı. scrcpy klasörünü kontrol edin.");
                RaiseState(ScrcpySessionState.Error, "adb.exe bulunamadı");
                return false;
            }

            if (string.IsNullOrWhiteSpace(env.ScrcpyExePath))
            {
                _log.Error("Uyanık DeX", "scrcpy.exe bulunamadı. Önce güncel resmî scrcpy paketini kurun.");
                RaiseState(ScrcpySessionState.Error, "scrcpy.exe bulunamadı");
                return false;
            }

            if (HasExternalScrcpyProcess(out var externalPid))
            {
                _log.Warn("Uyanık DeX", $"Halihazırda çalışan bir scrcpy.exe süreci var (PID: {externalPid}). Çift başlatma engellendi.");
                RaiseState(ScrcpySessionState.Error, $"Harici scrcpy çalışıyor (PID: {externalPid})");
                return false;
            }

            _stopRequested = false;
            _overlayEnabledByUs = false;
            _lastAdbPath = env.AdbExePath;
            _lastWorkDir = env.ScrcpyDirectory ?? env.AppDirectory;
            _lastSerial = device.IsConnected ? device.Serial : null;

            _sessionCts?.Dispose();
            _sessionCts = new CancellationTokenSource();
            var ct = _sessionCts.Token;

            _ = Task.Run(() => RunOverlayWorkflowAsync(profile, customDpi, settings.Clone(), env, ct), ct);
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
            if (proc is not null)
            {
                RaiseState(ScrcpySessionState.Stopping, "Uyanık DeX durduruluyor...", SafeGetPid(proc));
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                        using var waitCts = new CancellationTokenSource(4000);
                        await proc.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    _log.Warn("Uyanık DeX", $"Süreç kapatma uyarısı: {ex.Message}");
                }
                finally
                {
                    proc.Dispose();
                    _activeProcess = null;
                }
            }

            await CleanupOverlayAsync().ConfigureAwait(false);
            _sessionCts?.Dispose();
            _sessionCts = null;
            RaiseState(ScrcpySessionState.Idle, "Durduruldu");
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
            catch { }
            finally
            {
                proc.Dispose();
                _activeProcess = null;
            }
        }

        if (_overlayEnabledByUs && !string.IsNullOrWhiteSpace(_lastAdbPath))
        {
            try
            {
                // Synchronous best-effort overlay cleanup so the phone isn't left with a simulated display
                var args = BuildAdbArgs(_lastSerial, ["shell", "settings", "delete", "global", "overlay_display_devices"]);
                var psi = new ProcessStartInfo
                {
                    FileName = _lastAdbPath,
                    WorkingDirectory = _lastWorkDir ?? AppContext.BaseDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var cleanupProc = Process.Start(psi);
                cleanupProc?.WaitForExit(2500);
                _overlayEnabledByUs = false;
            }
            catch { }
        }
    }

    private async Task RunOverlayWorkflowAsync(
        OverlayDisplayProfile profile,
        int? customDpi,
        AppSettings settings,
        EnvironmentPaths env,
        CancellationToken ct)
    {
        var adbPath = env.AdbExePath!;
        var scrcpyPath = env.ScrcpyExePath!;
        var workDir = env.ScrcpyDirectory ?? env.AppDirectory;
        var appliedDpi = customDpi ?? profile.DefaultDpi;
        var overlaySetting = profile.BuildOverlaySetting(customDpi);
        var profileLabel = $"{profile.Name} ({profile.Resolution} / {appliedDpi} DPI)";

        try
        {
            RaiseState(ScrcpySessionState.Starting, $"Simüle ekran hazırlanıyor: {profileLabel}");
            _log.Process("DeX", $"Seçilen profil: {profileLabel}");

            await ProcessRunner.RunAsync(adbPath, ["start-server"], workDir, 6000, ct).ConfigureAwait(false);

            var stateRes = await ProcessRunner.RunAsync(adbPath, BuildAdbArgs(_lastSerial, ["get-state"]), workDir, 5000, ct).ConfigureAwait(false);
            if (!stateRes.Succeeded || !stateRes.StandardOutput.Trim().Equals("device", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Cihaz ADB ile bağlı değil veya USB hata ayıklama izni verilmemiş.");
            }

            if (await ScrcpyProcessManager.CheckDeviceLockedAsync(env, _lastSerial, ct).ConfigureAwait(false))
            {
                _log.Warn(
                    "Kilit Ekranı",
                    LocalizationManager.Text(
                        "Telefon kilit ekranında veya uyku modunda. Tıklamaların ve DeX ekranının düzgün çalışması için telefonun kilidini açın.",
                        "Phone is locked or asleep. Please unlock your phone for clicks and DeX to work properly."));
            }

            // Clean previous overlay
            await ProcessRunner.RunAsync(adbPath, BuildAdbArgs(_lastSerial, ["shell", "settings", "delete", "global", "overlay_display_devices"]), workDir, 5000, ct).ConfigureAwait(false);

            _log.Info("Uyanık DeX", $"Harici-güvenli simüle ekran oluşturuluyor: {overlaySetting}");
            var putRes = await ProcessRunner.RunAsync(
                adbPath,
                BuildAdbArgs(_lastSerial, ["shell", $"settings put global overlay_display_devices '{overlaySetting}'"]),
                workDir,
                5000,
                ct).ConfigureAwait(false);

            if (!putRes.Succeeded)
                throw new InvalidOperationException($"Simüle ekran profili Android'e yazılamadı. {putRes.CombinedOutput}");

            _overlayEnabledByUs = true;

            var verifyRes = await ProcessRunner.RunAsync(
                adbPath,
                BuildAdbArgs(_lastSerial, ["shell", "settings", "get", "global", "overlay_display_devices"]),
                workDir,
                5000,
                ct).ConfigureAwait(false);

            var appliedValue = verifyRes.StandardOutput.Trim();
            if (!appliedValue.Equals(overlaySetting, StringComparison.Ordinal))
                throw new InvalidOperationException($"Profil ayarı doğrulanamadı. Beklenen: {overlaySetting} / Gelen: {appliedValue}");

            _log.Success("Uyanık DeX", "Simüle ekran profili doğrulandı. scrcpy ekran listesi bekleniyor...");

            string? displayId = null;
            var lastDisplayList = string.Empty;
            for (var attempt = 1; attempt <= 15; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                var listRes = await ProcessRunner.RunAsync(scrcpyPath, ["--list-displays"], workDir, 8000, ct).ConfigureAwait(false);
                lastDisplayList = listRes.CombinedOutput;
                displayId = ExtractExternalDisplayId(lastDisplayList);
                if (!string.IsNullOrWhiteSpace(displayId))
                    break;

                await Task.Delay(1000, ct).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(displayId))
            {
                _log.Warn("Uyanık DeX", $"scrcpy ekran listesi:\n{lastDisplayList}");
                throw new InvalidOperationException("Harici simüle ekran scrcpy listesinde bulunamadı veya ayırt edilemedi.");
            }

            _log.Success("Uyanık DeX", $"Harici ekran Display ID bulundu: {displayId}");

            var shortcut = string.IsNullOrWhiteSpace(settings.OverlayShortcutMod) ? "lalt" : settings.OverlayShortcutMod;
            var scrcpyArgs = BuildOverlayScrcpyArguments(
                displayId,
                settings.BitrateMbps,
                shortcut,
                settings.AudioBufferMs,
                settings.AudioOutputBufferMs,
                settings.AudioCodec,
                settings.AudioBitRateKbps);
            _log.Process("Uyanık DeX", $"scrcpy başlatılıyor: scrcpy.exe {string.Join(' ', scrcpyArgs)}");
            _log.Info("Uyanık DeX", $"İpucu: Fare/Klavye UHID | Kısayol: {shortcut} | Ekranı uyandırma: {shortcut.ToUpperInvariant()} + Shift + O (veya sağ tık).");

            var psi = new ProcessStartInfo
            {
                FileName = scrcpyPath,
                WorkingDirectory = workDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var arg in scrcpyArgs)
                psi.ArgumentList.Add(arg);

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    LogScrcpyLine(e.Data, defaultError: false);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    LogScrcpyLine(e.Data, defaultError: true);
            };

            if (!process.Start())
                throw new InvalidOperationException("scrcpy süreci başlatılamadı.");

            _jobObject.TryAssignProcess(process);
            _activeProcess = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            RaiseState(ScrcpySessionState.Running, $"DeX çalışıyor ({profile.Resolution})", SafeGetPid(process));

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            process.WaitForExit();

            var rc = process.ExitCode;
            if (_stopRequested)
            {
                RaiseState(ScrcpySessionState.Idle, "Durduruldu", null, rc);
            }
            else if (rc == 0)
            {
                _log.Info("Uyanık DeX", "Oturum normal şekilde kapatıldı (çıkış kodu: 0).");
                RaiseState(ScrcpySessionState.Idle, "Hazır", null, 0);
            }
            else
            {
                _log.Error("Uyanık DeX", $"Oturum hata ile kapandı (çıkış kodu: {rc}).");
                RaiseState(ScrcpySessionState.Error, $"Hata ile kapandı (Kod: {rc})", null, rc);
            }
        }
        catch (OperationCanceledException)
        {
            if (!_stopRequested)
                RaiseState(ScrcpySessionState.Idle, "İptal edildi");
        }
        catch (Exception ex)
        {
            _log.Error("Uyanık DeX", ex.Message);
            RaiseState(ScrcpySessionState.Error, ex.Message);
        }
        finally
        {
            _activeProcess = null;
            await CleanupOverlayAsync().ConfigureAwait(false);
            _sessionCts?.Dispose();
            _sessionCts = null;
        }
    }

    private async Task CleanupOverlayAsync()
    {
        if (!_overlayEnabledByUs || string.IsNullOrWhiteSpace(_lastAdbPath))
            return;

        _overlayEnabledByUs = false;
        try
        {
            _log.Info("Uyanık DeX", "Simüle ekran temizleniyor (overlay_display_devices siliniyor)...");
            await ProcessRunner.RunAsync(
                _lastAdbPath,
                BuildAdbArgs(_lastSerial, ["shell", "settings", "delete", "global", "overlay_display_devices"]),
                _lastWorkDir,
                5000).ConfigureAwait(false);
            _log.Success("Uyanık DeX", "Simüle ekran temizlendi.");
        }
        catch (Exception ex)
        {
            _log.Warn("Uyanık DeX", $"Simüle ekran temizleme uyarısı: {ex.Message}");
        }
    }

    private void LogScrcpyLine(string line, bool defaultError)
    {
        if (line.Contains("WARN:", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("[WARNING]", StringComparison.OrdinalIgnoreCase))
            _log.Warn("scrcpy", line);
        else if (line.Contains("INFO:", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("file pushed", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("files pushed", StringComparison.OrdinalIgnoreCase))
            _log.Info("scrcpy", line);
        else if (line.Contains("ERROR:", StringComparison.OrdinalIgnoreCase) ||
                 line.StartsWith("[ERROR]", StringComparison.OrdinalIgnoreCase) ||
                 defaultError)
            _log.Error("scrcpy", line);
        else
            _log.Info("scrcpy", line);
    }

    private static string[] BuildAdbArgs(string? serial, string[] tail)
    {
        if (string.IsNullOrWhiteSpace(serial))
            return tail;
        var list = new string[tail.Length + 2];
        list[0] = "-s";
        list[1] = serial;
        Array.Copy(tail, 0, list, 2, tail.Length);
        return list;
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
                foreach (var p in running) p.Dispose();
                return true;
            }
        }
        catch { }
        return false;
    }

    private static int? SafeGetPid(Process p)
    {
        try { return p.Id; } catch { return null; }
    }

    private void RaiseState(ScrcpySessionState state, string statusText, int? pid = null, int? exitCode = null)
    {
        var overlayMode = new LaunchModeInfo
        {
            Id = 6,
            Title = "DeX",
            ShortTitle = "DeX",
            UsesOverlayDex = true
        };

        StateChanged?.Invoke(this, new SessionStateChangedEventArgs
        {
            State = state,
            ActiveMode = state is ScrcpySessionState.Idle or ScrcpySessionState.Error ? null : overlayMode,
            ProcessId = pid,
            StatusText = statusText,
            LastExitCode = exitCode
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ShutdownImmediately();
        _sessionCts?.Dispose();
        _jobObject.Dispose();
        _lifecycleLock.Dispose();
    }

    [GeneratedRegex(@"(?m)^\s*--display-id=(\d+)\s+\(([^\r\n]*,\s*external,\s*""([^""]*)""\s*\))")]
    private static partial Regex ExternalDisplayRegex();

    [GeneratedRegex(@"Yer Paylasimi|Yer Paylaşımı|Overlay", RegexOptions.IgnoreCase)]
    private static partial Regex OverlayNameRegex();
}
