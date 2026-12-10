; A per-user installer. Inno Setup 6.7.4 or newer.
#ifndef PublishDir
  #error Set PublishDir to the curated publish payload.
#endif
#ifndef DeckVersion
  #error Set DeckVersion to the application product version.
#endif

#ifdef QaBuild
  #define DeckName "Nexus Deck Installer QA"
  #define DeckAppId "{{F97C0AD2-9239-425E-B41E-19069B313BA7}"
#else
  #define DeckName "Nexus Deck"
  #define DeckAppId "{{03A11ECC-EDDB-4DC4-A3D6-BB3306007184}"
#endif

[Setup]
AppId={#DeckAppId}
AppName={#DeckName}
AppVersion={#DeckVersion}
AppVerName={#DeckName} {#DeckVersion}
AppPublisher=Ruslik31
AppPublisherURL=https://github.com/Ruslik31/NexusDeck
AppSupportURL=https://github.com/Ruslik31/NexusDeck/issues
AppUpdatesURL=https://github.com/Ruslik31/NexusDeck/releases
DefaultDirName={localappdata}\Programs\{#DeckName}
DefaultGroupName={#DeckName}
UsePreviousAppDir=yes
DisableDirPage=auto
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=..\assets\NexusDeck.ico
OutputBaseFilename={#DeckName}-{#DeckVersion}-win-x64-Setup
Compression=lzma2
SolidCompression=yes
Uninstallable=yes
UninstallFilesDir={app}
UninstallDisplayName={#DeckName}
UninstallDisplayIcon={app}\NexusDeck.exe
VersionInfoCompany=Ruslik31
VersionInfoDescription={#DeckName} Setup
VersionInfoProductName={#DeckName}
VersionInfoProductVersion={#DeckVersion}
VersionInfoVersion={#DeckVersion}
CloseApplications=no
RestartApplications=no
#ifndef QaBuild
AppMutex=Local\NexusDeckInstalledApp
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.DesktopShortcut=Create a &desktop shortcut
russian.DesktopShortcut=Создать ярлык на &рабочем столе
english.LaunchDeck=Launch Nexus Deck
russian.LaunchDeck=Запустить Nexus Deck
english.MissingWebView2=Nexus Deck requires the Microsoft Edge WebView2 Runtime. Install the Evergreen Runtime from https://developer.microsoft.com/microsoft-edge/webview2/ and then run Setup again.
#include "locales\ru.iss"
russian.MissingWebView2=Для Nexus Deck нужна среда выполнения Microsoft Edge WebView2. Установите Evergreen Runtime с сайта https://developer.microsoft.com/microsoft-edge/webview2/ и снова запустите установщик.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\{#DeckName}"; ValueType: string; ValueName: "InstallLocation"; ValueData: "{app}"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\{#DeckName}"; ValueType: string; ValueName: "Version"; ValueData: "{#DeckVersion}"; Flags: uninsdeletevalue uninsdeletekeyifempty

[Icons]
Name: "{autoprograms}\{#DeckName}"; Filename: "{app}\NexusDeck.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#DeckName}"; Filename: "{app}\NexusDeck.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\NexusDeck.exe"; WorkingDir: "{app}"; Description: "{cm:LaunchDeck}"; Flags: nowait postinstall skipifsilent unchecked

[Code]
const WebViewRegistryPath = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasWebView2Version(RootKey: Integer): Boolean;
var
  Version: String;
  PackedVersion: Int64;
begin
  Result := False;
  if RegQueryStringValue(RootKey, WebViewRegistryPath, 'pv', Version) then
    if StrToVersion(Version, PackedVersion) then
      Result := PackedVersion > 0;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  { WebView2 Runtime uses the 32-bit EdgeUpdate registry view on 64-bit Windows. }
  if not (HasWebView2Version(HKLM32) or HasWebView2Version(HKCU32) or HasWebView2Version(HKCU64)) then
    Result := CustomMessage('MissingWebView2');
end;
