; Installateur Inno Setup de Leonida Studio (ex GTA VI Clip Namer), compilé automatiquement par GitHub Actions
#ifndef MyAppVersion
  #define MyAppVersion "4.3.2"
#endif
#define MyAppName "Leonida Studio"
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
SetupIconFile=..\assets\app.ico
WizardImageFile=wizard-large.bmp
WizardSmallImageFile=wizard-small.bmp
CloseApplications=force
RestartApplications=no
RestartApplications=no
UninstallDisplayName={#MyAppName}
; même AppId que GTA VI Clip Namer : la mise à jour remplace l'ancienne version au même endroit

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "updatecheck"; Description: "Me prévenir des mises à jour (notification au démarrage de Windows)"; GroupDescription: "Mises à jour :"

[Files]
Source: "..\publish\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
; logo sous un nouveau nom de fichier : Windows ne peut pas réutiliser l'ancienne icône en cache
Source: "..\assets\app.ico"; DestDir: "{app}"; DestName: "leonida.ico"; Flags: ignoreversion
Source: "..\fonts\OFL-*.txt"; DestDir: "{app}\licences"; Flags: ignoreversion

[InstallDelete]
; anciens raccourcis « GTA VI Clip Namer » (renommé Leonida Studio)
Type: files; Name: "{autoprograms}\GTA VI Clip Namer.lnk"
Type: files; Name: "{autodesktop}\GTA VI Clip Namer.lnk"
Type: files; Name: "{userstartup}\GTA VI Clip Namer - mises à jour.lnk"
Type: files; Name: "{autoprograms}\GTA 6 Clip Namer.lnk"
Type: files; Name: "{autodesktop}\GTA 6 Clip Namer.lnk"
Type: files; Name: "{autoprograms}\GtaClipNamer.lnk"
Type: files; Name: "{autodesktop}\GtaClipNamer.lnk"
Type: files; Name: "{autoprograms}\Clip Namer.lnk"
Type: files; Name: "{autodesktop}\Clip Namer.lnk"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; IconFilename: "{app}\leonida.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; IconFilename: "{app}\leonida.ico"; Tasks: desktopicon
; vérification silencieuse des mises à jour à chaque ouverture de session (notification seulement s'il y en a une)
Name: "{userstartup}\{#MyAppName} - mises à jour"; Filename: "{app}\{#MyAppExe}"; Parameters: "--check-update"; IconFilename: "{app}\leonida.ico"; Tasks: updatecheck

[Run]
; relancée aussi après une mise à jour silencieuse depuis l'appli
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall

[Code]
{ Avant de copier : ferme toutes les copies de l'appli (fenêtre, vérification des mises à jour en arrière-plan),
  sinon Windows refuse de remplacer GtaClipNamer.exe (« DeleteFile a échoué ; code 5 »). }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer; i: Integer;
begin
  Result := '';
  for i := 1 to 3 do
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM GtaClipNamer.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(700);
  end;
end;

function InitializeUninstall(): Boolean;
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM GtaClipNamer.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(700);
  Result := True;
end;
// L'interface de Leonida Studio est affichée par Microsoft Edge WebView2 (présent sur Windows 10/11 à jour).
// S'il manque, on télécharge et installe le petit programme officiel de Microsoft avant de continuer.
const
  WebView2Key = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';
var
  DownloadPage: TDownloadWizardPage;

function HasVersion(Root: Integer; Key: String): Boolean;
var
  V: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', V) and (V <> '') and (V <> '0.0.0.0');
end;

function WebView2Installed: Boolean;
begin
  Result := HasVersion(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\' + WebView2Key)
         or HasVersion(HKLM, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2Key)
         or HasVersion(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\' + WebView2Key);
end;

// Mise à jour lancée par l'appli (mode silencieux) : aucune fenêtre d'installation visible,
// l'appli affiche elle-même la progression et redémarre toute seule.
procedure CurPageChanged(CurPageID: Integer);
begin
  if WizardSilent then
  begin
    WizardForm.Left := -32000;
    WizardForm.Top := -32000;
  end;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), 'Téléchargement de Microsoft Edge WebView2 (affichage de l''interface)…', nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if (CurPageID = wpReady) and not WebView2Installed then
  begin
    DownloadPage.Clear;
    DownloadPage.Add(WebView2Url, 'MicrosoftEdgeWebview2Setup.exe', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
        Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, Code);
      except
        MsgBox('Microsoft Edge WebView2 n''a pas pu être installé automatiquement (' + GetExceptionMessage + ').' + #13#10 +
               'Installe-le depuis ' + WebView2Url + ' puis relance Leonida Studio.', mbInformation, MB_OK);
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;
