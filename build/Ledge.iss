#ifndef AppVersion
  #define AppVersion "2.1.0"
#endif
#ifndef SetupName
  #define SetupName "Ledge-Setup"
#endif
#ifndef PublishDir
  #define PublishDir SourcePath + "..\artifacts\app"
#endif

[Setup]
AppId={{AE2E5E6F-8C43-4E85-9ADB-2EE21AA81C3F}
AppName=Ledge
AppVersion={#AppVersion}
AppPublisher=Ledge
DefaultDirName={localappdata}\Ledge
DefaultGroupName=Ledge
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename={#SetupName}
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\Ledge.exe
; Ledge look: rounded Windows 11 controls, Ledge's paper colour in light mode and its charcoal in dark mode
; (follows the Windows setting, like Ledge's System theme). The uninstaller uses the same style.
; Pictures come from build/make-installer-art.py.
WizardStyle=modern dynamic windows11 includetitlebar hidebevels
WizardBackColor=#ECEAE5
WizardBackColorDynamicDark=#202226
WizardImageBackColor=#ECEAE5
WizardImageBackColorDynamicDark=#202226
WizardSmallImageBackColor=#ECEAE5
WizardSmallImageBackColorDynamicDark=#202226
WizardImageFile=art\side-100.png,art\side-150.png,art\side-200.png
WizardSmallImageFile=art\small-100.png,art\small-150.png,art\small-200.png
WizardImageFileDynamicDark=art\side-100.png,art\side-150.png,art\side-200.png
WizardSmallImageFileDynamicDark=art\small-100.png,art\small-150.png,art\small-200.png
Compression=lzma2/ultra64
SolidCompression=yes
AppMutex=Local\Ledge
CloseApplications=yes
RestartApplications=no
DisableProgramGroupPage=yes
Uninstallable=yes

[Tasks]
Name: "autostart"; Description: "Start Ledge when I sign in to Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PublishDir}\Ledge.exe"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Ledge 2.0.x shipped an offline Smart search model and its helper files; remove them on upgrade.
Type: filesandordirs; Name: "{app}\models"
Type: filesandordirs; Name: "{app}\licenses"
Type: files; Name: "{app}\msvcp140*.dll"
Type: files; Name: "{app}\vcruntime140*.dll"
Type: filesandordirs; Name: "{localappdata}\Ledge\Search"

[Icons]
Name: "{group}\Ledge"; Filename: "{app}\Ledge.exe"; IconFilename: "{app}\Ledge.exe"
Name: "{autodesktop}\Ledge"; Filename: "{app}\Ledge.exe"; IconFilename: "{app}\Ledge.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Ledge.exe"; Parameters: "--configure-startup={code:StartupChoice}"; Flags: runhidden waituntilterminated
Filename: "{app}\Ledge.exe"; Description: "Open Ledge"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Ledge"; Flags: uninsdeletevalue

[Code]
function StartupChoice(Param: String): String;
begin
  if WizardIsTaskSelected('autostart') then Result := 'true'
  else Result := 'false';
end;

// Notes and settings live in AppData\Roaming\Ledge and are deliberately
// absent from UninstallDelete: uninstalling the app never deletes notes.
