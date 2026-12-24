; SoundPad — Inno Setup installer script
; Compatible with Inno Setup 6 and 7.
;
; Per-user install (no admin / UAC prompt required).
; Default install path: %LocalAppData%\Programs\SoundPad
;
; Build this with:  scripts\build-installer.ps1
; Or manually:      ISCC.exe installer\SoundPad.iss

#define AppName      "SoundPad"
#ifndef AppVersion
#define AppVersion   "1.21.0"
#endif
#define AppPublisher "Kebab"
#define AppExeName   "SoundPad.App.exe"

; ── Setup ─────────────────────────────────────────────────────────────────────

[Setup]
; AppId must be unique and never change across versions — it links installs/upgrades.
AppId={{9B8E6D3A-4F72-4C91-B5E8-2A1D7F9C3B6E}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}

; Per-user install: no UAC prompt, installs to %LocalAppData%\Programs\SoundPad
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

; {autopf} maps to %LocalAppData%\Programs when PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes

; Installer output
OutputDir=..\artifacts\installer
OutputBaseFilename=SoundPad-Setup-{#AppVersion}

; Visuals
SetupIconFile=..\SoundPad.App\Resources\app.ico
WizardStyle=modern
WizardSizePercent=100

; Compression
Compression=lzma2/ultra64
SolidCompression=yes

; Version info embedded in the setup exe
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} Setup

; Uninstaller
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}

; ── Languages ─────────────────────────────────────────────────────────────────

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

; ── Tasks (optional steps the user can choose during install) ─────────────────

[Tasks]
; The virtual microphone needs administrator permission and one restart. Skipped when present.
Name: "cable"; \
  Description: "Set up the virtual microphone, so Discord and games can hear SoundPad%nUses VB-CABLE by VB-Audio (www.vb-cable.com), a donationware. Needs permission and one restart."; \
  GroupDescription: "Virtual microphone:"; \
  Check: not CableInstalled
; Desktop shortcut is opt-in so the user's desktop stays clean by default.
Name: "desktopicon"; \
  Description: "{cm:CreateDesktopIcon}"; \
  GroupDescription: "{cm:AdditionalIcons}"; \
  Flags: unchecked

; ── Files ─────────────────────────────────────────────────────────────────────
;
; Install everything produced by dotnet publish (exe + WPF native DLLs +
; bundled Sounds/ and Resources/ subdirectories).
; The app writes its user data to %AppData%\SoundPad at runtime — the
; installer does not touch that directory.

[Files]
Source: "..\artifacts\publish\*"; \
  DestDir: "{app}"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; ── Shortcuts ─────────────────────────────────────────────────────────────────

[Icons]
; Start Menu shortcut
Name: "{autoprograms}\{#AppName}"; \
  Filename: "{app}\{#AppExeName}"; \
  IconFilename: "{app}\Resources\app.ico"

; Desktop shortcut (only if the user ticked the task above)
Name: "{autodesktop}\{#AppName}"; \
  Filename: "{app}\{#AppExeName}"; \
  IconFilename: "{app}\Resources\app.ico"; \
  Tasks: desktopicon

; ── Post-install launch ───────────────────────────────────────────────────────

[Run]
Filename: "{app}\{#AppExeName}"; \
  Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; \
  Flags: nowait postinstall skipifsilent

; ── Uninstall cleanup ─────────────────────────────────────────────────────────
;
; Removes the application install directory.
; User data (%AppData%\SoundPad — sounds library, settings) is intentionally
; preserved so an uninstall + reinstall does not wipe the user's sound library.

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

; ── Virtual microphone ────────────────────────────────────────────────────────
;
; SoundPad itself installs the unmodified VB-CABLE package (--setup-cable), so the
; installer, the Set Up button and the portable version all work the same way.

[Code]
const
  CableUninstallKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VB:VBCABLE {87459874-1236-4469}';
  CableDriverKey    = 'SYSTEM\CurrentControlSet\Services\VBAudioVACMME';
  ExitRestart       = 3010;
  ExitCancelled     = 1602;

var
  CableHandled: Boolean;
  CableNeedsRestart: Boolean;

function CableUninstaller: String;
begin
  Result := '';
  if IsWin64 then
    RegQueryStringValue(HKLM64, CableUninstallKey, 'UninstallString', Result);
  if Result = '' then
    RegQueryStringValue(HKLM32, CableUninstallKey, 'UninstallString', Result);
  Result := RemoveQuotes(Result);
end;

function CableInstalled: Boolean;
begin
  Result := (CableUninstaller <> '') and RegKeyExists(HKLM, CableDriverKey);
end;

procedure SetUpCable;
var
  ExitCode: Integer;
begin
  { Never install a driver from a silent update. }
  if CableHandled or WizardSilent or not WizardIsTaskSelected('cable') then
    exit;
  CableHandled := True;
  WizardForm.StatusLabel.Caption := 'Setting up the virtual microphone. Windows may ask for permission...';
  if not ExecAsOriginalUser(ExpandConstant('{app}\{#AppExeName}'), '--setup-cable', '', SW_SHOW, ewWaitUntilTerminated, ExitCode) then
    ExitCode := -1;
  Log(Format('Virtual microphone setup returned %d', [ExitCode]));
  if ExitCode = ExitRestart then
    CableNeedsRestart := True
  else if ExitCode <> 0 then
  begin
    if ExitCode = ExitCancelled then
      MsgBox('The virtual microphone was not set up. SoundPad works, but Discord and games cannot hear it yet.' + #13#10#13#10 +
             'You can set it up at any time in SoundPad under Settings > Discord / Game Routing.', mbInformation, MB_OK)
    else
      MsgBox('Windows did not install the virtual microphone. SoundPad itself is installed.' + #13#10#13#10 +
             'Restart your PC, then try again in SoundPad under Settings > Discord / Game Routing.', mbError, MB_OK);
  end;
end;

{ Called once all files are installed, and before ssPostInstall. The cable has to be set up
  here, because this is the only moment when Setup can learn that a restart is needed. }
function NeedRestart: Boolean;
begin
  SetUpCable;
  Result := CableNeedsRestart;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  { Setup does not ask when something else already needs a restart. }
  if CurStep = ssPostInstall then
    SetUpCable;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  State: AnsiString;
  ExitCode: Integer;
begin
  if (CurUninstallStep <> usUninstall) or UninstallSilent or not CableInstalled then
    exit;
  { Only offer to remove a cable that SoundPad installed. Other apps may use it too. }
  if not LoadStringFromFile(ExpandConstant('{userappdata}\SoundPad\cable-setup.json'), State) then
    exit;
  if Pos('"InstalledBySoundPad":true', String(State)) = 0 then
    exit;
  if MsgBox('Also remove the virtual microphone (VB-CABLE)?' + #13#10#13#10 +
            'Choose No if Discord, OBS or another app still uses CABLE Input or CABLE Output.',
            mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
  begin
    MsgBox('The VB-CABLE window opens next. Choose Remove Driver, then restart Windows.', mbInformation, MB_OK);
    ShellExec('runas', CableUninstaller, '', '', SW_SHOW, ewWaitUntilTerminated, ExitCode);
  end;
end;
