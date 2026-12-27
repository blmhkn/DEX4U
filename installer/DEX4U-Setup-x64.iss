; DEX4U (DeX for you) — Windows Setup Script (Inno Setup 6)
; Developer: Hakan Bilim (@blmhkn) — hknblm.works@gmail.com
; Per-user install (no admin rights required)
; Note: Android Launcher APK is released separately as DEX4U-Launcher.apk on GitHub Releases.

#define MyAppName "DEX4U"
#define MyAppFullName "DEX4U – DeX for you"
#define MyAppVersion "1.2.0"
#define MyAppPublisher "Hakan Bilim (@blmhkn)"
#define MyAppURL "https://github.com/blmhkn/DEX4U"
#define MyAppExeName "DEX4U.exe"

[Setup]
AppId={{8E4B2F61-5D3A-4C9E-B172-9A0C6E4D2F18}
AppName={#MyAppName}
AppVerName={#MyAppFullName} v{#MyAppVersion}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\DEX4U
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=DEX4U-Setup-x64
SetupIconFile=..\src\Windows\DEXForAndroid\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppFullName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=auto

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\win-x64\DEX4U.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\Windows\DEX_for_Android_Launcher.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName}"; Flags: nowait postinstall skipifsilent
