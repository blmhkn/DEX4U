@echo off
setlocal EnableExtensions DisableDelayedExpansion

rem ============================================================
rem DEX for Android - Windows launcher
rem Uses the official Genymobile scrcpy package.
rem Place this BAT beside the "scrcpy" folder, or install scrcpy on PATH.
rem Optional headless CLI (used by DEX-for-Android.exe):
rem   DEX_for_Android_Launcher.bat --run --mode <1-5> --res <WxH/DPI> --bitrate <5M|10M|16M> --hotkey <mod>
rem ============================================================

set "ROOT=%~dp0"
set "LOCAL_SCRCPY=%ROOT%scrcpy\scrcpy.exe"
set "SCRCPY_EXE="
set "MODE=1"
set "RES=1920x1080/200"
set "BITRATE=16M"
set "HOTKEY=lalt"
set "START_APP="
set "MOUSE_MODE=uhid"
set "AUDIO_CODEC=opus"
set "AUDIO_BUFFER=120"
set "AUDIO_OUT_BUFFER=20"
set "AUDIO_BITRATE=192K"
set "HEADLESS=0"
set "CONFIG=%LOCALAPPDATA%\dex-any-os"
set "SETTINGS=%CONFIG%\settings.txt"

call :ParseArgs %*
if errorlevel 1 exit /b 3

if "%HEADLESS%"=="1" goto HEADLESS_RUN

call :LoadSettings
title DEX for Android - Launcher
color 0B
call :FindScrcpy
if not defined SCRCPY_EXE call :OfferInstall
if not defined SCRCPY_EXE (
  echo.
  echo [ERROR] scrcpy was not found.
  echo Download the official Windows package from:
  echo https://github.com/Genymobile/scrcpy/releases
  pause
  exit /b 1
)

:MENU
cls
echo ============================================================
echo                     DEX for Android
echo ============================================================
echo.
echo Device profile: Universal Android (ADB auto-detect)
echo scrcpy: %SCRCPY_EXE%
echo Resolution setting: %RES%
echo Video bitrate: %BITRATE%
echo.
echo  1. Virtual display - Standard desktop
echo  2. Virtual display - Android Desktop Mode
echo  3. Virtual display - 16:10 (1920x1200 / 200 DPI)
echo  4. Mirror phone screen - Mouse and keyboard enabled
echo  5. Mirror phone screen - Fast/simple mode (no control)
echo.
echo  R. Resolution / bitrate settings
echo  S. scrcpy / ADB diagnostics
echo  E. Exit
echo.
choice /C 12345RSE /N /M "Select: "
if errorlevel 8 exit /b 0
if errorlevel 7 goto DIAG
if errorlevel 6 goto SETTINGS_MENU
if errorlevel 5 (set "MODE=5"&goto LAUNCH)
if errorlevel 4 (set "MODE=4"&goto LAUNCH)
if errorlevel 3 (set "MODE=3"&goto LAUNCH)
if errorlevel 2 (set "MODE=2"&goto LAUNCH)
if errorlevel 1 (set "MODE=1"&goto LAUNCH)

:HEADLESS_RUN
call :ValidateMode
if errorlevel 1 (
  echo [ERROR] Invalid mode: %MODE%. Expected 1, 2, 3, 4, or 5.
  exit /b 3
)
call :FindScrcpy
if not defined SCRCPY_EXE (
  echo [ERROR] scrcpy was not found. Place scrcpy in "%ROOT%scrcpy\" or add it to PATH.
  exit /b 1
)
call :CheckDependencies
if errorlevel 1 (
  echo [ERROR] Required scrcpy files are missing or scrcpy cannot start.
  exit /b 2
)
echo [INFO] Launcher root: %ROOT%
echo [INFO] scrcpy path: %SCRCPY_EXE%
echo [INFO] Mode: %MODE% ^| Resolution: %RES% ^| Bitrate: %BITRATE% ^| Hotkey: %HOTKEY% ^| Mouse: %MOUSE_MODE%
if defined START_APP echo [INFO] Start app: %START_APP%
call :ExecScrcpyMode
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
  echo [ERROR] scrcpy exit code: %RC%
  echo [ERROR] Check USB debugging authorization, cable, and device connection.
)
exit /b %RC%

