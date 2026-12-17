#ifndef MyAppVersion
  #define MyAppVersion "1.4.0"
#endif
#ifndef MyAppFileVer
  #define MyAppFileVer "1.4.0.0"
#endif
#ifndef MyAppExeName
  #define MyAppExeName "OldWinCleaner_v" + MyAppVersion + ".exe"
#endif

[Setup]
AppId={{8D6B9E1A-5B3C-4C29-9A1E-4F2C0D8E9A71}
AppName=Khalid's Old Windows Partition Cleaner
AppVersion={#MyAppVersion}
AppVerName=Khalid's Old Windows Partition Cleaner v{#MyAppVersion}
AppPublisher=Khaled Hassan
AppPublisherURL=https://github.com/khalidhp24-creator/old-windows-partition-cleaner
AppSupportURL=https://github.com/khalidhp24-creator/old-windows-partition-cleaner/issues
AppUpdatesURL=https://github.com/khalidhp24-creator/old-windows-partition-cleaner/releases
AppContact=khalid.hp24@gmail.com
AppCopyright=Copyright (c) 2026 Khaled Hassan
VersionInfoVersion={#MyAppFileVer}
VersionInfoCompany=Khaled Hassan
VersionInfoProductName=Khalid's Old Windows Partition Cleaner
VersionInfoProductTextVersion={#MyAppVersion}
#if VER >= EncodeVer(6,3,0)
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#else
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif
DefaultDirName={autopf}\Old Windows Partition Cleaner
DefaultGroupName=Old Windows Partition Cleaner
AllowNoIcons=yes
LicenseFile=..\LICENSE
PrivilegesRequired=admin
AppMutex=Global\OldWinCleaner_AppMutex,OldWinCleaner_AppMutex
CloseApplications=yes
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\OldWinCleaner.exe
OutputDir=..\dist
OutputBaseFilename=OldWinCleaner_Setup_v{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\bin\{#MyAppExeName}"; DestDir: "{app}"; DestName: "OldWinCleaner.exe"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Old Windows Partition Cleaner"; Filename: "{app}\OldWinCleaner.exe"
Name: "{group}\Uninstall Old Windows Partition Cleaner"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Old Windows Partition Cleaner"; Filename: "{app}\OldWinCleaner.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\OldWinCleaner.exe"; Description: "{cm:LaunchProgram,Old Windows Partition Cleaner}"; Flags: nowait postinstall skipifsilent shellexec
