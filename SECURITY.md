# Security Policy

## Supported Versions

| Component | Version | Supported |
| --- | --- | --- |
| DEX4U Windows App | `1.2.0` | Yes |
| DEX4U Launcher (Android) | `3.45.1` | Yes |

## Security Practices in DEX4U

- **No saved passwords:** The `UnlockPhoneDialog` masks input, sends unlock keystrokes directly over local USB ADB (`input -d 0`), clears memory immediately after submission, and never writes PINs/passwords to disk, `settings.json`, logs, or Android logcat.
- **No hardcoded signing keys or API keys:** The Git repository excludes all signing keystores (`*.jks`, `*.keystore`), personal settings (`settings.json`), and diagnostic logs.
- **Verified downloads:** The built-in scrcpy installer accepts only official HTTPS GitHub release URLs from `Genymobile/scrcpy` and validates SHA-256 checksums against `SHA256SUMS.txt`.
- **Safe ADB inputs:** Package names, resolutions, DPI values, bitrates, and shortcut modifiers are validated and sanitized before invoking shell commands.
- **No elevation required:** `DEX4U.exe` runs as standard user (`asInvoker`), and the installer is per-user (`PrivilegesRequired=lowest`).
- **Least-privilege Android app:** `DEX4U Launcher` requests only normal permissions (`KILL_BACKGROUND_PROCESSES`, `ACCESS_NETWORK_STATE`, `ACCESS_WIFI_STATE`, `NFC`, `BLUETOOTH` maxSdk 30, `READ_PHONE_STATE`) plus opt-in Notification Listener access.

## Reporting a Vulnerability

If you discover a security vulnerability, please **do not open a public issue**. Instead, email:

**hknblm.works@gmail.com**

Include a clear description, reproduction steps, affected version (Windows / Android), and device model/Android version if relevant. You will receive an acknowledgement as soon as possible.
