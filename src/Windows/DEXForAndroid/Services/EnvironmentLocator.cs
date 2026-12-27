using System.IO;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed class EnvironmentLocator
{
    public const string BatchFileName = "DEX_for_Android_Launcher.bat";
    public const string SettingsFileName = "settings.json";
    public const string AwakeBatchFileName = "DEX-BASLAT-UYANIK.bat";
    public const string AwakeScriptFileName = "DEX-KONTROL-UYANIK.ps1";

    public string BaseDirectory { get; }

    public EnvironmentLocator(string? baseDirectory = null)
    {
        var raw = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;
        BaseDirectory = Path.GetFullPath(raw).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public EnvironmentPaths Locate()
    {
        var batchPath = Path.Combine(BaseDirectory, BatchFileName);
        var localScrcpyDir = Path.Combine(BaseDirectory, "scrcpy");
        var localScrcpyExe = Path.Combine(localScrcpyDir, "scrcpy.exe");
        var settingsPath = Path.Combine(BaseDirectory, SettingsFileName);

        var (scrcpyExe, scrcpySource, isShim) = FindScrcpy(localScrcpyExe);
        var scrcpyDir = scrcpyExe is null ? null : Path.GetDirectoryName(scrcpyExe);
        var sdl3Path = scrcpyDir is null ? null : Path.Combine(scrcpyDir, "SDL3.dll");
        var sdl3Exists = sdl3Path is not null && File.Exists(sdl3Path);

        var (adbExe, adbSource) = FindAdb(scrcpyDir, localScrcpyDir);
        var (awakeBat, awakePs1) = FindAwakeScripts(scrcpyDir, localScrcpyDir);

        return new EnvironmentPaths
        {
            AppDirectory = BaseDirectory,
            BatchFilePath = batchPath,
            BatchExists = File.Exists(batchPath),
            LocalScrcpyDirectory = localScrcpyDir,
            LocalScrcpyExePath = localScrcpyExe,
            ScrcpyExePath = scrcpyExe,
            ScrcpyDirectory = scrcpyDir,
            ScrcpySource = scrcpySource,
            ScrcpyIsShim = isShim,
            Sdl3Path = sdl3Path,
            Sdl3Exists = sdl3Exists,
            AdbExePath = adbExe,
            AdbSource = adbSource,
            SettingsFilePath = settingsPath,
            AwakeBatchPath = awakeBat,
            AwakeScriptPath = awakePs1
        };
    }

    private static (string? Path, ExecutableSource Source, bool IsShim) FindScrcpy(string localScrcpyExe)
    {
        // 1. Highest priority: portable ./scrcpy/scrcpy.exe next to EXE
        if (File.Exists(localScrcpyExe))
            return (localScrcpyExe, ExecutableSource.Local, false);

        // 2. Check PATH, preferring entries that have SDL3.dll beside them or resolving symlinks
        string? firstShimFallback = null;
        foreach (var candidate in FindOnPath("scrcpy.exe"))
        {
            var resolved = ResolveLinkSafe(candidate);
            var resolvedDir = Path.GetDirectoryName(resolved);
            if (!string.IsNullOrEmpty(resolvedDir) && File.Exists(Path.Combine(resolvedDir, "SDL3.dll")))
            {
                var source = IsWinGetPackagePath(resolved)
                    ? ExecutableSource.WinGetPackage
                    : ExecutableSource.Path;
                return (resolved, source, false);
            }

            firstShimFallback ??= candidate;
        }

        // 3. Check WinGet Packages folder for Genymobile.scrcpy (handles WinGet shims without symlink metadata)
        var winGetExe = FindWinGetScrcpyPackage();
        if (winGetExe is not null)
            return (winGetExe, ExecutableSource.WinGetPackage, false);

        // 4. Fallback to whatever was found on PATH (flagged as shim/missing SDL3)
        if (firstShimFallback is not null)
            return (firstShimFallback, ExecutableSource.Path, true);

        return (null, ExecutableSource.Missing, false);
    }

    private (string? BatPath, string? Ps1Path) FindAwakeScripts(string? scrcpyDir, string localScrcpyDir)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(scrcpyDir))
            candidates.Add(scrcpyDir);
        candidates.Add(localScrcpyDir);
        candidates.Add(BaseDirectory);

        foreach (var dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var bat = Path.Combine(dir, AwakeBatchFileName);
            var ps1 = Path.Combine(dir, AwakeScriptFileName);
            if (File.Exists(bat) && File.Exists(ps1))
                return (bat, ps1);
        }

        return (null, null);
    }

    private static (string? Path, ExecutableSource Source) FindAdb(string? scrcpyDir, string localScrcpyDir)
    {
        if (!string.IsNullOrEmpty(scrcpyDir))
        {
            var besideScrcpy = Path.Combine(scrcpyDir, "adb.exe");
            if (File.Exists(besideScrcpy))
            {
                var isLocal = string.Equals(
                    Path.GetFullPath(scrcpyDir).TrimEnd('\\'),
                    Path.GetFullPath(localScrcpyDir).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
                return (besideScrcpy, isLocal ? ExecutableSource.Local : ExecutableSource.WinGetPackage);
            }
        }

        var localAdb = Path.Combine(localScrcpyDir, "adb.exe");
        if (File.Exists(localAdb))
            return (localAdb, ExecutableSource.Local);

        foreach (var candidate in FindOnPath("adb.exe"))
        {
            return (ResolveLinkSafe(candidate), ExecutableSource.Path);
        }

        return (null, ExecutableSource.Missing);
    }

    private static string? FindWinGetScrcpyPackage()
    {
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                return null;

            var packagesDir = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
            if (!Directory.Exists(packagesDir))
                return null;

            foreach (var pkgDir in Directory.EnumerateDirectories(packagesDir, "Genymobile.scrcpy_*"))
            {
                foreach (var exe in Directory.EnumerateFiles(pkgDir, "scrcpy.exe", SearchOption.AllDirectories))
                {
                    var dir = Path.GetDirectoryName(exe);
                    if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "SDL3.dll")))
                        return exe;
                }
            }
        }
        catch
        {
            // Access to LocalAppData can be restricted in sandboxed contexts; fall back gracefully.
        }

        return null;
    }

    private static IEnumerable<string> FindOnPath(string fileName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
            yield break;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawDir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate;
            try
            {
                candidate = Path.Combine(rawDir.Trim('"'), fileName);
            }
            catch
            {
                continue;
            }

            if (seen.Add(candidate) && File.Exists(candidate))
                yield return candidate;
        }
    }

    private static string ResolveLinkSafe(string path)
    {
        try
        {
            var info = new FileInfo(path);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null && File.Exists(target.FullName))
                return target.FullName;
        }
        catch
        {
            // Ignore unreadable link metadata and keep original path.
        }

        return path;
    }

    private static bool IsWinGetPackagePath(string path)
        => path.Contains(@"\Microsoft\WinGet\Packages\", StringComparison.OrdinalIgnoreCase);
}
