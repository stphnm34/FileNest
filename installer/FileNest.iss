; Inno Setup script for FileNest. Build it with build-installer.ps1 in the project folder.
#define AppName "FileNest"
#define AppVersion "1.0.4"
#define AppExe "FileNest.exe"

[Setup]
AppId={{7E0B6C52-3C1E-4B8E-9C8B-2F4D1A6E9B37}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
; Program Files: standard (client) accounts can run the app but not change or remove it.
DefaultDirName={autopf}\{#AppName}
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\Assets\app.ico
OutputDir=Output
OutputBaseFilename={#AppName}-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; A locked FileNest ignores normal close requests, so [Code] below stops it instead.
CloseApplications=no
; The only per-user entry is removing version 1.0.0's startup value on uninstall.
UsedUserAreasWarning=no

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Nothing is written at install time (the app adds this when locked mode is turned on).
; These only make sure uninstalling removes the startup entries.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: dontcreatekey uninsdeletevalue

[Run]
; Creates C:\ProgramData\FileNest: everyone can read it, only administrators can change it.
Filename: "{app}\{#AppExe}"; Parameters: "--setup-storage"; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// Stops the app and its guard so the files can be replaced or removed.
procedure StopFileNest;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(1000);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopFileNest;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopFileNest;

  // Settings are kept unless the person uninstalling says otherwise (silent uninstall keeps them).
  if (CurUninstallStep = usPostUninstall) and DirExists(ExpandConstant('{commonappdata}\FileNest')) then
    if SuppressibleMsgBox('Keep your FileNest settings (admin password, hidden apps, folders) for a future install?',
         mbConfirmation, MB_YESNO, IDYES) = IDNO then
      DelTree(ExpandConstant('{commonappdata}\FileNest'), True, True, True);
end;
