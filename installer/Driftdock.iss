; Driftdock installer (Inno Setup 6). Built by tools\build-installer.ps1, which passes the version from src\Directory.Build.props.
; Installs for the person who runs it, without admin rights: Driftdock only changes that person's screen, and updates need no extra clicks.
#ifndef AppVersion
  #error "Run tools\build-installer.ps1"
#endif

[Setup]
AppId={{B7A4D0C2-3E58-4B1F-9C66-2D7F5A90E1B3}
AppName=Driftdock
AppVersion={#AppVersion}
AppVerName=Driftdock {#AppVersion}
AppPublisher=Driftdock
AppPublisherURL=https://github.com/doom37724-lab/Driftdock
DefaultDirName={localappdata}\Programs\Driftdock
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
DisableDirPage=yes
UsePreviousTasks=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\dist
OutputBaseFilename=Driftdock-Setup-{#AppVersion}
SetupIconFile=..\src\Driftdock\driftdock.ico
UninstallDisplayIcon={app}\Driftdock.exe
WizardStyle=modern dark
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageBackColor=#16181D
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no

[Tasks]
Name: "startup"; Description: "Start Driftdock with Windows"; Flags: unchecked

[InstallDelete]
; files an older version had and this one doesn't
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "..\publish\Driftdock\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{autoprograms}\Driftdock"; Filename: "{app}\Driftdock.exe"
Name: "{autoprograms}\Driftdock Files"; Filename: "{app}\DriftdockFiles.exe"
Name: "{autoprograms}\Bring back my taskbar"; Filename: "{app}\DriftdockGuard.exe"; Comment: "Shows the Windows taskbar again if it ever stays hidden"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Driftdock"; ValueData: """{app}\Driftdock.exe"""; Tasks: startup
; also removed when it was switched on later, in Settings
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Driftdock"; Flags: uninsdeletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueName: "Driftdock"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\Driftdock.exe"; Description: "Open Driftdock now"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Driftdock.exe"; Flags: nowait; Check: IsUpdate

[UninstallRun]
; folders must open in File Explorer again once Driftdock is gone
Filename: "{app}\Driftdock.exe"; Parameters: "--open-folders off"; Flags: runhidden; RunOnceId: "OpenFolders"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Driftdock\update"
; the list of file names for instant search never stays behind
Type: filesandordirs; Name: "{localappdata}\Driftdock\search"

[Code]
function IsUpdate(): Boolean;
var i: Integer;
begin
  Result := False;
  for i := 1 to ParamCount do if CompareText(ParamStr(i), '/UPDATE') = 0 then Result := True;
end;

// Asks a running Driftdock to close (its taskbar guard then puts the taskbar back and ends too), and waits for both.
// Also when only the guard is there: after a stopped shutdown it waits a moment and would open Driftdock again.
function CloseRunning(): Boolean;
var code, i: Integer;
begin
  if FileExists(ExpandConstant('{app}\Driftdock.exe')) and CheckForMutexes('Local\Driftdock.SingleInstance,Local\Driftdock.Guard,Local\Driftdock.Files') then
    Exec(ExpandConstant('{app}\Driftdock.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, code);
  for i := 1 to 75 do begin
    Result := not CheckForMutexes('Local\Driftdock.SingleInstance,Local\Driftdock.Guard,Local\Driftdock.Files');
    if Result then exit;
    Sleep(200);
  end;
end;

var FoldersWereOn: Boolean;

// True when folders open in this Driftdock, not in a copy somewhere else. That version then also knows "--open-folders"; an older one would just start, and Setup would wait for it forever.
function FoldersOpenHere(): Boolean;
var command: String;
begin
  Result := RegQueryStringValue(HKCU, 'Software\Classes\Directory\shell\open\command', '', command) and (Pos(Lowercase(ExpandConstant('{app}\DriftdockFiles.exe')), Lowercase(command)) > 0) and FileExists(ExpandConstant('{app}\Driftdock.exe'));
end;

procedure SwitchFolders(how: String);
var code: Integer;
begin
  Exec(ExpandConstant('{app}\Driftdock.exe'), '--open-folders ' + how, '', SW_HIDE, ewWaitUntilTerminated, code);
end;

// While the files are replaced, folders open in File Explorer: a file window started now would find half a program, or stop the update.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var closed: Boolean;
begin
  closed := CloseRunning();
  if closed and FoldersOpenHere() then begin
    FoldersWereOn := True; SwitchFolders('off');
    // one may have been opened just before that
    closed := CloseRunning();
    if not closed then SwitchFolders('on');
  end;
  if closed then Result := '' else Result := 'Driftdock or its file window is still open. Wait until file copies are done, close the file window, choose Quit Driftdock in Settings, and try again.';
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if (Step = ssPostInstall) and FoldersWereOn then SwitchFolders('on');
end;

function InitializeUninstall(): Boolean;
begin
  Result := CloseRunning();
  if not Result then SuppressibleMsgBox('Driftdock or its file window is still open. Close the file window, quit Driftdock from its Settings and try again.', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if (Step = usPostUninstall) and DirExists(ExpandConstant('{localappdata}\Driftdock')) and not UninstallSilent() then
    if MsgBox('Keep your settings and reminders for next time?', mbConfirmation, MB_YESNO) = IDNO then
      DelTree(ExpandConstant('{localappdata}\Driftdock'), True, True, True);
end;
