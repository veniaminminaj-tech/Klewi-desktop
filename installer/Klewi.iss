#define MyAppName "Klewi"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "veniaminminaj-tech"
#define MyAppExeName "Klewi.Cli.exe"

[Setup]
AppId={{B9C3D2F4-0F6A-4E12-9C1D-6A7B5E8F9012}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Klewi
DefaultGroupName=Klewi
DisableProgramGroupPage=yes
OutputDir=installer-output
OutputBaseFilename=Klewi-Setup-Windows-x64
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications= no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Klewi"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall Klewi"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Klewi"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Klewi"; Flags: postinstall nowait skipifsilent
