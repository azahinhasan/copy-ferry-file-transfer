; Per-user installer for the Windows app (SPEC section 12): Start menu entry, uninstaller, and one
; administrator step for the private-network firewall rule (SPEC section 6). Build with `npm run build:desktop`.
; Never change AppId: Windows uses it to find the installed copy for updates and uninstall.

#define AppName "Copy Ferry Local File Transfer"
#define AppExe "CopyFerry.exe"
#define Source "obj\publish\" + AppExe
; build.mjs passes AppVersion (/DAppVersion=1.0.0) from <Version> in CopyFerry.App.csproj.
#ifndef AppVersion
  #error Build with npm run build:desktop, which passes the version.
#endif
; The firewall rule keeps its first name: uninstall finds it by this name.
#define RuleName "Copy Ferry File Transfer"

[Setup]
AppId={{29676560-113F-4338-9D6B-C51611AC58FF}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName}
AppPublisher=Copy Ferry
AppPublisherURL=https://github.com/azahinhasan/copy-ferry-file-transfer
VersionInfoVersion={#AppVersion}
; Per user: %LOCALAPPDATA%\Programs\CopyFerry, no administrator rights needed to install.
PrivilegesRequired=lowest
DefaultDirName={autopf}\CopyFerry
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\..\installable
; The in-app update downloads this name from the release tagged v{#AppVersion}.
OutputBaseFilename=CopyFerry-Setup-{#AppVersion}
SetupIconFile=..\CopyFerry.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; The app keeps running in the tray, so Setup closes it before replacing the exe.
CloseApplications=force
RestartApplications=no

[Tasks]
Name: firewall; Description: "Let your phone connect on private networks (asks for administrator permission once)"
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#Source}"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Shortcuts from 1.0.0, when the app was called Copy Ferry File Transfer.
Type: files; Name: "{autoprograms}\Copy Ferry File Transfer.lnk"
Type: files; Name: "{autodesktop}\Copy Ferry File Transfer.lnk"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Also runs after a silent in-app update, so the app comes back by itself.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall

[Code]
function RuleExists(): Boolean;
var Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall show rule name="{#RuleName}"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

// netsh needs administrator rights; runas shows the one UAC prompt.
procedure Netsh(Params: String);
var Code: Integer;
begin
  ShellExec('runas', ExpandConstant('{sys}\netsh.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function InitializeSetup(): Boolean;
var Tries: Integer;
begin
  // An in-app update starts Setup and then quits: wait for it to let go of the exe.
  if WizardSilent() then
    while CheckForMutexes('Local\CopyFerry.Instance') and (Tries < 30) do
    begin
      Sleep(500);
      Tries := Tries + 1;
    end;
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Silent updates never prompt: the rule was added, or declined, at the first install.
  if (CurStep = ssPostInstall) and not WizardSilent() and WizardIsTaskSelected('firewall') and not RuleExists() then
    Netsh('advfirewall firewall add rule name="{#RuleName}" dir=in action=allow profile=private enable=yes program="' + ExpandConstant('{app}\{#AppExe}') + '"');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Start with Windows points at the removed exe. Pairings and history in %LOCALAPPDATA%\CopyFerry stay.
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'CopyFerry');
    // "Send with Copy Ferry" in the right-click menu, written by the app.
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\*\shell\CopyFerry');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\shell\CopyFerry');
    if RuleExists() then
      Netsh('advfirewall firewall delete rule name="{#RuleName}"');
  end;
end;
