#ifndef AppVersion
  #define AppVersion "1.3.0"
#endif
#ifndef PackageSource
  #error PackageSource must point to the prepared portable directory.
#endif
#ifndef ReleaseDir
  #error ReleaseDir must point to the release output directory.
#endif

[Setup]
AppId={{98B0DC16-3172-42DE-B683-307FE5046341}
AppName=Spotify to go
AppVersion={#AppVersion}
AppVerName=Spotify to go {#AppVersion}
AppPublisher=Spotify to go
DefaultDirName={localappdata}\Programs\SpotifyToGo
DefaultGroupName=Spotify to go
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#ReleaseDir}
OutputBaseFilename=SpotifyToGo-{#AppVersion}-Setup-x64
SetupIconFile=..\SpotifyToGo\Assets\App.ico
UninstallDisplayIcon={app}\SpotifyToGo.exe
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
AppMutex=Local\SpotifyToGo.Desktop
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}.0

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PackageSource}\SpotifyToGo.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PackageSource}\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PackageSource}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Spotify to go"; Filename: "{app}\SpotifyToGo.exe"
Name: "{autodesktop}\Spotify to go"; Filename: "{app}\SpotifyToGo.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SpotifyToGo.exe"; Description: "Launch Spotify to go"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  StartupCommand: String;
  ThisCommand: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    ThisCommand := '"' + ExpandConstant('{app}\SpotifyToGo.exe') + '"';
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run',
      'SpotifyToGo', StartupCommand) then
    begin
      if CompareText(StartupCommand, ThisCommand) = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SpotifyToGo');
    end;
  end;
end;
