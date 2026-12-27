# Packages DEX4U Windows Release artifacts (Installer + Portable ZIP + SHA256SUMS.txt)
# Optionally includes a pre-built, production-signed DEX4U-Launcher.apk (proprietary binary).
param(
    [string]$ReleaseDir = "release",
    [string]$LauncherApkPath = "",
    [string]$IsccPath = "",
    [switch]$SkipRestore,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$outDir = if ([System.IO.Path]::IsPathRooted($ReleaseDir)) { $ReleaseDir } else { Join-Path $repoRoot $ReleaseDir }
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# 1. Windows Release build + unit tests + single-file publish
& (Join-Path $PSScriptRoot "build-windows.ps1") -Configuration "Release" -OutputDir "publish\win-x64" -SkipRestore:$SkipRestore -SkipTests:$SkipTests

# 2. Windows Installer (DEX4U-Setup-x64.exe)
if ([string]::IsNullOrWhiteSpace($IsccPath)) {
    $candidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )
    $IsccPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($IsccPath) -or -not (Test-Path $IsccPath)) {
    throw "Inno Setup 6 compiler (ISCC.exe) not found."
}
& $IsccPath "/O$outDir" (Join-Path $repoRoot "installer\DEX4U-Setup-x64.iss")
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }

# 3. Windows Portable ZIP (DEX4U-Portable-x64.zip)
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$portableStage = Join-Path $repoRoot "build\portable-stage"
if (Test-Path $portableStage) { Remove-Item $portableStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $portableStage | Out-Null
Copy-Item (Join-Path $repoRoot "publish\win-x64\DEX4U.exe") (Join-Path $portableStage "DEX4U.exe") -Force
Copy-Item (Join-Path $repoRoot "src\Windows\DEX_for_Android_Launcher.bat") (Join-Path $portableStage "DEX_for_Android_Launcher.bat") -Force
Copy-Item (Join-Path $repoRoot "README.md") (Join-Path $portableStage "README.md") -Force
Copy-Item (Join-Path $repoRoot "LICENSE") (Join-Path $portableStage "LICENSE") -Force
Copy-Item (Join-Path $repoRoot "THIRD_PARTY_NOTICES.md") (Join-Path $portableStage "THIRD_PARTY_NOTICES.md") -Force
$portableZip = Join-Path $outDir "DEX4U-Portable-x64.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($portableStage, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item $portableStage -Recurse -Force

# 4. Optional pre-built production-signed DEX4U-Launcher.apk
$releaseFiles = @("DEX4U-Setup-x64.exe", "DEX4U-Portable-x64.zip")
if (-not [string]::IsNullOrWhiteSpace($LauncherApkPath)) {
    if (-not (Test-Path $LauncherApkPath)) { throw "Launcher APK not found at $LauncherApkPath" }
    Copy-Item $LauncherApkPath (Join-Path $outDir "DEX4U-Launcher.apk") -Force
    $releaseFiles += "DEX4U-Launcher.apk"
}

# 5. SHA256SUMS.txt
$sums = foreach ($f in $releaseFiles) {
    $fp = Join-Path $outDir $f
    $h = (Get-FileHash $fp -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $f"
}
Set-Content -Path (Join-Path $outDir "SHA256SUMS.txt") -Value (($sums -join "`n") + "`n") -NoNewline -Encoding ASCII

Write-Host "=== Release artifacts ready in $outDir ==="
Get-ChildItem $outDir | Select-Object Name, Length | Format-Table -AutoSize
