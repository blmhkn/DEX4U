namespace DEXForAndroid.Models;

public enum ExecutableSource
{
    Missing,
    Local,
    Path,
    WinGetPackage
}

public sealed class EnvironmentPaths
{
    public string AppDirectory { get; init; } = string.Empty;
    public string BatchFilePath { get; init; } = string.Empty;
    public bool BatchExists { get; init; }
    public string LocalScrcpyDirectory { get; init; } = string.Empty;
    public string LocalScrcpyExePath { get; init; } = string.Empty;
    public string? ScrcpyExePath { get; init; }
    public string? ScrcpyDirectory { get; init; }
    public ExecutableSource ScrcpySource { get; init; }
    public bool ScrcpyIsShim { get; init; }
    public string? Sdl3Path { get; init; }
    public bool Sdl3Exists { get; init; }
    public string? AdbExePath { get; init; }
    public ExecutableSource AdbSource { get; init; }
    public string SettingsFilePath { get; init; } = string.Empty;
    public string? AwakeBatchPath { get; init; }
    public string? AwakeScriptPath { get; init; }
    public bool AwakeScriptsExist => !string.IsNullOrWhiteSpace(AwakeBatchPath) && !string.IsNullOrWhiteSpace(AwakeScriptPath);

    public string ScrcpySourceLabel => ScrcpySource switch
    {
        ExecutableSource.Local => "Yerel (./scrcpy)",
        ExecutableSource.WinGetPackage => "WinGet Paketi",
        ExecutableSource.Path => "Sistem PATH",
        _ => "Bulunamadı"
    };
}

public sealed class ScrcpyCapabilities
{
    public bool IsRunnable { get; init; }
    public string Version { get; init; } = "Bulunamadı";
    public string RawVersionOutput { get; init; } = string.Empty;
    public bool SupportsNewDisplay { get; init; }
    public bool SupportsVdDesktopMode { get; init; }
    public bool SupportsKeepActive { get; init; }
    public bool SupportsUhidMouse { get; init; }
    public bool SupportsUhidKeyboard { get; init; }
    public bool SupportsShortcutMod { get; init; }
    public string? ErrorMessage { get; init; }
}

public enum ScrcpySessionState
{
    Idle,
    Starting,
    Running,
    Retrying,
    Stopping,
    Error
}
