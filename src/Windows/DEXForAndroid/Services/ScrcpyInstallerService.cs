using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed record ScrcpyInstallProgress(string Stage, int Percent, string Message);

public sealed record ScrcpyInstallResult(bool Succeeded, string Version, string TargetDirectory, int CopiedFiles, string Message);

/// <summary>
/// Downloads and installs ONLY the official Genymobile/scrcpy Windows x64 release package from GitHub Releases.
/// Never downloads from third-party hosts and never deletes or overwrites existing files inside ./scrcpy/.
/// </summary>
public sealed class ScrcpyInstallerService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/Genymobile/scrcpy/releases/latest";
    private const string AllowedDownloadPrefix = "https://github.com/Genymobile/scrcpy/releases/download/";

    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com",
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private static readonly HttpClient Http = CreateHttpClient();
    private readonly LogService? _log;

    public ScrcpyInstallerService(LogService? log = null)
    {
        _log = log;
    }

    public async Task<ScrcpyInstallResult> InstallOfficialAsync(
        EnvironmentPaths env,
        IProgress<ScrcpyInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "DEXForAndroid_scrcpy_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            progress?.Report(new("Sürüm Sorgusu", 5, "Resmî Genymobile/scrcpy en güncel sürümü kontrol ediliyor..."));
            _log?.Info("Kurulum", "Resmî GitHub Releases üzerinden güncel scrcpy paketi sorgulanıyor...");

            var (tag, zipUrl, zipName, shaSumsUrl) = await FetchLatestWin64AssetAsync(cancellationToken).ConfigureAwait(false);
            if (!IsAllowedDownloadUrl(zipUrl))
            {
                return new(false, tag, env.LocalScrcpyDirectory, 0, "İndirme adresi resmî Genymobile/scrcpy kaynağı olarak doğrulanamadı.");
            }

            var zipPath = Path.Combine(tempRoot, zipName);
            progress?.Report(new("İndirme", 15, $"{tag} ({zipName}) indiriliyor..."));
            _log?.Info("Kurulum", $"İndiriliyor: {zipUrl}");

            await DownloadFileWithProgressAsync(zipUrl, zipPath, progress, cancellationToken).ConfigureAwait(false);

            // Optional SHA-256 verification when official SHA256SUMS.txt exists in the release
            if (!string.IsNullOrWhiteSpace(shaSumsUrl) && IsAllowedDownloadUrl(shaSumsUrl))
            {
                progress?.Report(new("Doğrulama", 78, "SHA-256 dosya bütünlüğü doğrulanıyor..."));
                var verifyResult = await VerifySha256Async(shaSumsUrl, zipName, zipPath, cancellationToken).ConfigureAwait(false);
                if (!verifyResult.Ok)
                {
                    _log?.Error("Kurulum", verifyResult.Message);
                    return new(false, tag, env.LocalScrcpyDirectory, 0, verifyResult.Message);
                }
                _log?.Success("Kurulum", verifyResult.Message);
            }

            progress?.Report(new("Çıkarma", 84, "Paket çıkarılıyor ve dosyalar kontrol ediliyor..."));
            var extractDir = Path.Combine(tempRoot, "extracted");
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            var foundExe = Directory.EnumerateFiles(extractDir, "scrcpy.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (foundExe is null)
                return new(false, tag, env.LocalScrcpyDirectory, 0, "İndirilen arşivde scrcpy.exe bulunamadı.");

            var sourceDir = Path.GetDirectoryName(foundExe)!;
            if (!File.Exists(Path.Combine(sourceDir, "SDL3.dll")))
                return new(false, tag, env.LocalScrcpyDirectory, 0, "İndirilen arşivde SDL3.dll bulunamadı.");

            progress?.Report(new("Kurulum", 92, "./scrcpy klasörüne eksik dosyalar kopyalanıyor..."));
            var targetDir = env.LocalScrcpyDirectory;
            Directory.CreateDirectory(targetDir);

            // Non-destructive copy: never delete or overwrite existing user files in ./scrcpy/
            var copiedCount = CopyMissingFilesOnly(sourceDir, targetDir);

            progress?.Report(new("Tamamlandı", 100, $"Resmî scrcpy {tag} hazır ({copiedFilesLabel(copiedCount)})."));
            _log?.Success("Kurulum", $"Resmî scrcpy {tag} başarıyla kuruldu: {targetDir} ({copiedCount} yeni dosya eklendi; mevcut dosyalar korundu).");

            return new(true, tag, targetDir, copiedCount, $"Resmî scrcpy {tag} başarıyla kuruldu.");
        }
        catch (OperationCanceledException)
        {
            _log?.Warn("Kurulum", "scrcpy indirme/kurulum işlemi iptal edildi.");
            return new(false, string.Empty, env.LocalScrcpyDirectory, 0, "İşlem iptal edildi.");
        }
        catch (Exception ex)
        {
            _log?.Error("Kurulum", $"scrcpy otomatik kurulum hatası: {ex.Message}");
            return new(false, string.Empty, env.LocalScrcpyDirectory, 0, $"Kurulum başarısız: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    public static bool IsAllowedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;
        return url.StartsWith(AllowedDownloadPrefix, StringComparison.OrdinalIgnoreCase)
               || AllowedHosts.Contains(uri.Host);
    }

    public static int CopyMissingFilesOnly(string sourceDir, string targetDir)
    {
        var copied = 0;
        foreach (var srcFile in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relPath = Path.GetRelativePath(sourceDir, srcFile);
            var dstFile = Path.Combine(targetDir, relPath);
            if (File.Exists(dstFile))
                continue;

            var dstParent = Path.GetDirectoryName(dstFile);
            if (!string.IsNullOrEmpty(dstParent))
                Directory.CreateDirectory(dstParent);

            File.Copy(srcFile, dstFile, overwrite: false);
            copied++;
        }
        return copied;
    }

    public static string? ExtractExpectedSha256(string shaSumsContent, string fileName)
    {
        if (string.IsNullOrWhiteSpace(shaSumsContent) || string.IsNullOrWhiteSpace(fileName))
            return null;

        foreach (var rawLine in shaSumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Trim().Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[1].Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                var hash = parts[0].Trim();
                if (hash.Length == 64)
                    return hash;
            }
        }
        return null;
    }

    private static async Task<(string Tag, string ZipUrl, string ZipName, string? ShaSumsUrl)> FetchLatestWin64AssetAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;

        var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "latest" : "latest";
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("GitHub sürüm yanıtında dosya listesi bulunamadı.");

        string? zipUrl = null;
        string? zipName = null;
        string? shaUrl = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                continue;

            if (name.StartsWith("scrcpy-win64-", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                zipName = name;
                zipUrl = url;
            }
            else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                shaUrl = url;
            }
        }

        if (zipUrl is null || zipName is null)
            throw new InvalidOperationException("Resmî sürümde Windows x64 scrcpy paketi (scrcpy-win64-*.zip) bulunamadı.");

        return (tag, zipUrl, zipName, shaUrl);
    }

    private static async Task DownloadFileWithProgressAsync(string url, string destinationPath, IProgress<ScrcpyInstallProgress>? progress, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        // Validate final redirected URI stays on official GitHub hosts
        var finalUri = resp.RequestMessage?.RequestUri;
        if (finalUri is not null && !AllowedHosts.Contains(finalUri.Host))
            throw new InvalidOperationException($"Beklenmeyen yönlendirme adresi engellendi: {finalUri.Host}");

        var totalBytes = resp.Content.Headers.ContentLength ?? -1;
        await using var input = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var output = File.Create(destinationPath);

        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        var lastReport = -1;

        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            readTotal += read;

            if (totalBytes > 0)
            {
                var pct = 15 + (int)(readTotal * 60 / totalBytes);
                if (pct >= lastReport + 5)
                {
                    lastReport = pct;
                    progress?.Report(new("İndirme", pct, $"İndiriliyor: {readTotal / 1024 / 1024.0:F1} / {totalBytes / 1024 / 1024.0:F1} MB"));
                }
            }
        }
    }

    private static async Task<(bool Ok, string Message)> VerifySha256Async(string shaUrl, string fileName, string filePath, CancellationToken ct)
    {
        try
        {
            var shaContent = await Http.GetStringAsync(shaUrl, ct).ConfigureAwait(false);
            var expected = ExtractExpectedSha256(shaContent, fileName);
            if (expected is null)
                return (true, $"SHA256SUMS.txt içinde '{fileName}' kaydı bulunamadı; indirme GitHub HTTPS kaynağından tamamlandı.");

            await using var stream = File.OpenRead(filePath);
            var hashBytes = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            var actual = Convert.ToHexString(hashBytes);

            return actual.Equals(expected, StringComparison.OrdinalIgnoreCase)
                ? (true, "SHA-256 doğrulaması başarılı.")
                : (false, $"SHA-256 doğrulaması başarısız! Beklenen: {expected}, Bulunan: {actual}");
        }
        catch (Exception ex)
        {
            return (false, $"SHA-256 doğrulama dosyası okunamadı: {ex.Message}");
        }
    }

    private static string copiedFilesLabel(int count)
        => count == 0 ? "tüm dosyalar zaten mevcuttu" : $"{count} yeni dosya eklendi";

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = true };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DEX4U/1.1");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
