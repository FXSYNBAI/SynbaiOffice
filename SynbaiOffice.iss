#ifndef MyAppVersion
#define MyAppVersion "0.2.1"
#endif

[Setup]
AppId={{B1A2F8C0-1CE3-4E0C-9C3A-7B7B6A1C4E20}
AppName=Synbai Office
AppVersion={#MyAppVersion}
DefaultDirName={autopf}\Synbai Office
DefaultGroupName=Synbai Office
OutputDir=dist
OutputBaseFilename=SynbaiOfficeSetup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
SetupIconFile=assets\logo\synbai-office-icon.ico
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\SynbaiOffice.exe

[Files]
Source: "publish\SynbaiOffice.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "assets\dictionaries\*"; DestDir: "{app}\assets\dictionaries"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "assets\SpeechToText.ps1"; DestDir: "{app}\assets"; Flags: ignoreversion
Source: "assets\logo\*"; DestDir: "{app}\assets\logo"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "assets\stickers\*"; DestDir: "{app}\assets\stickers"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Synbai Office"; Filename: "{app}\SynbaiOffice.exe"
Name: "{autodesktop}\Synbai Office"; Filename: "{app}\SynbaiOffice.exe"

[Run]
Filename: "{app}\SynbaiOffice.exe"; Description: "Launch Synbai Office"; Flags: nowait postinstall skipifsilent
