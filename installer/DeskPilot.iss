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
Filename: "{app}\DeskPilot.exe"; Description: "Start DeskPilot"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/im DeskPilot.exe /f"; Flags: runhidden; RunOnceId: "StopDeskPilot"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""DeskPilot"""; Flags: runhidden; \
  RunOnceId: "RemoveFirewallRule"
