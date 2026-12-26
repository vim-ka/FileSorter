; FileSorter installer (Inno Setup 6). Build with installer\build.cmd, which publishes the exe first.
; Per-user install, no administrator rights: %LocalAppData%\Programs\FileSorter.

#define AppName "FileSorter"
#define AppExe "FileSorter.exe"
#define PublishDir "..\artifacts\publish\win-x64"
; The version comes from the published exe (<Version> in FileSorter.csproj)
#define AppVersion GetStringFileInfo(PublishDir + "\" + AppExe, "ProductVersion")
#define AppFileVersion GetVersionNumbersString(PublishDir + "\" + AppExe)

[Setup]
; Never change AppId: it identifies the installed program for upgrades and uninstall
AppId={{6CB47925-7B47-46D1-8F04-C7C9C35E3B28}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=vim-ka
AppPublisherURL=https://github.com/vim-ka/FileSorter
VersionInfoVersion={#AppFileVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts\installer
OutputBaseFilename=FileSorter-{#AppVersion}-setup
SetupIconFile=..\FileSorter\app.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The running app (also hidden in the tray) holds this mutex: setup asks to close it first
AppMutex=FileSorter.SingleInstance
CloseApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; The app removes what it registered itself (autostart, "Send to", context menu, notifications)
Filename: "{app}\{#AppExe}"; Parameters: "--uninstall-cleanup"; Flags: waituntilterminated runhidden; RunOnceId: "Cleanup"

[Registry]
; The same entries again, in case the cleanup run could not start: removed at uninstall only
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "FileSorter"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\*\shell\FileSorter.Organize"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Directory\shell\FileSorter.Organize"; Flags: dontcreatekey uninsdeletekey

[UninstallDelete]
Type: files; Name: "{usersendto}\FileSorter.lnk"
; Settings and history in %LocalAppData%\FileSorter are kept
