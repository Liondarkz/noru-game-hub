; NORU GAME HUB installer (Inno Setup 6). Built by scripts/publish.ps1. Per user: never asks for administrator rights.
; Installs only NORU: Sunshine, Moonlight and emulators are the user's choice and are never installed from here.
#ifndef AppVersion
  #error Run scripts/publish.ps1
#endif
[Setup]
AppId={{6E0B4B57-2A0F-4C57-9C6E-0E3B7C1D5A21}
AppName=NORU GAME HUB
AppVersion={#AppVersion}
AppPublisher=NORU
DefaultDirName={localappdata}\Programs\NORU GAME HUB
DefaultGroupName=NORU GAME HUB
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\artifacts\release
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
Source: "..\artifacts\release\app\NoruGameHub.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\NORU GAME HUB"; Filename: "{app}\NoruGameHub.exe"
Name: "{autodesktop}\NORU GAME HUB"; Filename: "{app}\NoruGameHub.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NoruGameHub.exe"; Description: "{cm:LaunchProgram,NORU GAME HUB}"; Flags: nowait postinstall skipifsilent
; Uninstalling keeps the library, play time and covers in %LOCALAPPDATA%\NORU.
