using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public static class ModeCompatibilityEvaluator
{
    public static bool IsSamsungProfileActive(DeviceInfo device, DeviceCapabilities capabilities)
        => device.IsSamsungDevice || capabilities.SamsungDeX.State == CapabilityState.Supported;

    public static int? GetApiLevel(DeviceInfo device)
        => int.TryParse(device.SdkVersion?.Trim(), out var api) && api > 0 ? api : null;

    public static IReadOnlyList<LaunchModeInfo> GetVisibleModes(DeviceInfo device, DeviceCapabilities capabilities)
    {
        var api = GetApiLevel(device);
        if (IsSamsungProfileActive(device, capabilities))
        {
            // Keep Samsung's 1–5 order untouched, and append DEX4U Desktop (#6) on Android 10+ (API 29+)
            return (!device.IsConnected || api is >= 29)
                ? LaunchModeCatalog.Modes.Where(m => m.Id is 6 or 4 or 5 or 1 or 2 or 7).ToList()
                : LaunchModeCatalog.Modes.Where(m => m.Id is 6 or 4 or 5 or 1 or 2).ToList();
        }

        // Non-Samsung Android 15+ (API 35+): unlock Sanal Ekran, Desktop Mode, and dedicated DEX4U Desktop
        if (device.IsConnected && api is >= 35)
        {
            return LaunchModeCatalog.Modes.Where(m => m.Id is 4 or 5 or 1 or 2 or 7).ToList();
        }

        // Non-Samsung Android 10–14 (API 29–34): Normal, Fast, empty Sanal Ekran (#3), and dedicated DEX4U Desktop (#4)
        if (device.IsConnected && api is >= 29)
        {
            return LaunchModeCatalog.Modes.Where(m => m.Id is 4 or 5 or 1 or 7).ToList();
        }

        // Non-Samsung Android 9 and below / disconnected: only Normal & Hızlı Yansıtma
        return LaunchModeCatalog.Modes.Where(m => m.Id is 4 or 5).ToList();
    }

    public static int GetEffectiveDefaultMode(AppSettings settings, DeviceInfo device, DeviceCapabilities capabilities)
    {
        var isSamsung = IsSamsungProfileActive(device, capabilities);
        if (isSamsung)
            return settings.DefaultMode is 6 or 4 or 5 or 1 or 2 or 7 ? settings.DefaultMode : 6;

        var api = GetApiLevel(device);
        if (device.IsConnected && api is >= 35)
            return settings.DefaultMode is 4 or 5 or 1 or 2 or 7 ? settings.DefaultMode : 4;

        if (device.IsConnected && api is >= 29)
            return settings.DefaultMode is 4 or 5 or 1 or 7 ? settings.DefaultMode : 4;

        return settings.DefaultMode is 4 or 5 ? settings.DefaultMode : 4;
    }

    public static ModeCompatibility Evaluate(LaunchModeInfo mode, DeviceCapabilities capabilities, ScrcpyCapabilities scrcpy, DeviceInfo device)
    {
        var vd = capabilities.VirtualDisplay;
        var dm = capabilities.AndroidDesktopMode;
        var uhid = capabilities.UhidInput;
        var mirror = capabilities.ScreenMirroring;
        var overlay = capabilities.OverlayDisplay;
        var isSamsung = IsSamsungProfileActive(device, capabilities);

        // DeX (native simulated external secure display — ID 6, shown as #1 on Samsung)
        if (mode.UsesOverlayDex)
        {
            if (!isSamsung)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Kullanılamıyor", "Unavailable"), LocalizationManager.Text("Bu mod şimdilik yalnızca Samsung cihazlarda etkin.", "Currently enabled on Samsung devices only."), false, false);

            if (!scrcpy.IsRunnable)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("scrcpy yok", "No scrcpy"), LocalizationManager.Text("scrcpy.exe çalıştırılamadı.", "scrcpy.exe failed to run."), false, false);

            if (overlay.State == CapabilityState.Unsupported)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), overlay.Reason, false, false);

            return new(
                mode.Id,
                CapabilityState.Supported,
                LocalizationManager.Text("Destekleniyor", "Supported"),
                LocalizationManager.Text("Samsung harici simüle ekranı. Telefon ekranında simüle ekran görünür.", "Samsung external simulated display. Visible on the phone screen."),
                IsRecommended: true,
                IsLaunchable: true);
        }

        // Hızlı Yansıtma (ID 5)
        if (mode.UsesDefaultScrcpyOnly)
        {
            return mirror.State switch
            {
                CapabilityState.Supported => new(mode.Id, CapabilityState.Supported, LocalizationManager.Text("Destekleniyor", "Supported"), LocalizationManager.Text("Sade scrcpy davranışı, düşük gecikme.", "Plain scrcpy defaults, low latency."), false, true),
                CapabilityState.Unsupported => new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), mirror.Reason, false, false),
                _ => new(mode.Id, CapabilityState.Unknown, LocalizationManager.Text("Bekleniyor", "Waiting"), mirror.Reason, false, true)
            };
        }

        // Normal Yansıtma (ID 4)
        if (!mode.RequiresNewDisplay)
        {
            if (mirror.State == CapabilityState.Unsupported)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), mirror.Reason, false, false);
            if (uhid.State == CapabilityState.Unsupported)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("UHID yok", "No UHID"), uhid.Reason, false, false);
            if (uhid.State == CapabilityState.Limited)
                return new(mode.Id, CapabilityState.Limited, LocalizationManager.Text("Sınırlı", "Limited"), uhid.Reason, !isSamsung, true);
            if (mirror.State == CapabilityState.Supported)
                return new(mode.Id, CapabilityState.Supported, LocalizationManager.Text("Destekleniyor", "Supported"), LocalizationManager.Text("Telefon ekranı fare ve klavye kontrolüyle yansıtılır.", "Phone screen mirrored with mouse and keyboard control."), !isSamsung, true);
            return new(mode.Id, CapabilityState.Unknown, LocalizationManager.Text("Bekleniyor", "Waiting"), LocalizationManager.Text("Cihaz bağlandığında doğrulanır.", "Verified when a device connects."), !isSamsung, true);
        }

        // Dedicated DEX4U Desktop Launcher mode (ID 7)
        if (mode.UsesDex4uLauncher)
        {
            if (vd.State == CapabilityState.Unsupported)
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), vd.Reason, false, false);
            return new(
                mode.Id,
                CapabilityState.Supported,
                LocalizationManager.Text("Destekleniyor", "Supported"),
                LocalizationManager.Text("DEX4U Desktop Launcher: serbest fare, sağ tık menü ve tam ekran köprüsü.", "DEX4U Desktop Launcher: free cursor, right-click menu, and fullscreen bridge."),
                false,
                true);
        }

        // scrcpy virtual displays (ID 1 Sanal Ekran, ID 2 Desktop Mode)
        // On Samsung: marked Deneysel (Samsung already has DeX).
        // On non-Samsung Android 15+ (API 35+): Sanal Ekran (--new-display) is Supported.
        // Desktop Mode (--vd-desktop-mode) genuinely requires Android 17 (API 37+) in scrcpy 5.2!
        var api = GetApiLevel(device);
        var isModernNonSamsung = !isSamsung && device.IsConnected && api is >= 35;
        var supportsVdDesktopMode = device.IsConnected && api is >= 37;

        if (mode.UsesDesktopMode)
        {
            if (vd.State == CapabilityState.Unsupported || dm.State == CapabilityState.Unsupported)
            {
                var r = vd.State == CapabilityState.Unsupported ? vd.Reason : dm.Reason;
                return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), r, false, false);
            }
            if (!isSamsung && supportsVdDesktopMode)
                return new(mode.Id, CapabilityState.Supported, LocalizationManager.Text("Destekleniyor", "Supported"), LocalizationManager.Text("Android 17+ üzerinde scrcpy --vd-desktop-mode desteklenir.", "scrcpy --vd-desktop-mode is supported on Android 17+."), false, true);
            if (!isSamsung && device.IsConnected && api is >= 35)
                return new(mode.Id, CapabilityState.Limited, LocalizationManager.Text("Android 17+", "Android 17+"), LocalizationManager.Text("scrcpy --vd-desktop-mode Android 17 öncesi sürümlerde yok sayılır; normal sanal ekran açılır.", "scrcpy --vd-desktop-mode is ignored before Android 17; a standard virtual display opens."), false, true);
            return new(mode.Id, CapabilityState.Limited, LocalizationManager.Text("Deneysel", "Experimental"), LocalizationManager.Text("scrcpy sanal ekranı (--vd-desktop-mode). Simüle ekran değildir.", "scrcpy virtual display (--vd-desktop-mode). Not simulated display."), false, true);
        }

        if (vd.State == CapabilityState.Unsupported)
            return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("Desteklenmiyor", "Unsupported"), vd.Reason, false, false);
        if (uhid.State == CapabilityState.Unsupported)
            return new(mode.Id, CapabilityState.Unsupported, LocalizationManager.Text("UHID yok", "No UHID"), uhid.Reason, false, false);

        return isModernNonSamsung
            ? new(mode.Id, CapabilityState.Supported, LocalizationManager.Text("Destekleniyor", "Supported"), LocalizationManager.Text("Android 15+ üzerinde scrcpy --new-display kullanılabilir.", "scrcpy --new-display is supported on Android 15+."), false, true)
            : new(mode.Id, CapabilityState.Limited, LocalizationManager.Text("Deneysel", "Experimental"), LocalizationManager.Text("scrcpy sanal ekranı (--new-display). Simüle ekran değildir.", "scrcpy virtual display (--new-display). Not simulated display."), false, true);
    }

    public static int PickBestRecommendedMode(IReadOnlyList<ModeCompatibility> compatibilities)
    {
        var explicitRec = compatibilities.FirstOrDefault(c => c.IsRecommended && c.IsLaunchable);
        if (explicitRec is not null)
            return explicitRec.ModeId;

        var firstSupported = compatibilities.FirstOrDefault(c => c.State == CapabilityState.Supported && c.IsLaunchable);
        if (firstSupported is not null)
            return firstSupported.ModeId;

        var firstLaunchable = compatibilities.FirstOrDefault(c => c.IsLaunchable);
        return firstLaunchable?.ModeId ?? 5;
    }

    public static bool ShouldShowDex4uLauncherOption(bool hasLauncherApk, DeviceInfo device)
        => hasLauncherApk && device.IsConnected && GetApiLevel(device) is >= 29;

    public static bool ShouldShowLauncherCard(bool hasNewDisplayMode, bool showDex4uLauncher)
        => hasNewDisplayMode || showDex4uLauncher;
}