:ExecScrcpyMode
set "START_APP_ARG="
if defined START_APP set "START_APP_ARG=--start-app=%START_APP%"
set "MOUSE_BIND_ARG="
if /I "%MOUSE_MODE%"=="sdk" set "MOUSE_BIND_ARG=--mouse-bind=++++:++++"
set "AUDIO_ARGS=--audio-codec=%AUDIO_CODEC% --audio-buffer=%AUDIO_BUFFER% --audio-output-buffer=%AUDIO_OUT_BUFFER%"
if /I "%AUDIO_CODEC%"=="opus" set "AUDIO_ARGS=%AUDIO_ARGS% --audio-bit-rate=%AUDIO_BITRATE%"
if /I "%AUDIO_CODEC%"=="aac" set "AUDIO_ARGS=%AUDIO_ARGS% --audio-bit-rate=%AUDIO_BITRATE%"
if "%MODE%"=="1" (
  echo [INFO] Launching standard virtual display...
  "%SCRCPY_EXE%" --new-display=%RES% --mouse=%MOUSE_MODE% %MOUSE_BIND_ARG% --keyboard=uhid --shortcut-mod=%HOTKEY% -b %BITRATE% --keep-active %AUDIO_ARGS% %START_APP_ARG%
) else if "%MODE%"=="2" (
  echo [INFO] Launching Android Desktop Mode...
  "%SCRCPY_EXE%" --new-display=%RES% --vd-desktop-mode --mouse=%MOUSE_MODE% %MOUSE_BIND_ARG% --keyboard=uhid --shortcut-mod=%HOTKEY% -b %BITRATE% --keep-active %AUDIO_ARGS% %START_APP_ARG%
) else if "%MODE%"=="3" (
  echo [INFO] Launching 16:10 virtual display...
  "%SCRCPY_EXE%" --new-display=1920x1200/200 --mouse=%MOUSE_MODE% %MOUSE_BIND_ARG% --keyboard=uhid --shortcut-mod=%HOTKEY% -b %BITRATE% --keep-active %AUDIO_ARGS% %START_APP_ARG%
) else if "%MODE%"=="4" (
  echo [INFO] Mirroring phone screen with mouse and keyboard control...
  "%SCRCPY_EXE%" --mouse=%MOUSE_MODE% --keyboard=uhid --shortcut-mod=%HOTKEY% -b %BITRATE% --keep-active %AUDIO_ARGS%
) else if "%MODE%"=="5" (
  echo [INFO] Fast/simple phone mirroring - scrcpy defaults, no UHID control flags...
  "%SCRCPY_EXE%" %AUDIO_ARGS%
)
exit /b %ERRORLEVEL%

:LAUNCH
call :FindScrcpy
if not defined SCRCPY_EXE (
  echo [ERROR] scrcpy was not found.
  pause
  goto MENU
)

call :CheckDependencies
if errorlevel 1 (
  echo.
  echo Required scrcpy files are missing or scrcpy cannot start.
  choice /C YN /N /M "Download the official scrcpy 5.2 Windows x64 package? [Y/N]: "
  if errorlevel 2 goto MENU
  call :DownloadOfficial
  if errorlevel 1 goto MENU
  set "SCRCPY_EXE=%ROOT%scrcpy\scrcpy.exe"
)

echo.
call :ExecScrcpyMode

set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" (
  echo scrcpy exit code: %RC%
  echo Check USB debugging authorization, cable, and device connection.
)
echo.
choice /C RMX /N /M "[R] Retry same mode  [M] Main menu  [X] Exit: "
if errorlevel 3 exit /b 0
if errorlevel 2 goto MENU
goto LAUNCH

