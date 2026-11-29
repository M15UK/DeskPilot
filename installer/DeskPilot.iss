; DeskPilot's Windows installer. The Release workflow builds it with Inno Setup 6:
;   iscc /DAppVersion=0.1.0 installer\DeskPilot.iss
; It expects the published app in publish\DeskPilot.exe and puts DeskPilot-Setup.exe in out\.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{F7D1110B-2B4C-4952-A694-7CADFC2DF7BB}
AppName=DeskPilot
AppVersion={#AppVersion}
AppPublisher=DeskPilot
AppPublisherURL=https://github.com/M15UK/DeskPilot
AppSupportURL=https://github.com/M15UK/DeskPilot/issues
DefaultDirName={autopf}\DeskPilot
DefaultGroupName=DeskPilot
DisableProgramGroupPage=yes
; Administrator, for Program Files and the firewall rule. DeskPilot itself runs as you.
PrivilegesRequired=admin
UsedUserAreasWarning=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\out
OutputBaseFilename=DeskPilot-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE
UninstallDisplayIcon={app}\DeskPilot.exe
SetupIconFile=..\agent\DeskPilot.Agent\DeskPilot.ico
; Closes a running DeskPilot before updating it.
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Put a DeskPilot icon on the desktop"
Name: startup; Description: "Start DeskPilot when Windows starts"
Name: pawnio; Description: "Install the PawnIO driver, for the CPU temperature (from its official release)"

[Files]
Source: "..\publish\DeskPilot.exe"; DestDir: "{app}"; Flags: ignoreversion
; The browser extension for YouTube Music, to load from brave://extensions or chrome://extensions.
Source: "..\extension\*"; DestDir: "{app}\extension"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\DeskPilot"; Filename: "{app}\DeskPilot.exe"
Name: "{group}\Browser extension folder"; Filename: "{app}\extension"
Name: "{autodesktop}\DeskPilot"; Filename: "{app}\DeskPilot.exe"; Tasks: desktopicon

[Registry]
; The same entry as the Start with Windows switch in DeskPilot's menu.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DeskPilot"; \
  ValueData: """{app}\DeskPilot.exe"" --minimized"; Tasks: startup; Flags: uninsdeletevalue

[Run]
; Phones reach DeskPilot on port 8740 over the home network. Windows often calls a home network Public, so the rule
; covers every network; the pairing code and DeskPilot's own certificate keep strangers out.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""DeskPilot"""; Flags: runhidden
Filename: "{sys}\netsh.exe"; \
  Parameters: "advfirewall firewall add rule name=""DeskPilot"" dir=in action=allow program=""{app}\DeskPilot.exe"" enable=yes profile=any"; \
  Flags: runhidden; StatusMsg: "Letting your phone reach DeskPilot..."
; PawnIO's own installer, downloaded and checked below; it shows its own window.
Filename: "{tmp}\PawnIO_setup.exe"; Tasks: pawnio; Flags: skipifdoesntexist; StatusMsg: "Installing PawnIO..."
; DeskPilot Sensors: reads the CPU temperature as an administrator task that starts with Windows, so DeskPilot itself
; keeps running as you.
Filename: "{sys}\schtasks.exe"; \
  Parameters: "/create /tn ""DeskPilot Sensors"" /tr ""\""{app}\DeskPilot.exe\"" --sensors"" /sc onstart /ru SYSTEM /rl HIGHEST /f"; \
  Flags: runhidden; StatusMsg: "Setting up the CPU temperature..."
Filename: "{sys}\schtasks.exe"; Parameters: "/run /tn ""DeskPilot Sensors"""; Flags: runhidden
Filename: "{app}\DeskPilot.exe"; Description: "Start DeskPilot"; Flags: nowait postinstall skipifsilent runasoriginaluser
; An update from inside DeskPilot runs this installer quietly: start DeskPilot again afterwards.
Filename: "{app}\DeskPilot.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/end /tn ""DeskPilot Sensors"""; Flags: runhidden; RunOnceId: "StopSensors"
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn ""DeskPilot Sensors"" /f"; Flags: runhidden; \
  RunOnceId: "RemoveSensors"
Filename: "{sys}\taskkill.exe"; Parameters: "/im DeskPilot.exe /f"; Flags: runhidden; RunOnceId: "StopDeskPilot"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""DeskPilot"""; Flags: runhidden; \
  RunOnceId: "RemoveFirewallRule"

[Code]
const
  PawnIoUrl = 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe';
  // The SHA-256 GitHub lists for that file: a changed download is refused.
  PawnIoSha256 = '1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032';

var
  Downloads: TDownloadWizardPage;

procedure InitializeWizard;
begin
  Downloads := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and WizardIsTaskSelected('pawnio') then
  begin
    Downloads.Clear;
    Downloads.Add(PawnIoUrl, 'PawnIO_setup.exe', PawnIoSha256);
    Downloads.Show;
    try
      try
        Downloads.Download;
      except
        // DeskPilot still installs; only the CPU temperature waits for PawnIO.
        SuppressibleMsgBox('PawnIO could not be downloaded, so the CPU temperature stays off for now: ' +
          GetExceptionMessage, mbError, MB_OK, IDOK);
      end;
    finally
      Downloads.Hide;
    end;
  end;
end;

// An update replaces DeskPilot.exe, which DeskPilot Sensors and DeskPilot itself keep open: stop both first. Closing
// DeskPilot's window only hides it by the clock, so Windows' polite way of closing apps can't stop it. The [Run]
// section starts both again.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\schtasks.exe'), '/end /tn "DeskPilot Sensors"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/im DeskPilot.exe /f', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
