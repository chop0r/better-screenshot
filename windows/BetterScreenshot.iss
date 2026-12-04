#ifndef AppVersion
  #error AppVersion must be supplied by build-installer.ps1
#endif
#ifndef AppFileVersion
  #error AppFileVersion must be supplied by build-installer.ps1
#endif
#ifndef InstallerAppId
  #define InstallerAppId "chopor.BetterScreenshot"
#endif
#ifndef InstallerAppName
  #define InstallerAppName "Better Screenshot"
#endif

[Setup]
AppId={#InstallerAppId}
AppName={#InstallerAppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppFileVersion}
VersionInfoProductTextVersion={#AppVersion}
AppPublisher=chop0r
DefaultDirName={localappdata}\Programs\{#InstallerAppName}
DefaultGroupName={#InstallerAppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\BetterScreenshot.exe
CloseApplications=yes
RestartApplications=no
OutputBaseFilename=Better-Screenshot-{#AppVersion}-Windows-Setup
SetupIconFile=AppIcon.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "dist\BetterScreenshot.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "BetterScreenshot-MIT.txt"

[Icons]
Name: "{group}\{#InstallerAppName}"; Filename: "{app}\BetterScreenshot.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\BetterScreenshot.exe"; Description: "{cm:LaunchProgram,Better Screenshot}"; Flags: postinstall skipifsilent runasoriginaluser unchecked

[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Startup: String;
  InstalledExe: String;
begin
  if Step <> usPostUninstall then
    Exit;
  InstalledExe := ExpandConstant('{app}\BetterScreenshot.exe');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run',
    'Better Screenshot', Startup) then
  begin
    if (CompareText(Startup, InstalledExe) = 0) or
      (CompareText(Startup, '"' + InstalledExe + '"') = 0) then
      RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Better Screenshot');
  end;
end;