:SETTINGS_MENU
cls
echo ============================================================
echo                 Resolution / bitrate settings
echo ============================================================
echo Current resolution: %RES%
echo Current bitrate: %BITRATE%
echo.
echo 1. 1920x1080 / 200 DPI (recommended)
echo 2. 1920x1080 / 160 DPI (compact)
echo 3. 1920x1200 / 200 DPI (16:10)
echo 4. 2560x1440 / 240 DPI (QHD)
echo 5. 3840x2160 / 320 DPI (4K - high resource use)
echo 6. Bitrate 16 Mbps
echo 7. Bitrate 10 Mbps
echo 8. Bitrate 5 Mbps
echo B. Back
choice /C 12345678B /N /M "Select: "
if errorlevel 9 goto MENU
if errorlevel 8 (set "BITRATE=5M"&goto SAVE)
if errorlevel 7 (set "BITRATE=10M"&goto SAVE)
if errorlevel 6 (set "BITRATE=16M"&goto SAVE)
if errorlevel 5 (set "RES=3840x2160/320"&goto SAVE)
if errorlevel 4 (set "RES=2560x1440/240"&goto SAVE)
if errorlevel 3 (set "RES=1920x1200/200"&goto SAVE)
if errorlevel 2 (set "RES=1920x1080/160"&goto SAVE)
if errorlevel 1 (set "RES=1920x1080/200"&goto SAVE)

:SAVE
if not exist "%CONFIG%" mkdir "%CONFIG%" >nul 2>&1
>"%SETTINGS%" echo %RES%
>>"%SETTINGS%" echo %BITRATE%
echo Settings saved.
pause
goto MENU

:DIAG
cls
echo ============================================================
echo                    scrcpy / ADB diagnostics
echo ============================================================
echo.
"%SCRCPY_EXE%" --version
echo.
echo ADB devices:
if exist "%ROOT%scrcpy\adb.exe" (
  "%ROOT%scrcpy\adb.exe" devices -l
) else (
  where adb.exe 2>nul
  adb devices -l 2>nul
)
echo.
echo SDL3.dll:
for %%F in ("%SCRCPY_DIR%SDL3.dll" "%ROOT%scrcpy\SDL3.dll") do if exist "%%~F" echo Found: %%~F
call :CheckDependencies
if errorlevel 1 echo [WARNING] A dependency or scrcpy startup check failed.
echo.
pause
goto MENU

:FindScrcpy
set "SCRCPY_EXE="
if exist "%LOCAL_SCRCPY%" (
  set "SCRCPY_EXE=%LOCAL_SCRCPY%"
  exit /b 0
)
for /f "delims=" %%P in ('where scrcpy.exe 2^>nul') do (
  if exist "%%~dpPSDL3.dll" (
    set "SCRCPY_EXE=%%P"
    exit /b 0
  )
)
for /d %%G in ("%LOCALAPPDATA%\Microsoft\WinGet\Packages\Genymobile.scrcpy_*") do (
  for /f "delims=" %%E in ('dir /b /s "%%~G\scrcpy.exe" 2^>nul') do (
    if exist "%%~dpESDL3.dll" (
      set "SCRCPY_EXE=%%E"
      exit /b 0
    )
  )
)
for /f "delims=" %%P in ('where scrcpy.exe 2^>nul') do (
  set "SCRCPY_EXE=%%P"
  exit /b 0
)
exit /b 0

:CheckDependencies
if not defined SCRCPY_EXE exit /b 1
for %%F in ("%SCRCPY_EXE%") do set "SCRCPY_DIR=%%~dpF"
if not exist "%SCRCPY_DIR%SDL3.dll" (
  echo [WARNING] SDL3.dll was not found beside scrcpy.exe: %SCRCPY_DIR%
  exit /b 1
)
"%SCRCPY_EXE%" --version >nul 2>&1
if errorlevel 1 (
  echo [WARNING] scrcpy could not start. Check DLL dependencies and runtime files.
  exit /b 1
)
if "%HEADLESS%"=="1" (
  if "%MODE%"=="4" exit /b 0
  if "%MODE%"=="5" exit /b 0
)
"%SCRCPY_EXE%" --help 2>&1 | findstr /C:"--new-display" >nul
if errorlevel 1 (
  echo [WARNING] This scrcpy build does not support --new-display.
  exit /b 1
)
exit /b 0

