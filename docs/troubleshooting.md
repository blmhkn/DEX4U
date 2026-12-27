# Troubleshooting

## Device Not Detected
- Make sure you are using a **data-capable** USB cable (some charging cables do not carry data).
- Enable **USB Debugging** in Android Developer Options.
- Try a different USB port (prefer motherboard rear USB ports over unpowered hubs).
- Click **Diagnostics** inside DEX4U to verify `adb.exe` status.

## Device Shows `unauthorized`
- Unlock your phone screen and tap **Allow** on the *"Allow USB debugging?"* prompt.
- Check *"Always allow from this computer"* so you are not asked every session.
- If the prompt never appears, go to **Developer options → Revoke USB debugging authorizations**, reconnect the cable, and try again.

## `SDL3.dll` or Dependencies Missing
- Do **not** copy `scrcpy.exe` by itself.
- Extract the **entire** official Genymobile scrcpy Windows x64 archive into `./scrcpy/`, or use DEX4U's built-in **Install** button.

## Xiaomi / POCO / Redmi Input or APK Install Fails
- Enable **Developer options → USB debugging (Security settings)** and **Install via USB**.
- If you see `INSTALL_FAILED_USER_RESTRICTED`, temporarily enable USB installation, confirm the prompt on your phone screen, and retry.

## Unlock Dialog Does Not Unlock Phone
- `UnlockPhoneDialog` supports **PIN and password** locks only. Pattern locks must be unlocked directly on the phone.
- Ensure **USB debugging (Security settings)** is enabled on Xiaomi/POCO/Redmi devices so `input -d 0` is allowed.

## Recent Apps / Wallpaper Bugs in Virtual Display or Desktop Mode
- These issues were observed on **Samsung** devices using experimental system desktop modes. Use **DEX4U Desktop** for full folder, wallpaper, and recent-app management, or **DeX Mode** for native Samsung DeX.

## Power Saving Shows Off While Charging
- On Android, `PowerManager.isPowerSaveMode()` may report `false` while plugged into USB. Update to **DEX4U Launcher `v3.45.1`+** and **DEX4U `v1.2.0`+**, which read `Settings.Global.low_power` and invoke both `low_power` and `cmd power set-mode`.

## No Notifications or Album Art in Quick Panel
- Grant **Notification Access** to **DEX4U Desktop** in Android Settings (`Bildirim İznini Aç` inside the panel). This permission is strictly local; DEX4U does not transmit data externally.

## Orphan `scrcpy.exe` or Stuck Overlay Display
- DEX4U uses a Windows Job Object to clean up child processes on exit. If you force-killed something earlier, close any leftover `scrcpy.exe` in Task Manager.
- To manually reset Samsung DeX overlay display:
  ```powershell
  .\scrcpy\adb.exe shell settings delete global overlay_display_devices
  ```
