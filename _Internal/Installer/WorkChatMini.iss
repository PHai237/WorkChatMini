#ifndef AppVersion
  #error AppVersion must be supplied with /DAppVersion=x.y.z
#endif
#define AppName "Tapple"
#define AppExe "WorkChatMini.exe"

[Setup]
AppId={{C25D9EB5-7ACF-4F72-A712-E93D18DCE828}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
DefaultDirName={localappdata}\Programs\WorkChatMini
DefaultGroupName={#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\Releases
OutputBaseFilename=Tapple-Setup
SetupIconFile=..\Source\Assets\tapple.ico
CloseApplications=no
RestartApplications=no
; One click: no questions, a progress bar, then Tapple opens.
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\Build\WorkChatMini.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Updater\Apply-WorkChatUpdate.ps1"; DestDir: "{app}\_Updater"; Flags: ignoreversion
Source: "..\Updater\Restore-Previous.ps1"; DestDir: "{app}\_Updater"; Flags: ignoreversion
Source: "..\Updater\Run-WorkChatSelfTest.ps1"; DestDir: "{app}\_Updater"; Flags: ignoreversion
Source: "..\Updater\TEST-APP.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "RESTORE-PREVIOUS.bat"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Tapple"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{userdesktop}\Tapple"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Check: WantsDesktopIcon

; The app was called WorkChat Mini before 2.62.0.
[InstallDelete]
Type: files; Name: "{userprograms}\WorkChat Mini.lnk"
Type: files; Name: "{userdesktop}\WorkChat Mini.lnk"

[Run]
Filename: "{tmp}\WebView2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Installing Microsoft Edge WebView2..."; Flags: skipifdoesntexist
Filename: "{app}\{#AppExe}"; Flags: nowait skipifsilent

[Code]
// Never touch %LOCALAPPDATA%\WorkChatMini: it contains Story, credentials, and WebView2 data.
var
  DesktopIcon: Boolean;

// A new installation gets the icon. A later one leaves the desktop as the user arranged it.
function InitializeSetup(): Boolean;
begin
  DesktopIcon := (not FileExists(ExpandConstant('{localappdata}\Programs\WorkChatMini\{#AppExe}')))
    or FileExists(ExpandConstant('{userdesktop}\Tapple.lnk'))
    or FileExists(ExpandConstant('{userdesktop}\WorkChat Mini.lnk'));
  Result := True;
end;

function WantsDesktopIcon(): Boolean;
begin
  Result := DesktopIcon;
end;

// Without any other page Inno Setup still stops at "Ready to Install".
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpReady then
    PostMessage(WizardForm.NextButton.Handle, $00F5, 0, 0); // BM_CLICK, once the window is up
end;

// Tapple shows its pages with the WebView2 Runtime. Windows 11 has it, an older Windows 10 may not.
function HasWebView2(): Boolean;
var
  Version: String;
begin
  Result := (RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version)
    or RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version))
    and (Version <> '') and (Version <> '0.0.0.0');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes('Local\WorkChatMini.Singleton,Local\WorkChatMini.Parked') then
    Result := 'Close Tapple completely from its tray menu before updating.'
  else if not HasWebView2() then
    try
      DownloadTemporaryFile('https://go.microsoft.com/fwlink/p/?LinkId=2124703', 'WebView2Setup.exe', '', nil);
    except
      Result := 'Tapple needs Microsoft Edge WebView2, which could not be downloaded. Check the internet connection and run Setup again.';
    end;
end;
