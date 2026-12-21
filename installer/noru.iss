; NORU GAME HUB installer (Inno Setup 6). Built by scripts/publish.ps1. Per user: never asks for administrator rights.
; Installs only NORU: Sunshine, Moonlight and emulators are the user's choice and are never installed from here.
#ifndef AppVersion
  #error Run scripts/publish.ps1
#endif
; /DTestInstall builds a separate installation, to test updates without touching the real one.
#ifdef TestInstall
  #define AppTitle "NORU TESTE"
  #define AppGuid "0C3D1C0E-5A0B-4B7F-8B43-6B1F4E6B9D10"
#else
  #define AppTitle "NORU GAME HUB"
  #define AppGuid "6E0B4B57-2A0F-4C57-9C6E-0E3B7C1D5A21"
#endif
[Setup]
AppId={{{#AppGuid}}
AppName={#AppTitle}
AppVersion={#AppVersion}
AppPublisher=NORU
DefaultDirName={localappdata}\Programs\{#AppTitle}
DefaultGroupName={#AppTitle}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputBaseFilename=NORU-GAME-HUB-{#AppVersion}-instalador
SetupIconFile=..\assets\noru.ico
UninstallDisplayIcon={app}\NoruGameHub.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#AppDir}\NoruGameHub.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppTitle}"; Filename: "{app}\NoruGameHub.exe"
Name: "{autodesktop}\{#AppTitle}"; Filename: "{app}\NoruGameHub.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NoruGameHub.exe"; Description: "{cm:LaunchProgram,NORU GAME HUB}"; Flags: nowait postinstall skipifsilent
; Update started from inside NORU: open it again.
Filename: "{app}\NoruGameHub.exe"; Flags: nowait; Check: IsNoruUpdate
; Uninstalling keeps the library, play time and covers in %LOCALAPPDATA%\NORU.

[Code]
function IsNoruUpdate: Boolean;
begin
  Result := ExpandConstant('{param:noruupdate|0}') = '1';
end;

{ NORU starts the installer and then closes: wait for it (up to 30 s) instead of closing it by force. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Tries: Integer;
begin
  Result := '';
  if not IsNoruUpdate then Exit;
  Tries := 0;
  while CheckForMutexes('Local\NORU-GAME-HUB-' + GetUserNameString + '-mutex') and (Tries < 120) do
  begin
    Sleep(250);
    Tries := Tries + 1;
  end;
  Sleep(1000);
end;
