; Clipwave Windows installer (Inno Setup 7).
; Build: powershell -File scripts\publish.ps1  then  Cache\inno\ISCC.exe installer\clipwave.iss
; Publishes dist\ClipwaveSetup-<versao>.exe next to the portable zip.
#define AppName "Clipwave"
#define AppVersion "0.3.0"
#define AppPublisher "Marlon Vitorino"
#define AppUrl "https://github.com/MarlonVitorinoo/clipwave"

[Setup]
AppId={{557E37E5-5D17-4177-BDEC-8811103952DC}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Clipwave
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=ClipwaveSetup-{#AppVersion}
SetupIconFile=..\build\clipwave.ico
UninstallDisplayIcon={app}\Clipwave.exe
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Auto-update writes into {app}, so the per-user default dir must stay writable.

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Self-contained publish output (no .NET runtime required on the user's machine).
Source: "..\dist\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Clipwave.exe"
Name: "{autoprograms}\Desinstalar {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Clipwave.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Clipwave.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
