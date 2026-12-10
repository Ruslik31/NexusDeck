[CmdletBinding()]
param([Parameter(Mandatory)][string]$SetupPath, [string]$UpdateSetupPath)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$setup = (Resolve-Path -LiteralPath $SetupPath).ProviderPath
if ((Split-Path -Leaf $setup) -notmatch '^NexusDeck-InstallerQA-(\d+\.\d+\.\d+(?:\.\d+)?)-win-x64-Setup\.exe$') {
    throw 'Only the isolated QA package built with -QaBuild may be used here.'
}
$version = $Matches[1]
$iconName = 'Nexus Deck Installer QA.lnk'
$start = Join-Path ([Environment]::GetFolderPath('Programs')) $iconName
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) $iconName
$metadata = 'HKCU:\Software\Nexus Deck Installer QA'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{F97C0AD2-9239-425E-B41E-19069B313BA7}_is1'
foreach ($path in @($metadata,$uninstallKey,$start,$desktop)) {
    if (Test-Path -LiteralPath $path) { throw "QA path already exists: $path" }
}

$base = Join-Path ([IO.Path]::GetTempPath()) ('NexusDeckInstallerTest-' + [Guid]::NewGuid().ToString('N'))
$dest = Join-Path $base 'Installed app'
$outside = Join-Path $base 'user-data-sentinel'
[void][IO.Directory]::CreateDirectory($base)
[IO.File]::WriteAllText($outside, 'roaming data stand-in')
$installLog = Join-Path $base 'install.log'
$uninstallLog = Join-Path $base 'uninstall.log'
$uninstaller = Join-Path $dest 'unins000.exe'
$installed = $false
try {
    $silentArgs = '/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=english /TASKS=desktopicon /DIR="{0}" /LOG="{1}"' -f $dest,$installLog
    $p = Start-Process -FilePath $setup -ArgumentList $silentArgs -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "QA install failed: $($p.ExitCode). See $installLog" }
    $installed = $true
    $arp = Get-ItemProperty -LiteralPath $uninstallKey
    $app = Get-ItemProperty -LiteralPath $metadata
    $exe = Join-Path $dest 'NexusDeck.exe'
    $shell = New-Object -ComObject WScript.Shell
    $checks = [ordered]@{
        InstalledApps = $arp.DisplayName -eq 'Nexus Deck Installer QA' -and $arp.DisplayVersion -eq $version
        RegistryInstallPath = $app.InstallLocation -eq $dest -and $app.Version -eq $version
        UninstallerInApp = (Test-Path -LiteralPath $uninstaller -PathType Leaf) -and $arp.UninstallString.Contains($uninstaller)
        InstalledExe = Test-Path -LiteralPath $exe -PathType Leaf
        StartMenu = (Test-Path -LiteralPath $start -PathType Leaf) -and $shell.CreateShortcut($start).TargetPath -eq $exe
        DesktopOption = (Test-Path -LiteralPath $desktop -PathType Leaf) -and $shell.CreateShortcut($desktop).TargetPath -eq $exe
        ContainsRuntime = Test-Path -LiteralPath (Join-Path $dest 'coreclr.dll') -PathType Leaf
        ContainsTranslations = Test-Path -LiteralPath (Join-Path $dest 'ui\locales\available.json') -PathType Leaf
        NoAutoLaunch = @((Get-Process NexusDeck -ErrorAction SilentlyContinue) | Where-Object Path -eq $exe).Count -eq 0
    }

    $p = Start-Process -FilePath $exe -ArgumentList '--qa-startup-window' -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(20000)) { throw "The isolated installed app did not finish its startup smoke test (PID $($p.Id))." }
    $qaReport = Join-Path $dest 'qa-startup-window.json'
    $checks.Startup = $p.ExitCode -eq 0 -and (Test-Path -LiteralPath $qaReport -PathType Leaf) -and
                      ((Get-Content -LiteralPath $qaReport -Raw | ConvertFrom-Json).passed -eq $true)
    if (Test-Path -LiteralPath $qaReport -PathType Leaf) { Remove-Item -LiteralPath $qaReport }

    $preference = Join-Path $dest 'settings.json'
    [IO.File]::WriteAllText($preference, '{"language":"ru"}')

    # Reinstall the same package as a harmless upgrade-path test.
    $again = Start-Process -FilePath $setup -ArgumentList $silentArgs -WindowStyle Hidden -Wait -PassThru
    $checks.ReinstallKeepsSettings = $again.ExitCode -eq 0 -and
        (Test-Path -LiteralPath $preference) -and [IO.File]::ReadAllText($preference) -eq '{"language":"ru"}'

    if ($UpdateSetupPath) {
        $updateSetup = (Resolve-Path -LiteralPath $UpdateSetupPath).ProviderPath
        if ((Split-Path -Leaf $updateSetup) -notmatch '^NexusDeck-InstallerQA-(\d+\.\d+\.\d+(?:\.\d+)?)-win-x64-Setup\.exe$') { throw 'Expected an isolated QA update package.' }
        $nextVersion = $Matches[1]
        if ([version]$nextVersion -le [version]$version) { throw 'Expected a newer QA update.' }
        $wrong = Join-Path $base 'Unregistered app'
        $badArgs = '/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCANCEL /DECKUPDATE /LANG=english /DIR="{0}"' -f $wrong
        $result = Start-Process -FilePath $updateSetup -ArgumentList $badArgs -WindowStyle Hidden -Wait -PassThru
        $checks.RejectsUnregisteredUpdateTarget = $result.ExitCode -ne 0 -and !(Test-Path -LiteralPath (Join-Path $wrong 'NexusDeck.exe'))
        $updateLog = Join-Path $base 'update.log'
        $upgradeArgs = '/SP- /SILENT /NORESTART /NOCANCEL /DECKUPDATE /LANG=english /DIR="{0}" /LOG="{1}"' -f $dest,$updateLog
        $updated = Start-Process -FilePath $updateSetup -ArgumentList $upgradeArgs -WindowStyle Hidden -Wait -PassThru
        $checks.AppUpdateCompleted = $updated.ExitCode -eq 0 -and ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -split '\+',2)[0] -eq $nextVersion
        $checks.AppUpdateUsedProgressWindow = Select-String -Quiet -SimpleMatch 'Nexus Deck update progress opened.' -LiteralPath $updateLog
        $checks.AppUpdateRelaunched = (Test-Path -LiteralPath $qaReport -PathType Leaf) -and ((Get-Content -LiteralPath $qaReport -Raw | ConvertFrom-Json).passed -eq $true)
        $checks.AppUpdateRefreshedRegistration = (Get-ItemProperty -LiteralPath $uninstallKey).DisplayVersion -eq $nextVersion -and (Get-ItemProperty -LiteralPath $metadata).Version -eq $nextVersion
        $checks.AppUpdateKeepsSettings = [IO.File]::ReadAllText($preference) -eq '{"language":"ru"}'
        $checks.AppUpdateKeepsShortcuts = (Test-Path -LiteralPath $start -PathType Leaf) -and (Test-Path -LiteralPath $desktop -PathType Leaf)
    }
    $removeArgs = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="{0}"' -f $uninstallLog
    $un = Start-Process -FilePath $uninstaller -ArgumentList $removeArgs -WindowStyle Hidden -Wait -PassThru
    for ($i=0; $i -lt 50 -and ((Test-Path -LiteralPath $uninstallKey) -or (Test-Path -LiteralPath $exe)); $i++) {
        Start-Sleep -Milliseconds 200
    }
    $installed = $false
    $checks.UninstallExit = $un.ExitCode -eq 0
    $checks.RemovedRegistry = !(Test-Path -LiteralPath $metadata) -and !(Test-Path -LiteralPath $uninstallKey)
    $checks.RemovedShortcuts = !(Test-Path -LiteralPath $start) -and !(Test-Path -LiteralPath $desktop)
    $checks.RemovedProgram = !(Test-Path -LiteralPath $exe)
    $checks.KeptSettings = (Test-Path -LiteralPath $preference) -and [IO.File]::ReadAllText($preference) -eq '{"language":"ru"}'
    $checks.KeptOutsideData = [IO.File]::ReadAllText($outside) -eq 'roaming data stand-in'
    [pscustomobject]$checks | ConvertTo-Json
    $bad = @($checks.Keys | Where-Object { !$checks[$_] })
    if ($bad.Count) { throw "Installer QA failed: $($bad -join ', '). Logs: $base" }
    "Installer QA passed ($($checks.Count) checks); logs: $base"
} finally {
    if ($installed -and (Test-Path -LiteralPath $uninstaller -PathType Leaf)) {
        Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait
    }
}
