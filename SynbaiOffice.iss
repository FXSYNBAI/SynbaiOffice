[Setup]
AppId={{B1A2F8C0-1CE3-4E0C-9C3A-7B7B6A1C4E20}
AppName=Synbai Office
AppVersion=0.1.0
DefaultDirName={autopf}\Synbai Office
DefaultGroupName=Synbai Office
OutputDir=dist
OutputBaseFilename=SynbaiOfficeSetup-0.1.0
Compression=lzma2
SolidCompression=yes
SetupIconFile=assets\logo\favicon.ico
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\SynbaiOffice.exe

[Files]
Source: "publish\SynbaiOffice.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "assets\dictionaries\*"; DestDir: "{app}\assets\dictionaries"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "assets\SpeechToText.ps1"; DestDir: "{app}\assets"; Flags: ignoreversion
Source: "assets\logo\*"; DestDir: "{app}\assets\logo"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "assets\stickers\*"; DestDir: "{app}\assets\stickers"; Flags: ignoreversion recursesubdirs createallsubdirs
; Motoare bundled (pdf.js/Tesseract etc.) — opționale, ignoră lipsa
Source: "engines\*"; DestDir: "{app}\engines"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{group}\Synbai Office"; Filename: "{app}\SynbaiOffice.exe"
Name: "{autodesktop}\Synbai Office"; Filename: "{app}\SynbaiOffice.exe"

[Run]
Filename: "{app}\SynbaiOffice.exe"; Description: "Launch Synbai Office"; Flags: nowait postinstall skipifsilent
