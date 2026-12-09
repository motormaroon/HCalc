; HCalc - Inno Setup script.
;
; Compiled by build/release.ps1, which passes two defines:
;   /DAppVersion=<version>     e.g. 0.1.0
;   /DSourceDir=<publish dir>  the self-contained publish output
;
; Per-user install (no admin prompt) into %LOCALAPPDATA%\Programs\HCalc.

[Setup]
AppId={{4A413587-9EDE-488B-B1DD-66C260BD2BE3}
AppName=HCalc
AppVersion={#AppVersion}
AppVerName=HCalc {#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
AppPublisher=HCalc
AppPublisherURL=https://github.com/motormaroon/HCalc
AppSupportURL=https://github.com/motormaroon/HCalc/issues
AppUpdatesURL=https://github.com/motormaroon/HCalc/releases
DefaultDirName={localappdata}\Programs\HCalc
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
SetupIconFile=..\src\HCalc.App\Assets\HCalc.ico
UninstallDisplayIcon={app}\HCalc.App.exe
OutputDir=..\artifacts
OutputBaseFilename=HCalc-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
Name: "startup"; Description: "Start HCalc when Windows starts"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\HCalc"; Filename: "{app}\HCalc.App.exe"; WorkingDir: "{app}"; IconFilename: "{app}\HCalc.App.exe"
Name: "{userdesktop}\HCalc"; Filename: "{app}\HCalc.App.exe"; WorkingDir: "{app}"; IconFilename: "{app}\HCalc.App.exe"; Tasks: desktopicon

[Registry]
; Register "start with Windows" for the current user. The app itself reads this
; value as the source of truth for the setting; uninstall removes the value.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "HCalc"; ValueData: """{app}\HCalc.App.exe"" --startup"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\HCalc.App.exe"; Description: "{cm:LaunchProgram,HCalc}"; Flags: nowait postinstall skipifsilent

; No [UninstallDelete] on purpose: the user's tapes and
; %LOCALAPPDATA%\HCalc\settings.json must survive an uninstall.
