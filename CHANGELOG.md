# Changelog

All notable changes to **DEX4U** (*DeX for you*) are documented here.

## [1.2.0] — 2026-12-27

*Bundled companion launcher: **DEX4U Launcher v3.45.1** (`versionCode=105`)*

### Added
- **How It Works Dialog (`TR / EN`)** next to `Normal Mirror` on the Home dashboard: explains every mode, known Samsung-specific quirks, automatic Developer Options toggling, required Developer Options, AI-assisted development disclosure, licensing roadmap, and developer contact.
- **RAM Boost & Exclusion Manager** on the `DEX4U.exe` bottom taskbar: left-click closes non-excluded background 3rd-party / hidden recent apps (always protecting `DEX4U Launcher` and system components) and reports freed MB; right-click opens a borderless white exclusion list persisted in `settings.json`.
- **File Upload to Phone Downloads** via taskbar upload button or drag-and-drop onto the bottom bar (`adb push` to `/sdcard/Download/` + media scanner refresh).
- **Secure Unlock Phone Dialog** (`UnlockPhoneDialog`): masked PIN/password entry sent directly over local USB ADB (`input -d 0`), never saved or logged, with optional *"Turn off phone screen after unlocking"*.
- **Phone Lock Action (`LOCK_PHONE`)** from the Start Menu power icon and User & Personalization Hub (`input -d 0 keyevent 223`).
- **Windows 11-Style Start Menu** in `DEX4U Launcher`:
  - Compact borderless pill search bar.
  - Independent `Pinned` strip (`drawer_pinned_v1`, separate from bottom taskbar pins).
  - Read-only automatic **Category View** (brand folders + smart categories) and editable **Grid View** with unified borderless `2×2` squircle folder cards.
  - Cursor-anchored flat right-click menus (`Pin to Start`, `Pin to Taskbar`, `Add to Desktop`, folder management, `App Info`) working inside Start Menu and open folder popups.
- **User & Personalization Hub** in taskbar profile click: avatar/name, live Auto-Sync toggle, connected accounts shortcuts, theme/wallpaper/Start view/touchpad toggles, `Restart Launcher`, `Lock Phone`, and quick Android settings.
- **One UI 7-Inspired Quick Panel & Notification Center** in smoky charcoal Dark Mode with live **Wi-Fi / Bluetooth** pill toggles, `4×2` quick circles, embedded fixed-height **Media Player card** (replacing taskbar media pill), live **Volume Slider**, and notifications.
- **Battery Quick Menu** matching the Network/SIM menu with live **Power Saving** toggle (`low_power` + `cmd power set-mode`).
- **Equalized Dual-SIM / eSIM** indicator with symmetric `↓↑` arrows and clickable USB tethering / Mobile Data / Hotspot popup.
- **Phone-Only Trackpad Mode** and modern theme-aware cursor (`DexCursorView`).
- **Desktop Marquee Selection**, **HyperOS/One UI 2×2 Large Folders**, and **smooth anti-aliased app icons**.

### Changed
- `DEX4U.exe` bottom taskbar (`VirtualDisplayBottomBar`), its `Etkinlikler (|||)` / right-click popups, and `UnlockPhoneDialog` now stay consistently crisp white/light and borderless regardless of Dark Mode.
- Dark Mode across `DEX4U Launcher` switched from bluish-navy to neutral smoky charcoal (`#1B1B1B`–`#282828`), with fully opaque `#FF1E1E1E` right-click menus.
- System color palette now prioritizes Samsung `wallpapertheme_color` before AOSP `system_accent1_*`.
- `DEX4U.exe` bottom bar & top-left nav bar now locate the main `SDL_app` window via `EnumWindows` (preventing tooltip window hijacking when hovering `×`).
- Settings sub-pages launched from taskbar/quick settings open fullscreen on the main virtual display even when Window mode is selected.
- Top-row desktop widgets are positioned higher to stay clear above the open Start Menu.

### Fixed
- Fixed `GridLayout.setColumnCount` crash when switching between Start Menu `Category` and `Grid` views.
- Fixed context menu rendering behind `folderOverlay` when right-clicking apps inside open folders.
- Fixed Power Saving toggle state mismatch while charging over USB.
- Fixed `LOCK_PHONE` false disconnect warning after APK upgrade or launcher restart on a virtual display.
- Fixed freeform window popups unexpectedly overriding fullscreen app launches.
- Fixed album art stretching the embedded Quick Panel media card vertically.
- Fixed `UnlockPhoneDialog` light-mode contrast bleed from global Dark Mode `TextBlock` / `CheckBox` styles.
- Fixed floating bottom bar / nav bar startup flash of Back/Home/Recents buttons on `DEX4U Desktop`.
