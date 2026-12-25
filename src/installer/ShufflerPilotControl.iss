; ShufflerPilotControl Installer Script (Inno Setup 6)
#define MyAppName "ShufflerPilotControl"
#define MyAppVersion "2.2.17"
#define MyAppPublisher "Nirvanatistos"
#define MyAppURL "https://github.com/Nirvanatistos/ShufflerPilotControl"
#define MyAppExeName "ShufflerPilotControl.exe"

[Setup]
AppId={{7A700F24-FC22-4479-A60D-4D69642BF573}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={localappdata}\Programs\ShufflerPilotControl
DisableDirPage=no
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=ShufflerPilotControl-Setup-v{#MyAppVersion}
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\assets\icon.ico
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchiveExtraction=full
CloseApplications=yes
AllowNoIcons=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Dirs]
Name: "{app}\shuffler\games"
Name: "{app}\shuffler\ccp-ipc"
Name: "{app}\config"

[Files]
Source: "..\CrowdControlPlus.UI\publish\local\ShufflerPilotControl.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\*"; DestDir: "{app}\assets"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\packs\*.json"; DestDir: "{app}\packs"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{tmp}\BizHawk-2.11.1-win-x64.zip"; DestDir: "{app}\BizHawk"; Flags: external extractarchive recursesubdirs ignoreversion skipifsourcedoesntexist; Check: NeedsBizHawk
Source: "..\..\App\shuffler\*"; DestDir: "{app}\shuffler"; Excludes: "games\*,ccp-ipc\*,ccp-sessions\*,output-info\*,shuffler-src\config.lua,message.log,plugins\*,ccp-boot.lua"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\App\tiktok-bridge\node.exe"; DestDir: "{app}\tiktok-bridge"; Flags: ignoreversion
Source: "..\..\App\tiktok-bridge\node_modules\*"; DestDir: "{app}\tiktok-bridge\node_modules"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\tiktok-bridge\bridge.mjs"; DestDir: "{app}\tiktok-bridge"; Flags: ignoreversion
Source: "..\..\docs\licencias\*"; DestDir: "{app}\licencias"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\icon.ico"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\icon.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\tiktok-bridge"
Type: filesandordirs; Name: "{app}\packs"
Type: filesandordirs; Name: "{app}\assets"
Type: filesandordirs; Name: "{app}\shuffler\ccp-ipc"
Type: filesandordirs; Name: "{app}\shuffler\output-info"
Type: filesandordirs; Name: "{app}\shuffler\plugins"
Type: filesandordirs; Name: "{app}\shuffler\shuffler-src"
Type: files; Name: "{app}\shuffler\message.log"
Type: files; Name: "{app}\shuffler\ccp-boot.lua"
Type: files; Name: "{app}\config\update-from.txt"
Type: dirifempty; Name: "{app}\config"
Type: dirifempty; Name: "{app}\shuffler\games"
Type: dirifempty; Name: "{app}\shuffler"
Type: dirifempty; Name: "{app}"

[Code]
var
  InstallBizHawk: Boolean;
  PreviousAppVersion: String;

function NeedsBizHawk: Boolean;
begin
  Result := InstallBizHawk;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  PreviousAppVersion := '';
  GetVersionNumbersString(ExpandConstant('{app}\{#MyAppExeName}'), PreviousAppVersion);
  InstallBizHawk := not FileExists(ExpandConstant('{app}\BizHawk\EmuHawk.exe'));
  if not InstallBizHawk then
    Exit;
  try
    DownloadTemporaryFile(
      'https://github.com/TASEmulators/BizHawk/releases/download/2.11.1/BizHawk-2.11.1-win-x64.zip',
      'BizHawk-2.11.1-win-x64.zip',
      'dd7cbd5e205b09c5bce6afabc4f8aa525acc0bbeb9753b198a8db3fe6a5e5717', nil);
  except
    Result := 'No se pudo descargar y verificar BizHawk. ' + GetExceptionMessage;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (PreviousAppVersion <> '') and
    (PreviousAppVersion <> '{#MyAppVersion}.0') then
    SaveStringToFile(ExpandConstant('{app}\config\update-from.txt'), PreviousAppVersion, False);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and not UninstallSilent then
    if SuppressibleMsgBox(
      '¿Quieres borrar también la configuración, el historial y las partidas guardadas de ShufflerPilotControl? Se conservarán los archivos de juego.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
    begin
      DelTree(ExpandConstant('{app}\config'), True, True, True);
      DelTree(ExpandConstant('{app}\BizHawk'), True, True, True);
      DelTree(ExpandConstant('{app}\shuffler\ccp-sessions'), True, True, True);
      DelTree(ExpandConstant('{app}\shuffler\games\.savestates'), True, True, True);
    end;
end;
