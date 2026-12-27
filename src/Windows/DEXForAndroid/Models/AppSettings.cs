namespace DEXForAndroid.Models;

public sealed class AppSettings
{
    public string Resolution { get; set; } = "1920x1080";
    public int Dpi { get; set; } = 200;
    public int BitrateMbps { get; set; } = 16;
    public int AudioBufferMs { get; set; } = 120;
    public int AudioOutputBufferMs { get; set; } = 20;
    public string AudioCodec { get; set; } = "opus";
    public int AudioBitRateKbps { get; set; } = 192;
    public int DefaultMode { get; set; } = 6;
    public string ShortcutMod { get; set; } = "lalt";
    public bool AutoDetectDevice { get; set; } = true;
    public bool AutoInstallScrcpyIfMissing { get; set; } = true;
    public bool RetryOnConnectionError { get; set; } = false;
    public int MaxRetryCount { get; set; } = 2;
    public bool LaunchViaBatch { get; set; } = true;
    public string Theme { get; set; } = "System";
    public string Language { get; set; } = "auto";
    public int OverlayProfileId { get; set; } = 3;
    public bool OverlayUseCustomDpi { get; set; } = false;
    public int OverlayCustomDpi { get; set; } = 320;
    public string OverlayShortcutMod { get; set; } = "lalt";
    public string VirtualDisplayStartApp { get; set; } = string.Empty;
    public bool TurnOffPhoneScreen { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = false;
    public bool MinimizeToTrayOnMinimize { get; set; } = false;
    public bool ConfirmBeforeExit { get; set; } = true;
    public List<string> RamBoostExclusions { get; set; } = ["com.google.android.googlequicksearchbox"];

    public string FormatResolutionArg() => $"{Resolution}/{Dpi}";
    public string FormatBitrateArg() => $"{BitrateMbps}M";

    public AppSettings Clone() => new()
    {
        Resolution = Resolution,
        Dpi = Dpi,
        BitrateMbps = BitrateMbps,
        AudioBufferMs = AudioBufferMs,
        AudioOutputBufferMs = AudioOutputBufferMs,
        AudioCodec = AudioCodec,
        AudioBitRateKbps = AudioBitRateKbps,
        DefaultMode = DefaultMode,
        ShortcutMod = ShortcutMod,
        AutoDetectDevice = AutoDetectDevice,
        AutoInstallScrcpyIfMissing = AutoInstallScrcpyIfMissing,
        RetryOnConnectionError = RetryOnConnectionError,
        MaxRetryCount = MaxRetryCount,
        LaunchViaBatch = LaunchViaBatch,
        Theme = Theme,
        Language = Language,
        OverlayProfileId = OverlayProfileId,
        OverlayUseCustomDpi = OverlayUseCustomDpi,
        OverlayCustomDpi = OverlayCustomDpi,
        OverlayShortcutMod = OverlayShortcutMod,
        VirtualDisplayStartApp = VirtualDisplayStartApp,
        TurnOffPhoneScreen = TurnOffPhoneScreen,
        StartWithWindows = StartWithWindows,
        StartMinimizedToTray = StartMinimizedToTray,
        MinimizeToTrayOnClose = MinimizeToTrayOnClose,
        MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimize,
        ConfirmBeforeExit = ConfirmBeforeExit,
        RamBoostExclusions = RamBoostExclusions is null ? [] : [.. RamBoostExclusions]
    };
}
