# Installation Guide

## 1. Windows Application

### Option A — Windows Installer (`DEX4U-Setup-x64.exe`)
1. Download `DEX4U-Setup-x64.exe` from GitHub Releases.
2. Verify the SHA-256 checksum against `SHA256SUMS.txt` (optional):
   ```powershell
   Get-FileHash DEX4U-Setup-x64.exe -Algorithm SHA256
   ```
3. Run the installer. No administrator rights are required — it installs per-user into `%LocalAppData%\Programs\DEX4U`.
4. Choose whether to create a Desktop shortcut, then launch **DEX4U**.

### Option B — Portable ZIP (`DEX4U-Portable-x64.zip`)
1. Download `DEX4U-Portable-x64.zip` from GitHub Releases.
2. Extract all files into any folder you have write access to (e.g., `C:\Tools\DEX4U`).
3. Run `DEX4U.exe`. Settings (`settings.json`) are stored right next to the executable.

## 2. Official `scrcpy` Setup

DEX4U relies on official **Genymobile scrcpy** for mirroring and virtual displays:
- **Automatic (recommended):** Click the **Install** button on the top banner in DEX4U. It downloads only from official `https://github.com/Genymobile/scrcpy/releases` and verifies `SHA256SUMS.txt`.
- **Manual:** Download the Windows x64 archive from `https://github.com/Genymobile/scrcpy/releases` and extract **all** files (do not copy `scrcpy.exe` alone — `SDL3.dll`, `adb.exe`, `scrcpy-server`, and FFmpeg DLLs must stay side by side) into `./scrcpy/`.

## 3. Android USB Debugging

1. Open **Settings → About phone → Software information**.
2. Tap **Build number** 7 times to enable **Developer options**.
3. Open **Developer options** and enable **USB debugging**.
4. **Xiaomi / POCO / Redmi users:** Also enable **USB debugging (Security settings)** and **Install via USB**.
5. Connect the phone using a data-capable USB cable and tap **Allow** (*Always allow from this computer*).

## 4. Android Launcher APK (Optional — Required for `DEX4U Desktop`)

`DEX4U-Launcher.apk` is provided as a separate download on GitHub Releases:

```powershell
# Using adb from your scrcpy folder
.\scrcpy\adb.exe install -r DEX4U-Launcher.apk

# Grant optional READ_PHONE_STATE for accurate Dual-SIM / eSIM signal bars
.\scrcpy\adb.exe shell pm grant com.blmhkn.dex4u.launcher android.permission.READ_PHONE_STATE
```

For full notifications and album art in the Quick Panel, enable **Notification Access** for **DEX4U Desktop** in Android settings (or click *Bildirim İznini Aç* inside the panel).
