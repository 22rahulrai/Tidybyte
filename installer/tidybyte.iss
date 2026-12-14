; Tidybyte installer (Inno Setup 6). Per-user install, no admin prompt.
; Build with build-installer.ps1 (publishes the app first), or:
;   ISCC.exe /DAppVersion=0.1.0 installer\tidybyte.iss
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
; AppId identifies Tidybyte for upgrades/uninstall. Never change it once released.
AppId={{A3E1C7D4-5B2F-4E8A-9C61-7F0D2B4E9A13}
AppName=Tidybyte
AppVersion={#AppVersion}
AppVerName=Tidybyte {#AppVersion}
AppPublisher=22rahulrai
DefaultDirName={localappdata}\Programs\Tidybyte
DefaultGroupName=Tidybyte
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=Tidybyte-Setup-{#AppVersion}
UninstallDisplayIcon={app}\Tidybyte.exe
SetupIconFile=..\src\Tidybyte\Assets\tidybyte.ico
UninstallDisplayName=Tidybyte
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\publish\Tidybyte.exe"; DestDir: "{app}"; Flags: ignoreversion
; Rules are read from <exe folder>\rules (AppShell.cs). Replace on upgrade; drop stale ones.
Source: "..\dist\publish\rules\*.json"; DestDir: "{app}\rules"; Flags: ignoreversion

[InstallDelete]
Type: files; Name: "{app}\rules\*.json"

[Icons]
Name: "{group}\Tidybyte"; Filename: "{app}\Tidybyte.exe"
Name: "{autodesktop}\Tidybyte"; Filename: "{app}\Tidybyte.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Tidybyte.exe"; Description: "Launch Tidybyte"; Flags: nowait postinstall skipifsilent