:ParseArgs
if "%~1"=="" exit /b 0
if /I "%~1"=="--run" (
  set "HEADLESS=1"
  shift
  goto ParseArgs
)
if /I "%~1"=="--mode" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --mode.
    exit /b 1
  )
  set "MODE=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--res" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --res.
    exit /b 1
  )
  set "RES=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--bitrate" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --bitrate.
    exit /b 1
  )
  set "BITRATE=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--hotkey" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --hotkey.
    exit /b 1
  )
  set "HOTKEY=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--start-app" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --start-app.
    exit /b 1
  )
  set "START_APP=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--mouse" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --mouse.
    exit /b 1
  )
  set "MOUSE_MODE=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--audio-codec" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --audio-codec.
    exit /b 1
  )
  set "AUDIO_CODEC=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--audio-buffer" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --audio-buffer.
    exit /b 1
  )
  set "AUDIO_BUFFER=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--audio-out-buffer" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --audio-out-buffer.
    exit /b 1
  )
  set "AUDIO_OUT_BUFFER=%~2"
  shift
  shift
  goto ParseArgs
)
if /I "%~1"=="--audio-bitrate" (
  if "%~2"=="" (
    echo [ERROR] Missing value for --audio-bitrate.
    exit /b 1
  )
  set "AUDIO_BITRATE=%~2"
  shift
  shift
  goto ParseArgs
)
echo [ERROR] Unknown argument: %~1
exit /b 1

:ValidateMode
if "%MODE%"=="1" exit /b 0
if "%MODE%"=="2" exit /b 0
if "%MODE%"=="3" exit /b 0
if "%MODE%"=="4" exit /b 0
if "%MODE%"=="5" exit /b 0
exit /b 1

:OfferInstall
where winget.exe >nul 2>&1
if errorlevel 1 exit /b 0
echo scrcpy was not found. Install the official Genymobile package with WinGet?
choice /C YN /N /M "Y/N: "
if errorlevel 2 exit /b 0
winget install --id Genymobile.scrcpy --exact --source winget
call :FindScrcpy
exit /b 0

:DownloadOfficial
set "ZIP=%TEMP%\scrcpy-win64-v5.2.zip"
set "URL=https://github.com/Genymobile/scrcpy/releases/download/v5.2/scrcpy-win64-v5.2.zip"
echo Downloading official scrcpy 5.2 Windows x64 package...
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; Invoke-WebRequest -Uri '%URL%' -OutFile '%ZIP%'; New-Item -ItemType Directory -Force -Path '%ROOT%scrcpy' | Out-Null; $extract='%TEMP%\scrcpy-extract-dex'; if(Test-Path $extract){Remove-Item $extract -Recurse -Force}; Expand-Archive -LiteralPath '%ZIP%' -DestinationPath $extract -Force; $exe=Get-ChildItem $extract -Filter scrcpy.exe -Recurse | Select-Object -First 1; if(!$exe){throw 'scrcpy.exe was not found in the archive'}; Copy-Item -Path ($exe.Directory.FullName+'\*') -Destination '%ROOT%scrcpy' -Recurse -Force"
if errorlevel 1 (
  echo Download or extraction failed.
  exit /b 1
)
if not exist "%LOCAL_SCRCPY%" exit /b 1
set "SCRCPY_EXE=%LOCAL_SCRCPY%"
call :CheckDependencies
exit /b %ERRORLEVEL%

:LoadSettings
if exist "%SETTINGS%" (
  <"%SETTINGS%" set /p "RES=" 2>nul
  for /f "usebackq skip=1 delims=" %%B in ("%SETTINGS%") do set "BITRATE=%%B"
)
exit /b 0
