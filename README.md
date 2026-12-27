# DEX4U — DeX for you

**DEX4U** is a Windows 10/11 desktop manager built around official **Genymobile scrcpy** that brings screen mirroring, virtual displays, native **Samsung DeX**, and a custom **DEX4U Desktop** experience (powered by the companion **DEX4U Launcher** APK) to ADB-enabled Android devices.

- **Windows App:** `v1.2.0` (`.NET 10 LTS`, WPF, x64) — **Apache License 2.0**
- **Android Companion APK:** `v3.45.1` (`versionCode=105`, Android 10+ / API 29–35) — **Proprietary (All Rights Reserved)**
- **Author:** Hakan Bilim (`@blmhkn`) — `hknblm.works@gmail.com`

---

## Downloads

Download each package independently from the [GitHub Releases (`v1.2.0`)](https://github.com/blmhkn/DEX4U/releases/tag/v1.2.0) page:

| Package | File | License | Description |
| --- | --- | --- | --- |
| **Windows Installer** | [`DEX4U-Setup-x64.exe`](https://github.com/blmhkn/DEX4U/releases/download/v1.2.0/DEX4U-Setup-x64.exe) | Apache-2.0 | Per-user Inno Setup installer with Start Menu shortcut, optional Desktop shortcut, and uninstaller (no admin rights required). |
| **Windows Portable** | [`DEX4U-Portable-x64.zip`](https://github.com/blmhkn/DEX4U/releases/download/v1.2.0/DEX4U-Portable-x64.zip) | Apache-2.0 | Extract and run `DEX4U.exe` with no installation. |
| **Android Launcher APK** | [`DEX4U-Launcher.apk`](https://github.com/blmhkn/DEX4U/releases/download/v1.2.0/DEX4U-Launcher.apk) | Proprietary | Standalone signed companion APK (`com.blmhkn.dex4u.launcher`, Android 10+). Source code is closed and distributed separately. |
| **Checksums** | [`SHA256SUMS.txt`](https://github.com/blmhkn/DEX4U/releases/download/v1.2.0/SHA256SUMS.txt) | — | SHA-256 verification hashes for all release files. |

> **Note:** Official `scrcpy` binaries are **not** bundled inside the Git repository or installer. On first run, DEX4U offers a built-in official downloader (HTTPS + SHA-256 verification) or lets you extract official [Genymobile/scrcpy](https://github.com/Genymobile/scrcpy/releases) into `./scrcpy/`.

---

## Screenshots

### DEX4U Desktop (Windows Control Center)
![DEX4U Desktop Dashboard](docs/screenshots/dex4u-desktop.jpg)

### DEX4U Launcher — Start Menu (Category View) & Taskbar
![DEX4U Launcher Start Menu](docs/screenshots/dex4u-launcher-start.jpg)

### Quick Panel, User Hub & Taskbar Controls
| Quick Panel & Media Player | User & Personalization Hub | Network Quick Menu | Battery Quick Menu |
| :---: | :---: | :---: | :---: |
| ![Quick Panel](docs/screenshots/dex4u-launcher-quickpanel.jpg) | ![User Hub](docs/screenshots/dex4u-launcher-profile.jpg) | ![Network Menu](docs/screenshots/dex4u-launcher-network.png) | ![Battery Menu](docs/screenshots/dex4u-launcher-battery.png) |

---

## Overview & Modes

### DEX4U Desktop
Self-contained `.NET 10` WPF control center for Windows 10/11 (`x64`) with no admin requirement (`asInvoker`) and Windows Job Object cleanup so no orphaned `scrcpy.exe` processes remain after exit. Includes:
- **Manufacturer-independent capability probe** (`IAndroidCapabilityProbe`) detecting Android API level, OEM packages, and desktop/freeform flags honestly.
- **Built-in official `scrcpy` installer** with HTTPS release validation and SHA-256 checksum verification.
- **In-app `How It Works?` guide (`TR / EN`)** explaining modes, automatic Developer Options toggling, known Samsung quirks, and licensing.
- **Companion bottom taskbar (`VirtualDisplayBottomBar`)** with Back / Home / Recents (`Etkinlikler`) popups, Fullscreen/Window switcher, **RAM Boost** (left-click stops non-excluded background apps; right-click opens a persistent exclusion list), **File Upload to `/sdcard/Download/`** (click or drag-and-drop), Screenshot, and a pinnable floating dock in fullscreen.
- **Secure Unlock Dialog** sending masked PIN/password directly via USB ADB (`input -d 0`), immediately cleared from memory and never saved to disk or logs.

### DEX4U Launcher (`v3.45.1` — Proprietary Companion APK)
Lightweight Java companion app (`com.blmhkn.dex4u.launcher`, Android 10+) running inside a clean virtual display:
- Windows 11-style Start Menu with compact search pill, independent `Pinned` strip, automatic read-only **Category View**, and editable **Grid View** with `2×2` squircle folder cards.
- One UI 7-inspired smoky charcoal Quick Panel with Wi-Fi / Bluetooth pills, `4×2` toggles (including live Power Saving & Theme), fixed-height embedded Media Player, Volume Slider, and Notifications.
- Desktop marquee selection, HyperOS/One UI-style `2×2` Large Folders, equalized Dual-SIM indicator with USB Tethering / Mobile Data / Hotspot menu, Phone-only Trackpad mode, and User & Personalization Hub.
- Proprietary binary (**All Rights Reserved** — see [`LICENSE-LAUNCHER.md`](LICENSE-LAUNCHER.md)).

### Samsung DeX
Automatically enables *Simulate Secondary Displays* (`overlay_display_devices`) with your chosen resolution/DPI profile (720p–4K + UltraWide) and launches `scrcpy` attached to that display. A system preview appears on the phone screen while active. When you stop DeX Mode or exit DEX4U, `overlay_display_devices` is automatically restored.
- **Status:** Verified on Samsung `SM-S721B` (Android 17). Experimental on other Android 10+ devices.

### Normal Mirroring
Direct low-latency mirroring of your phone screen using **UHID** mouse/keyboard binding (`--mouse=uhid --keyboard=uhid`) and anti-crackle audio buffering (`opus`).
- **Status:** Supported on Android 9+.

### Fast Mirroring
Lightweight mirroring **without** UHID mouse/keyboard binding for minimum overhead.
- **Status:** Supported on Android 9+.

### Virtual Display
Creates an independent virtual display (`--new-display`) with **no** preview on the phone screen. Devices with an Android Desktop Launcher (Google Pixel, Samsung, or custom ROMs such as PixelOS) can access native desktop shells where available.
- **Status:** Verified on `SM-S721B`. Other brands/ROMs are untested and marked experimental.

### Android Desktop Mode
Launches an experimental multi-window desktop session via `--vd-desktop-mode` on supported ROMs (Android 15+/17+, PixelOS-style builds).
- **Status:** Experimental; see [Known Limitations](#known-limitations).

### Freeform Window Support
When running **DEX4U Desktop**, **Window Mode** opens each Android app inside its own resizable Windows window using Android freeform windows.
- Requires **Android 15+ (API 35+)** and **Enable freeform windows** in Developer Options.
- Automatically hidden on Android 14 and below to prevent unsupported behavior.
- In **Fullscreen Mode**, apps open maximized inside the main virtual display (`--windowingMode 1`) so freeform windows do not intrude unexpectedly.

### ADB & scrcpy Integration
- **ADB (Android Debug Bridge)** handles device detection, capability probing, optional APK installation, file transfers to `/sdcard/Download/`, RAM Boost cleanup, and `DEX4U_ACTION:` / `DEX4U_LAUNCH:` bridge commands.
- **scrcpy** ([Genymobile/scrcpy](https://github.com/Genymobile/scrcpy), Apache-2.0) provides the underlying high-performance video, audio, input, and virtual display engine. DEX4U never ships modified or unofficial `scrcpy`/`adb` binaries.

---

## System Requirements

### Windows
- Windows 10 (64-bit) or Windows 11 (64-bit)
- No separate .NET runtime required for Release builds (self-contained `.NET 10`)
- Data-capable USB cable

### Android
- **Mirroring:** Android 9+ (API 28+)
- **DEX4U Launcher:** Android 10+ (API 29+, `targetSdk=35`)
- **Freeform Window Mode:** Android 15+ (API 35+)
- **USB Debugging** enabled and authorized

---

## Installation Instructions

See [`docs/installation.md`](docs/installation.md) for the complete guide.

1. **Install DEX4U Desktop** using **`DEX4U-Setup-x64.exe`** or extract **`DEX4U-Portable-x64.zip`**.
2. **Enable Developer Options & USB Debugging** on Android:
   *Settings → About phone → Software information → tap Build number 7 times → Developer options*:
   - Enable **USB Debugging** *(Required)*
   - *(Xiaomi / POCO / Redmi)* Enable **USB Debugging (Security settings)**
   - *(Recommended for DEX4U Desktop)* Enable **Force activities to be resizable**
   - *(Android 15+ Window Mode)* Enable **Enable freeform windows**
   - *(Optional)* Enable **Force desktop mode** for Virtual Display / Desktop Mode on supported ROMs
   - *Simulate secondary displays* is managed **automatically** by DeX Mode
3. **Connect your phone via USB**, accept *"Always allow from this computer"*, and start **`DEX4U.exe`**.
4. **Install official `scrcpy`** when prompted (or manually extract [Genymobile/scrcpy](https://github.com/Genymobile/scrcpy/releases) into `./scrcpy/`).
5. *(Optional for DEX4U Desktop)* Install **`DEX4U-Launcher.apk`**:
   ```powershell
   adb install -r DEX4U-Launcher.apk
   ```

---

## Troubleshooting

See [`docs/troubleshooting.md`](docs/troubleshooting.md) for detailed fixes.

- **Device not detected / Unauthorized:** Use a data-capable USB cable, revoke USB debugging authorizations on the phone, reconnect, and tap *Allow*.
- **Missing `scrcpy.exe` / `SDL3.dll`:** Use the built-in official downloader inside DEX4U or extract the latest Windows x64 archive from [Genymobile/scrcpy](https://github.com/Genymobile/scrcpy/releases) into `./scrcpy/`.
- **Xiaomi / POCO taps or APK install fail:** Enable **USB Debugging (Security settings)** in Developer Options.
- **No media metadata or notifications in Quick Panel:** Grant optional **Notification Access** to `DEX4U Launcher` in Android Settings.
- **Pattern lock not supported:** `UnlockPhoneDialog` supports PIN/password only; unlock pattern-locked devices directly on the phone.

---

## Known Limitations

- **Virtual Display & Desktop Mode (Samsung):** Recent Apps clearing issues and inability to set or change wallpapers were observed **only on Samsung devices**. Other OEMs / custom ROMs have **not** been tested yet.
- **DeX Mode phone preview:** Native Samsung DeX uses OS-level `overlay_display_devices`, which displays a preview on the phone screen while running.
- **Untested devices:** Only Samsung `SM-S721B` (Android 17) and POCO `M2102J20SG` (Android 12, older launcher build) were personally tested. Other devices are expected to work via standard ADB/scrcpy but are not listed as verified.

---

## Building from Source (Windows App)

```powershell
# Build Release & run unit tests (.NET 10 SDK required)
./build/scripts/build-windows.ps1 -Configuration Release -OutputDir publish\win-x64

# Package Windows Installer + Portable ZIP + SHA256SUMS.txt (Inno Setup 6 required)
./build/scripts/build-release.ps1 -LauncherApkPath path\to\DEX4U-Launcher.apk
```

See [`docs/android-release-secrets.md`](docs/android-release-secrets.md) for the GitHub Actions Secrets configuration used to sign `DEX4U-Launcher.apk` privately.

---

## Documentation

- [`docs/installation.md`](docs/installation.md) — Step-by-step installation guide
- [`docs/how-it-works.md`](docs/how-it-works.md) — Architecture & mode details
- [`docs/troubleshooting.md`](docs/troubleshooting.md) — Common errors and solutions
- [`docs/android-release-secrets.md`](docs/android-release-secrets.md) — Android release signing & GitHub Secrets setup
- [`CHANGELOG.md`](CHANGELOG.md) — Release history
- [`CONTRIBUTING.md`](CONTRIBUTING.md) — Contribution guidelines
- [`SECURITY.md`](SECURITY.md) — Security practices & reporting
- [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) — Third-party licenses & notices

---

## License

- **DEX4U Windows Desktop Application, Scripts, Tests & Installer** — Licensed under the **Apache License 2.0**. See [`LICENSE`](LICENSE).
- **DEX4U Launcher (`DEX4U-Launcher.apk`)** — **Proprietary License – All Rights Reserved**. Source code is closed and not included in this repository. See [`LICENSE-LAUNCHER.md`](LICENSE-LAUNCHER.md).
- **Third-Party Components** (`scrcpy`, ADB, SDL3, FFmpeg, libusb, .NET Runtime) — Governed by their own respective licenses. See [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).

> *AI Assistance Notice:* DEX4U was developed by **Hakan Bilim (`@blmhkn`)** with AI assistance. Feedback and bug reports are welcome via GitHub Issues.
