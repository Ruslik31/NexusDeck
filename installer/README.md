# Windows installer

This installer is for the current Windows user. It defaults to
%LOCALAPPDATA%\Programs\Nexus Deck, creates a Start menu shortcut (and a
desktop shortcut if selected), and registers Nexus Deck in Installed Apps.
Uninstall from Windows Settings or with unins000.exe in the program folder.
The uninstaller removes installed components, the registered entries and its
shortcuts, not user-created settings, browsing data, or downloaded mods.

## Build locally

Requires the .NET 10 SDK and Inno Setup 6.7.4 or newer. Use the official
[Inno Setup download](https://jrsoftware.org/inno-setup/downloads);
the build script also accepts -CompilerPath for a portable or CI compiler.

~~~powershell
dotnet publish NexusDeck.csproj -c Release -r win-x64 --self-contained true -o release/app
.\installer\Build-Installer.ps1 -PublishDirectory release/app -OutputDirectory release/setup
~~~

The build script stages program files from the self-contained publish output
and adds the license and optional browser export helper. It does not import local
settings, local histories, credentials, or browser profiles. The installer and its
SHA-256 file are produced in the output directory. .NET is already in the
installer; Microsoft Edge WebView2 Evergreen Runtime is still required. If it is
missing, Setup explains how to install the official Microsoft runtime; it does not
install it automatically. Running Nexus Deck must be closed before replacing or
removing the installed files; Setup never force-closes the program.

## Isolated test

~~~powershell
.\installer\Build-Installer.ps1 -PublishDirectory release/app -OutputDirectory release/setup -QaBuild
.\installer\Test-Installer.ps1 -SetupPath release/setup/NexusDeck-InstallerQA-1.6.0-win-x64-Setup.exe
~~~

The test installer uses a distinct application identity, temporary directory,
registry entries and shortcuts. The test verifies its startup, reinstallation,
uninstallation and retention of settings. Never publish the QA installer.

## Portable package

Use the same self-contained publish output. The portable ZIP needs WebView2 but
doesn't need an installer or a separate .NET Desktop Runtime. It stores its data,
profile, settings and downloads under portable-data next to NexusDeck.exe.

~~~powershell
.installerBuild-Installer.ps1 -PublishDirectory release/app -OutputDirectory release/setup -Portable
.installerTest-Portable.ps1 -Archive release/setup/NexusDeck-1.6.1-win-x64-Portable.zip
~~~
