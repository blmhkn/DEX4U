using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed partial class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _settingsFilePath;
    private readonly LogService? _log;

    public SettingsService(string settingsFilePath, LogService? log = null)
    {
        _settingsFilePath = settingsFilePath;
        _log = log;
    }

    public string SettingsFilePath => _settingsFilePath;

    public AppSettings Load()
    {
        if (!File.Exists(_settingsFilePath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(_settingsFilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is null)
            {
                _log?.Warn("Ayarlar", "settings.json boş olduğu için varsayılan ayarlar yüklendi.");
                return new AppSettings();
            }

            return Sanitize(settings);
        }
        catch (Exception ex)
        {
            _log?.Error("Ayarlar", $"settings.json okunamadı ({ex.Message}). Varsayılan ayarlar kullanılıyor.");
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        var sanitized = Sanitize(settings.Clone());
        var directory = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = _settingsFilePath + ".tmp";
        var json = JsonSerializer.Serialize(sanitized, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _settingsFilePath, overwrite: true);
        _log?.Success("Ayarlar", $"Ayarlar kaydedildi: {Path.GetFileName(_settingsFilePath)}");
    }

    public static AppSettings Sanitize(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Resolution) || !IsValidResolution(settings.Resolution))
            settings.Resolution = "1920x1080";

        if (settings.Dpi < 80 || settings.Dpi > 640)
            settings.Dpi = 200;

        if (settings.BitrateMbps is not (5 or 10 or 16))
            settings.BitrateMbps = 16;

        if (settings.AudioBufferMs < 50 || settings.AudioBufferMs > 500)
            settings.AudioBufferMs = 120;

        if (settings.AudioOutputBufferMs < 10 || settings.AudioOutputBufferMs > 60)
            settings.AudioOutputBufferMs = 20;

        settings.AudioCodec = NormalizeAudioCodec(settings.AudioCodec);

        if (settings.AudioBitRateKbps is not (128 or 192 or 256 or 320))
            settings.AudioBitRateKbps = 192;

        if (settings.DefaultMode is not (1 or 2 or 4 or 5 or 6 or 7))
            settings.DefaultMode = 6;

        if (string.IsNullOrWhiteSpace(settings.ShortcutMod) || !IsValidShortcutMod(settings.ShortcutMod))
            settings.ShortcutMod = "lalt";

        if (settings.MaxRetryCount < 1 || settings.MaxRetryCount > 5)
            settings.MaxRetryCount = 2;

        if (settings.OverlayProfileId < 1 || settings.OverlayProfileId > 8)
            settings.OverlayProfileId = 3;

        if (settings.OverlayCustomDpi < OverlayDexCatalog.MinDpi || settings.OverlayCustomDpi > OverlayDexCatalog.MaxDpi)
            settings.OverlayCustomDpi = 320;

        if (string.IsNullOrWhiteSpace(settings.OverlayShortcutMod) || !IsValidShortcutMod(settings.OverlayShortcutMod))
            settings.OverlayShortcutMod = "lalt";

        settings.Theme = ThemeManager.Normalize(settings.Theme);
        settings.Language = LocalizationManager.NormalizeSetting(settings.Language);
        settings.VirtualDisplayStartApp = IsValidPackageName(settings.VirtualDisplayStartApp)
            ? settings.VirtualDisplayStartApp.Trim()
            : string.Empty;

        var cleanExcl = new List<string>();
        var seenExcl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (settings.RamBoostExclusions is not null)
        {
            foreach (var raw in settings.RamBoostExclusions)
            {
                var pkg = raw?.Trim();
                if (!string.IsNullOrEmpty(pkg) && IsValidPackageName(pkg) && seenExcl.Add(pkg))
                    cleanExcl.Add(pkg);
            }
        }
        settings.RamBoostExclusions = cleanExcl;

        return settings;
    }

    public static string NormalizeAudioCodec(string? codec)
    {
        var v = codec?.Trim().ToLowerInvariant();
        return v is "opus" or "aac" or "flac" or "raw" ? v : "opus";
    }

    public static bool IsValidResolution(string? resolution)
    {
        if (string.IsNullOrWhiteSpace(resolution))
            return false;
        var match = ResolutionRegex().Match(resolution.Trim());
        if (!match.Success)
            return false;
        var w = int.Parse(match.Groups[1].Value);
        var h = int.Parse(match.Groups[2].Value);
        return w is >= 320 and <= 7680 && h is >= 320 and <= 4320;
    }

    public static bool IsValidShortcutMod(string? hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
            return false;
        return ShortcutRegex().IsMatch(hotkey.Trim());
    }

    public static bool IsValidDpi(int dpi) => dpi is >= 80 and <= 640;

    public static bool IsValidPackageName(string? packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName))
            return false;
        return PackageNameRegex().IsMatch(packageName.Trim());
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z0-9_]+)+$")]
    private static partial Regex PackageNameRegex();

    [GeneratedRegex(@"^(\d{3,4})x(\d{3,4})$")]
    private static partial Regex ResolutionRegex();

    [GeneratedRegex(@"^(lalt|ralt|lctrl|rctrl|lsuper|rsuper)(,(lalt|ralt|lctrl|rctrl|lsuper|rsuper))*$")]
    private static partial Regex ShortcutRegex();
}
