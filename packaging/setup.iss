#ifndef ProductName
#define ProductName "AfroSoftware Suite"
#define ProductExe "AfroSoftware-Suite.exe"
#define AppGuid "78C8873A-143B-406C-A552-1A052844BC2C"
#define FileBase "AfroSoftware-Suite-Setup"
#define SuiteSetupIcon
#endif
[Setup]
AppId={{{#AppGuid}}
AppName={#ProductName}
AppVersion={#ReleaseVersion}
AppPublisher=AfroSoftware
AppPublisherURL=https://afrosoftware.com/software
DefaultDirName={autopf}\AfroSoftware\{#ProductName}
DefaultGroupName=AfroSoftware
DisableProgramGroupPage=yes
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputFolder}
OutputBaseFilename={#FileBase}
UninstallDisplayIcon={app}\{#ProductExe}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
#ifdef SuiteSetupIcon
SetupIconFile=..\src\suite.ico
#endif
CloseApplications=yes
[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\{#ProductExe}"
[Run]
Filename: "{app}\{#ProductExe}"; Description: "Open {#ProductName}"; Flags: postinstall nowait skipifsilent

