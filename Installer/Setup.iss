#define AppName "DJI Mic Tools"
#define ExeName "DjiMicTools.exe"

[Setup]
AppId={{6CC40220-0658-4DAE-9CAE-EE28D797517B}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=xFutures
VersionInfoCompany=xFutures
VersionInfoVersion={#GetVersionNumbersString(PublishDir + "\" + ExeName)}
VersionInfoProductName={#AppName}
VersionInfoProductTextVersion={#AppVersion}
SetupIconFile=..\App\DjiMicTools.ico
OutputBaseFilename=DJIMicTools-Setup-{#AppVersion}-{#Arch}
MinVersion=10.0.26100
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
#endif
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#ExeName}
AppMutex=Local\DjiMicTools.Running
CloseApplications=no
RestartApplications=no
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Messages]
SetupAppRunningError=%1 is running.%n%nRight-click the tray icon and choose Exit, then click OK to continue or Cancel to quit.
UninstallAppRunningError=%1 is running.%n%nRight-click the tray icon and choose Exit, then click OK to continue or Cancel to quit.

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#ExeName}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; WorkingDir: "{app}"; Description: "Launch {#AppName}"; Flags: postinstall nowait skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

procedure RemoveSignInEntry(const Name: String);
var
  Command, Expected: String;
begin
  Expected := '"' + ExpandConstant('{app}\{#ExeName}') + '" --sign-in';
  if RegQueryStringValue(HKCU, RunKey, Name, Command) and
    (CompareText(Command, Expected) = 0) then
    RegDeleteValue(HKCU, RunKey, Name);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Settings: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  RemoveSignInEntry('{#AppName}');
  RemoveSignInEntry('DjiMicTools');

  if UninstallSilent then Exit;
  if SuppressibleMsgBox('Also remove local tray and window settings?', mbConfirmation,
    MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then Exit;

  Settings := ExpandConstant('{localappdata}\DjiMicTools');
  DeleteFile(Settings + '\tray-mode.txt');
  DeleteFile(Settings + '\start-hidden');
  RemoveDir(Settings);
end;
