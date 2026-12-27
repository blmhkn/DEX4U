# How DEX4U Works

DEX4U orchestrates official **scrcpy**, **ADB**, and the optional **DEX4U Launcher** companion app without modifying Android system partitions or requiring root access.

## Architecture Overview

- **Windows Client (`src/Windows/DEXForAndroid/`):** `.NET 10` WPF MVVM desktop app. Handles device detection, capability probing, process lifecycle (Windows Job Object), bridge logcat listener, floating nav/bottom bars, RAM cleaner, file uploader, and secure unlock dialog.
- **CLI Launcher (`src/Windows/DEX_for_Android_Launcher.bat`):** Interactive menu when double-clicked directly, or headless `--run` mode when driven by `DEX4U.exe`.
- **Android Companion (`DEX4U-Launcher.apk`, proprietary binary):** Lightweight Java Android app (`com.blmhkn.dex4u.launcher`, `minSdk=29`, `targetSdk=35`). Distributed separately as a signed APK (see [`LICENSE-LAUNCHER.md`](../LICENSE-LAUNCHER.md)); source code is not included in the public repository. Acts as a `SECONDARY_HOME` desktop launcher when running on a virtual display and sends structured actions (`DEX4U_ACTION:` / `DEX4U_LAUNCH:`) back to Windows over ADB logcat.

## Mode Breakdown

### DeX Mode (Samsung)
- Enables `overlay_display_devices` (*Simulate Secondary Displays*) automatically via ADB using your selected profile (720p–4K + UltraWide, optional custom DPI).
- Launches scrcpy attached to that display ID (`--display-id=<id>`) with `--stay-awake`.
- Because Android creates the overlay display at the OS level, a system preview is shown on the phone screen.
- **Automatic cleanup:** When you stop DeX Mode or exit DEX4U, `overlay_display_devices` is automatically cleared back to normal.

### Normal Mirror vs. Fast Mirror
- **Normal Mirror:** Uses `--mouse=uhid --keyboard=uhid` (`mouse bind`) with low-latency audio buffering (`opus`, `120ms`/`20ms` buffers).
- **Fast Mirror:** Drops UHID binding for the lightest possible overhead.

### Virtual Display & Desktop Mode
- Creates an independent scrcpy virtual display (`--new-display`) with **no** preview on the phone screen.
- Devices with Android Desktop Launcher support (Google Pixel, Samsung, or custom ROMs such as PixelOS) may provide a native desktop shell.
- **Desktop Mode** adds `--vd-desktop-mode` for multi-window desktop behavior.
- **Known Samsung limitations:** Recent Apps clearing issues and wallpaper add/change issues were observed on Samsung devices; other brands have not been tested yet and are expected to work smoothly.

### DEX4U Desktop (`DEX4U Launcher`)
- Launches a clean virtual display with `--mouse=sdk`, `--no-vd-system-decorations`, and `--stay-awake`, then opens `com.blmhkn.dex4u.launcher`.
- Supports **Fullscreen** (all apps open fullscreen on the main virtual display via `--windowingMode 1`) and **Window Mode** (Android 15+ only; opens each app in a separate resizable Windows window).
- **Bottom Taskbar (`VirtualDisplayBottomBar`):** Back, Home, Recents popup, Fullscreen/Window toggle, **RAM Boost** (left-click cleans non-excluded background apps; right-click manages exclusions), **File Upload** to `/sdcard/Download/` (click or drag-and-drop), Screenshot, and Pinnable floating dock.
- **Secure Unlock:** When the phone is locked, `UnlockPhoneDialog` sends masked PIN/password directly to display `#0` (`input -d 0`) and clears memory immediately. Nothing is stored or logged.
- **Phone Lock (`LOCK_PHONE`):** The Start Menu power button locks only the physical phone screen (`input -d 0 keyevent 223`) while keeping the DEX4U desktop ready to unlock again from PC.
- **Power Saving Toggle:** Uses `settings put global low_power 1/0` + `cmd power set-mode 1/0` so status stays accurate even while charging over USB.
