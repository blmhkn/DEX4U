# Contributing to DEX4U

Thank you for your interest in contributing to **DEX4U** (*DeX for you*)!

All contributions to the **DEX4U Windows application, scripts, tests, and documentation** in this repository are licensed under the **Apache License 2.0** (see [`LICENSE`](LICENSE)).

> **Note:** The companion **DEX4U Launcher** Android APK (`com.blmhkn.dex4u.launcher`) is proprietary (**All Rights Reserved** — see [`LICENSE-LAUNCHER.md`](LICENSE-LAUNCHER.md)). Its source code is maintained privately and is not part of this public repository. You can still report bugs or request features for the launcher via GitHub Issues.

## Development Prerequisites

- **Windows App:** Windows 10/11 (x64) and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- **Installer (optional):** [Inno Setup 6](https://jrsoftware.org/isinfo.php)

## Repository Layout

```text
DEX4U/
├── src/Windows/          # WPF desktop application (DEXForAndroid) + launcher BAT
├── tests/                # Unit & contract test suite
├── build/scripts/        # PowerShell build & packaging scripts
├── installer/            # Inno Setup installer script
├── docs/                 # Installation, architecture, troubleshooting & screenshots
└── .github/              # Issue templates & GitHub Actions workflows
```

## Building & Running Tests

```powershell
# Run Windows build & all unit tests
dotnet build DEXForAndroid.sln -c Release -p:Platform=x64
dotnet run --project tests/DEXForAndroid.Tests/DEXForAndroid.Tests.csproj -c Release -p:Platform=x64

# Publish Windows Release EXE
./build/scripts/build-windows.ps1
```

## Contribution Guidelines

1. Keep changes minimal, clean, and consistent with the existing MVVM (WPF) and flat UI style.
2. Never commit `settings.json`, `scrcpy/`, `*.jks` keystores, `private-keys/`, API keys, or build outputs (`bin/`, `obj/`, `dist/`, `publish/`).
3. Test changes against `DEXForAndroid.Tests` — all tests must pass before submitting a Pull Request.
4. For Android device-specific reports or changes, clearly note which device model and Android API version you tested on (do not mark untested OEMs as verified).
5. Open a concise Pull Request describing *what* changed, *why*, and *how it was tested*.
