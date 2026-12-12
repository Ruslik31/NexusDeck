# Windows installer and portable ZIP

Nexus Deck targets Windows x64. Setup installs per user (no administrator rights required), normally under `%LOCALAPPDATA%\Programs\Nexus Deck`. It creates a Start menu shortcut, offers a desktop shortcut, and registers the app in Installed Apps. Uninstall from Windows Settings or with `unins000.exe` in the program folder. Uninstall keeps user settings, browser data, and downloaded mods.

## Build locally

From the repository root, use Windows x64, PowerShell 7 (`pwsh`), and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). For Setup, install [Inno Setup 6.7.4 or newer](https://jrsoftware.org/inno-setup/downloads); if the compiler isn't detected, pass `-CompilerPath 'C:\path\to\ISCC.exe'`. The portable ZIP does not use Inno Setup. Run the app and package smoke tests with [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) installed. Node.js 22 is for the [offline JavaScript tests](../README.md#tests), not for packaging.

```powershell
dotnet publish NexusDeck.csproj -c Release -r win-x64 --self-contained true -o release/payload
.\installer\Build-Installer.ps1 -PublishDirectory release/payload -OutputDirectory release/dist
.\installer\Build-Installer.ps1 -PublishDirectory release/payload -OutputDirectory release/dist -Portable
```

Use clean output directories. The scripts use the published executable's product version, which comes from `<Version>` in [NexusDeck.csproj](../NexusDeck.csproj). Expect these four output files:

- `NexusDeck-<version>-win-x64-Setup.exe` and `NexusDeck-<version>-win-x64-Setup.sha256`
- `NexusDeck-<version>-win-x64-Portable.zip` and `NexusDeck-<version>-win-x64-Portable.zip.sha256`

Both packages include the .NET runtime, the license and browser export helper, but no local settings, history, credentials or profiles. They do not include WebView2. If WebView2 is missing, Setup explains how to install the official runtime; it does not install it automatically. Close Nexus Deck before installing or uninstalling; Setup does not force it closed. For portable use, extract to a writable folder and run `NexusDeck.exe`. The app stores portable settings, profile and downloads in `portable-data` next to the executable.

## Checksums

Compare the SHA-256 of each downloaded file to the first field of its accompanying checksum file. For example, from the repository root after a local build:

```powershell
$version = @(([xml](Get-Content -LiteralPath NexusDeck.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ })[0]
$dist = 'release/dist'
$setup = Join-Path $dist "NexusDeck-$version-win-x64-Setup.exe"
$portable = Join-Path $dist "NexusDeck-$version-win-x64-Portable.zip"
$checks = @(
    @{ File = $setup; HashFile = [IO.Path]::ChangeExtension($setup, '.sha256') }
    @{ File = $portable; HashFile = "$portable.sha256" }
)
foreach ($check in $checks) {
    $expected = ((Get-Content -LiteralPath $check.HashFile -Raw).Trim() -split '\s+')[0]
    $actual = (Get-FileHash -LiteralPath $check.File -Algorithm SHA256).Hash
    if ($expected -notmatch '^[0-9a-f]{64}$' -or $actual -ne $expected) {
        throw "SHA-256 mismatch: $($check.File)"
    }
}
```

## Isolated package tests

After building the portable package, use the paths from the checksum example:

```powershell
.\installer\Test-Portable.ps1 -Archive $portable
.\installer\Build-Installer.ps1 -PublishDirectory release/payload -OutputDirectory release/qa -QaBuild
.\installer\Test-Installer.ps1 -SetupPath "release/qa/NexusDeck-InstallerQA-$version-win-x64-Setup.exe"
```

Portable QA checks the archive, checksum, launch, and separate storage. Installer QA exercises startup, reinstallation, uninstallation and preservation of user files using a separate application identity, temporary directory, registry entries and shortcuts. Do not publish the `-QaBuild` installer.

## GitHub builds

For a branch test, go to **Actions → Build Windows test artifacts → Run workflow** and select the branch. Download `NexusDeck-test-windows-x64` from the completed run and check `windows-package-logs` for packaging logs. The packages are available for 14 days; the workflow does not bump the version, tag the branch, or publish a release.

The installer from that artifact still shares the stable installer's identity; **use the portable ZIP in a fresh folder** to keep your installed copy and its settings untouched. This normal installer is distinct from the separate local `-QaBuild` package above.

Stable packages are published through **Actions → Validate and release Windows** on the default branch. See the [release checklist](../README.md#publish-a-stable-release).
