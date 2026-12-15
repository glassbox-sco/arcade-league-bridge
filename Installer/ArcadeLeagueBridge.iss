#define MyAppName "Arcade League Desktop Companion"
; Renamed from "Arcade League Bridge" (Preview 22). AppId, install folder, exe and settings folder
; keep their old names so existing installs upgrade in place and stay paired.
; Version values are passed in by BuildInstaller.ps1 from ArcadeLeagueBridge.csproj.
; The defaults below are only used if this script is compiled directly.
#ifndef MyAppVersion
  #define MyAppVersion "0.6.0.0"
#endif
#ifndef MyAppDisplayVersion
  #define MyAppDisplayVersion "0.6.0"
#endif
#ifndef MyOutputBaseFilename
  #define MyOutputBaseFilename "ArcadeLeagueBridge-0.6.0-win-x64-setup"
#endif
#define MyAppPublisher "Arcade League"
#define ProjectRoot AddBackslash(SourcePath) + ".."
#define ProjectRootPath AddBackslash(ProjectRoot)
#define PublishDir ProjectRootPath + "artifacts\publish\win-x64"
#define AssetsDir ProjectRootPath + "Assets"

[Setup]
AppId={{D672F6D8-FF2A-4B2C-9B8C-A4A0D0F137B1}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppDisplayVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Arcade League Bridge
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile={#AssetsDir}\ArcadeLeagueBridge.ico
UninstallDisplayIcon={app}\ArcadeLeagueBridge.exe
UninstallDisplayName={#MyAppName}
OutputDir={#ProjectRootPath}artifacts\installer
OutputBaseFilename={#MyOutputBaseFilename}
VersionInfoVersion={#MyAppVersion}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppDisplayVersion}
VersionInfoDescription={#MyAppName} Setup
VersionInfoCompany={#MyAppPublisher}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
SetupLogging=yes

[Tasks]
Name: "starttray"; Description: "Start minimized to the system tray (recommended)"; GroupDescription: "Startup behaviour:"; Flags: checkedonce
Name: "autostart"; Description: "Start Arcade League Desktop Companion automatically when I sign in to Windows"; GroupDescription: "Startup behaviour:"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Arcade League Desktop Companion"; Filename: "{app}\ArcadeLeagueBridge.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Arcade League Desktop Companion"; Filename: "{app}\ArcadeLeagueBridge.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[InstallDelete]
; Shortcuts made under the old name by earlier versions.
Type: files; Name: "{group}\Arcade League Bridge.lnk"
Type: files; Name: "{autodesktop}\Arcade League Bridge.lnk"
Type: files; Name: "{autoprograms}\Arcade League Bridge\Arcade League Bridge.lnk"
Type: dirifempty; Name: "{autoprograms}\Arcade League Bridge"

[Run]
Filename: "{app}\ArcadeLeagueBridge.exe"; Description: "Launch Arcade League Desktop Companion now"; Flags: postinstall nowait skipifsilent

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Code]
procedure WriteInitialApplicationOptions;
var
  OptionsDirectory: String;
  OptionsFile: String;
  RunAtStartupValue: String;
  StartMinimizedValue: String;
  Json: String;
begin
  OptionsDirectory := ExpandConstant('{localappdata}\ArcadeLeagueBridge');
  if not ForceDirectories(OptionsDirectory) then
    RaiseException('Could not create the Arcade League Desktop Companion settings folder.');

  if WizardIsTaskSelected('autostart') then
    RunAtStartupValue := 'true'
  else
    RunAtStartupValue := 'false';

  if WizardIsTaskSelected('starttray') then
    StartMinimizedValue := 'true'
  else
    StartMinimizedValue := 'false';

  Json := '{' + #13#10 +
    '  "runAtWindowsStartup": ' + RunAtStartupValue + ',' + #13#10 +
    '  "startMinimizedToTray": ' + StartMinimizedValue + #13#10 +
    '}' + #13#10;

  OptionsFile := OptionsDirectory + '\installer-options.json';
  if not SaveStringToFile(OptionsFile, Json, False) then
    RaiseException('Could not save the selected startup options.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    WriteInitialApplicationOptions;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKEY_CURRENT_USER,
      'Software\Microsoft\Windows\CurrentVersion\Run',
      'ArcadeLeagueBridge');
end;
