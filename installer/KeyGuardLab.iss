[Setup]
AppId={{326C66F7-CDC9-4B5A-9F94-2C69CD4E7875}
AppName=KeyGuard Lab
AppVersion={#AppVersion}
AppPublisher=KeyGuard Lab
DefaultDirName={localappdata}\Programs\KeyGuard Lab
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
OutputDir=bin
OutputBaseFilename=KeyGuardLab-{#AppVersion}-win-x64-setup
SetupIconFile=..\src\KeyGuard.App\Assets\KeyGuard.ico
UninstallDisplayIcon={app}\KeyGuard.App.exe
WizardStyle=modern
CloseApplicationsFilter=KeyGuard.App.exe
RestartApplications=no

[Files]
Source: "bin\publish\KeyGuard.App.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\KeyGuard Lab"; Filename: "{app}\KeyGuard.App.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\KeyGuard.App.exe"; Description: "Launch KeyGuard Lab"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  StartupCommand: String;
  RunKey: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
    if RegQueryStringValue(HKCU, RunKey, 'KeyGuardLab', StartupCommand) then
      if CompareText(StartupCommand, ExpandConstant('"{app}\KeyGuard.App.exe" --minimized')) = 0 then
        RegDeleteValue(HKCU, RunKey, 'KeyGuardLab');
  end;
end;
