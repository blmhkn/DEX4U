namespace DEXForAndroid.Models;

public sealed class LaunchModeInfo
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ShortTitle { get; init; } = string.Empty;
    public string Badge { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string ResolutionNote { get; init; } = string.Empty;
    public string InputNote { get; init; } = string.Empty;
    public bool UsesCustomResolution { get; init; }
    public bool UsesFixedResolution1610 { get; init; }
    public bool RequiresNewDisplay { get; init; }
    public bool UsesDesktopMode { get; init; }
    public bool UsesOverlayDex { get; init; }
    public bool UsesDex4uLauncher { get; init; }
    public bool IsExperimental { get; init; }
    public bool UsesUhid { get; init; }
    public bool UsesDefaultScrcpyOnly { get; init; }

    public override string ToString() => Title;

    public string[] BuildScrcpyArguments(AppSettings settings)
    {
        var args = new List<string>();

        if (!UsesDefaultScrcpyOnly)
        {
            if (UsesFixedResolution1610)
            {
                args.Add("--new-display=1920x1200/200");
            }
            else if (UsesCustomResolution)
            {
                args.Add($"--new-display={settings.FormatResolutionArg()}");
            }

            if (UsesDesktopMode)
                args.Add("--vd-desktop-mode");

            if (UsesUhid)
            {
                if (UsesDex4uLauncher)
                {
                    // Dedicated DEX4U Desktop mode: free PC cursor (--mouse=sdk) + forward right-click for desktop context menu
                    args.Add("--mouse=sdk");
                    args.Add("--mouse-bind=++++:++++");
                }
                else
                {
                    args.Add("--mouse=uhid");
                }
                args.Add("--keyboard=uhid");
                args.Add($"--shortcut-mod={settings.ShortcutMod}");
                args.Add("-b");
                args.Add(settings.FormatBitrateArg());
                args.Add("--keep-active");
                if (UsesDex4uLauncher)
                {
                    args.Add("--stay-awake");
                    if (settings.TurnOffPhoneScreen)
                        args.Add("--turn-screen-off");
                    // Prevent phone's system home screen / Samsung DeX taskbar / app switcher from appearing in fullscreen too.
                    args.Add("--no-vd-system-decorations");
                    // Hide soft keyboard so Android 12/MIUI doesn't pop IME on the phone's main screen while typing with PC keyboard.
                    args.Add("--display-ime-policy=hide");
                    // Comfortable centered 16:9 initial window size (~82% of 1080p) leaving room for the bottom bar & Windows taskbar.
                    args.Add("--window-width=1576");
                    args.Add("--window-height=886");
                }
            }

            if (UsesDex4uLauncher)
                args.Add($"--start-app={Services.AndroidPackageService.Dex4uLauncherPackage}");
            else if (RequiresNewDisplay && Services.SettingsService.IsValidPackageName(settings.VirtualDisplayStartApp))
                args.Add($"--start-app={settings.VirtualDisplayStartApp!.Trim()}");
        }

        AppendAudioArgs(args, settings);
        return args.ToArray();
    }

    public static void AppendAudioArgs(List<string> args, AppSettings settings)
    {
        var codec = Services.SettingsService.NormalizeAudioCodec(settings.AudioCodec);
        var buf = settings.AudioBufferMs is >= 50 and <= 500 ? settings.AudioBufferMs : 120;
        var outBuf = settings.AudioOutputBufferMs is >= 10 and <= 60 ? settings.AudioOutputBufferMs : 20;
        var kbps = settings.AudioBitRateKbps is 128 or 192 or 256 or 320 ? settings.AudioBitRateKbps : 192;

        args.Add($"--audio-codec={codec}");
        args.Add($"--audio-buffer={buf}");
        args.Add($"--audio-output-buffer={outBuf}");
        if (codec is "opus" or "aac")
            args.Add($"--audio-bit-rate={kbps}K");
    }

    public string BuildCommandPreview(AppSettings settings)
    {
        var args = BuildScrcpyArguments(settings);
        return args.Length == 0
            ? "scrcpy.exe"
            : $"scrcpy.exe {string.Join(' ', args)}";
    }
}
