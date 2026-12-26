#ifndef AppVersion
  #error AppVersion required
#endif
[Setup]
AppId={{DB49BD88-0FC7-41A1-B196-20756B6C5D29}
AppName=Contour CAD
AppVersion={#AppVersion}
AppVerName=Contour CAD {#AppVersion}
AppPublisher=Contour CAD
AppPublisherURL=https://github.com/ipprokopiev/Contour-CAD
AppUpdatesURL=https://github.com/ipprokopiev/Contour-CAD/releases/latest
DefaultDirName={localappdata}\Programs\Contour CAD
DefaultGroupName=Contour CAD
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
SetupIconFile=..\Assets\Contour.ico
UninstallDisplayIcon={app}\Contour.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=Contour CAD
OutputDir={#Artifacts}
OutputBaseFilename=Contour-CAD-{#AppVersion}-Setup-x64
Compression=lzma2/fast
SolidCompression=yes
AppMutex=ContourCAD.Installed.v1
SetupMutex=ContourCAD.Setup.v1
CloseApplications=no
RestartApplications=no
CreateUninstallRegKey=not Isolated
ShowLanguageDialog=auto
UsePreviousTasks=yes

[Languages]
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
bg.Auto=Изтегляне при ръчна проверка (обновяването при старт е задължително)
en.Auto=Download on manual check (startup updates are mandatory)
bg.Older=В тази папка има по-нова версия на Contour CAD.
en.Older=This folder contains a newer version of Contour CAD.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "auto"; Description: "{cm:Auto}"; Check: not Updating

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[INI]
Filename: "{app}\Contour.install"; Section: "Install"; Key: "Version"; String: "{#AppVersion}"

[UninstallDelete]
Type: files; Name: "{app}\Contour.install"

[Icons]
Name: "{userprograms}\Contour CAD"; Filename: "{app}\Contour.exe"; WorkingDir: "{app}"; Check: not Isolated
Name: "{userdesktop}\Contour CAD"; Filename: "{app}\Contour.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: not Isolated

[Run]
Filename: "{app}\Contour.exe"; Flags: nowait; Check: Relaunch
Filename: "{app}\Contour.exe"; Description: "{cm:LaunchProgram,Contour CAD}"; Flags: nowait postinstall skipifsilent

[Code]
function Isolated: Boolean;
begin
  Result := ExpandConstant('{param:ISOLATED|0}') = '1';
end;

function Relaunch: Boolean;
begin
  Result := (ExpandConstant('{param:RELAUNCH|0}') = '1') and WizardSilent and not Isolated;
end;

function Updating: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Existing, Incoming: Int64;
begin
  Result := '';
  if GetPackedVersion(ExpandConstant('{app}\Contour.exe'), Existing) then
    if StrToVersion('{#AppVersion}.0', Incoming) then
      if ComparePackedVersion(Existing, Incoming) > 0 then Result := CustomMessage('Older');
  if Updating and not FileExists(ExpandConstant('{app}\Contour.install')) then
    Result := 'Missing Contour CAD installation';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Flag: String;
begin
  if (CurStep = ssPostInstall) and not Updating and not Isolated then begin
    Flag := ExpandConstant('{localappdata}\ContourCAD\automatic-off');
    if WizardIsTaskSelected('auto') then begin
      if FileExists(Flag) then DeleteFile(Flag);
    end else begin
      ForceDirectories(ExtractFileDir(Flag));
      SaveStringToFile(Flag, 'off', False);
    end;
  end;
end;
