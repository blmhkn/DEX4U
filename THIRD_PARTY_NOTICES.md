# Third-Party Notices

DEX4U does not bundle modified copies of third-party binaries inside its Git repository. When running DEX4U, users install the official **Genymobile scrcpy** Windows x64 package (either manually into `./scrcpy/` or via DEX4U's built-in official GitHub Release downloader with SHA-256 verification).

## DEX4U Licensing Split

- **DEX4U Windows Desktop Application, Scripts & Tools** (`src/Windows/`, `tests/`, `installer/`, `build/scripts/`): Licensed under the **Apache License 2.0** (see [`LICENSE`](LICENSE)).
- **DEX4U Launcher (`DEX4U-Launcher.apk`)**: **Proprietary License – All Rights Reserved** (see [`LICENSE-LAUNCHER.md`](LICENSE-LAUNCHER.md)). Distributed separately as a signed binary; source code is not included in this public repository.

## Third-Party Components

| Component | Author / Source | License | Notes |
| --- | --- | --- | --- |
| **scrcpy** | [Genymobile/scrcpy](https://github.com/Genymobile/scrcpy) | Apache License 2.0 | Screen mirroring, virtual display, and UHID control (`scrcpy.exe`, `scrcpy-server`). |
| **Android Platform Tools (ADB)** | Google LLC / AOSP | Apache License 2.0 / Android SDK Terms | Device communication (`adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`). |
| **SDL3** | [libsdl-org/SDL](https://github.com/libsdl-org/SDL) | zlib License | Windowing, input, and audio output (`SDL3.dll`) shipped with official scrcpy. |
| **FFmpeg** | [FFmpeg Project](https://ffmpeg.org/) | LGPL v2.1+ | Video/audio decoding libraries (`avcodec`, `avformat`, `avutil`, `swresample`) shipped with official scrcpy. |
| **libusb** | [libusb/libusb](https://github.com/libusb/libusb) | LGPL v2.1+ | USB communication (`libusb-1.0.dll`) shipped with official scrcpy. |
| **.NET 10 Runtime / WPF** | Microsoft Corporation | MIT License | Bundled in self-contained Release builds of `DEX4U.exe`. |
| **Inno Setup 6** | Jordan Russell / Martijn Laan | Inno Setup License | Used to compile `DEX4U-Setup-x64.exe` (build tool only). |

## Official Distribution Compliance

- Official Genymobile `scrcpy` packages include their own `LICENSE.txt` (Apache-2.0) and notice files.
- DEX4U never redistributes unofficial or patched `scrcpy` / `adb` binaries.
- Users downloading `DEX4U-Setup-x64.exe` or `DEX4U-Portable-x64.zip` obtain `scrcpy` directly from `https://github.com/Genymobile/scrcpy/releases`.
- When redistributing DEX4U Windows binaries or derivatives, preserve `LICENSE` and `THIRD_PARTY_NOTICES.md`.
- Android and Samsung DeX are trademarks of Google LLC and Samsung Electronics Co., Ltd., respectively. DEX4U is an independent project and is not affiliated with or endorsed by Google or Samsung.
