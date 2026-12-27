# Builds DEX4U Windows Release (x64 self-contained single-file) and runs all tests.
param(
    [string]$Configuration = "Release",
    [string]$OutputDir = "publish\win-x64",
    [switch]$SkipTests,
    [switch]$SkipRestore
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot
try {
    if (-not $SkipRestore) {
        Write-Host "=== Restoring DEXForAndroid.sln (win-x64) ==="
        dotnet restore DEXForAndroid.sln -r win-x64
        if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)" }
    }

    Write-Host "=== Building DEXForAndroid.sln ($Configuration | x64) ==="
    dotnet build DEXForAndroid.sln -c $Configuration -p:Platform=x64 --no-restore -m:1
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

    if (-not $SkipTests) {
        Write-Host "=== Running DEXForAndroid.Tests ==="
        $testExe = Join-Path $repoRoot "tests\DEXForAndroid.Tests\bin\x64\$Configuration\net10.0-windows\DEXForAndroid.Tests.exe"
        if (-not (Test-Path $testExe)) {
            $testExe = Join-Path $repoRoot "tests\DEXForAndroid.Tests\bin\$Configuration\net10.0-windows\DEXForAndroid.Tests.exe"
        }
        if (-not (Test-Path $testExe)) {
            throw "Test runner executable not found: $testExe"
        }
        & $testExe
        if ($LASTEXITCODE -ne 0) { throw "Unit tests failed ($LASTEXITCODE)" }
    }

    $resolvedOut = Join-Path $repoRoot $OutputDir
    if (Test-Path $resolvedOut) { Remove-Item $resolvedOut -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $resolvedOut | Out-Null

    Write-Host "=== Publishing self-contained single-file DEX4U.exe ==="
    dotnet publish "src\Windows\DEXForAndroid\DEXForAndroid.csproj" `
        -c $Configuration -r win-x64 --self-contained true `
        -p:Platform=x64 -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -o $resolvedOut --no-restore
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

    $exe = Get-Item (Join-Path $resolvedOut "DEX4U.exe")
    Write-Host "SUCCESS: $($exe.FullName) ($($exe.Length) bytes)"
}
finally {
    Pop-Location
}
