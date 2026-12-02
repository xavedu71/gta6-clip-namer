; Installateur Inno Setup de GTA VI Clip Namer (compilé automatiquement par GitHub Actions)
#ifndef MyAppVersion
  #define MyAppVersion "1.1.0"
#endif
#define MyAppName "GTA VI Clip Namer"
#define MyAppExe "GtaClipNamer.exe"

[Setup]
AppId={{8F3C2B7E-4A1D-4E8B-9C55-6D2A9F1E7B30}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=FroZn
AppPublisherURL=https://github.com/xavedu71/gta6-clip-namer
AppSupportURL=https://github.com/xavedu71/gta6-clip-namer/issues
; Installation dans le profil de l'utilisateur : pas besoin des droits administrateur,
; et le programme peut écrire sa base (vehicules.csv) et son journal à côté de lui.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\GtaClipNamer
DisableProgramGroupPage=yes
DisableDirPage=auto
OutputDir=Output
OutputBaseFilename=GtaClipNamer-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
