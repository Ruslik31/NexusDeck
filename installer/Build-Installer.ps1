[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$CompilerPath,
    [switch]$QaBuild,
    [switch]$Portable
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$source = (Resolve-Path -LiteralPath $PublishDirectory).ProviderPath
$exe = Join-Path $source 'NexusDeck.exe'
$releaseFiles = @('NexusDeck.exe', 'NexusDeck.dll', 'NexusDeck.runtimeconfig.json',
    'NexusDeck.deps.json', 'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll', 'ui\index.html',
    'ui\locales\available.json', 'ui\locales\en.json', 'ui\locales\ru.json')
foreach ($required in $releaseFiles) {
    if (!(Test-Path -LiteralPath (Join-Path $source $required) -PathType Leaf)) {
        throw "Missing $required. Supply a clean, self-contained win-x64 dotnet publish directory."
    }
}

$productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -split '\+', 2
$version = $productVersion[0]
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "Unsupported product version: $version"
}

if ($Portable -and $QaBuild) { throw "Portable and QaBuild cannot be combined." }
if (!$Portable -and !$CompilerPath) {
    $inPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    $CompilerPath = @(
        $(if ($inPath) { $inPath.Source }),
        "$env:LOCALAPPDATA\NexusDeckBuildTools\Inno-6.7.4\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
}
if (!$Portable -and !$CompilerPath) { throw 'Inno Setup ISCC.exe not found. Pass its path as -CompilerPath.' }
$compiler = if (!$Portable) { (Resolve-Path -LiteralPath $CompilerPath).ProviderPath }

$project = Split-Path -Parent $PSScriptRoot
$resolveNew = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$out = [IO.Directory]::CreateDirectory($resolveNew).FullName
if ($out.TrimEnd('\') -eq $source.TrimEnd('\') -or
    $out.StartsWith($source.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep the installer output outside the application publish directory.'
}
$base = if ($QaBuild) { "NexusDeck-InstallerQA-$version-win-x64-Setup" } else { "NexusDeck-$version-win-x64-Setup" }

# Stage an explicit allowlist into a new temporary directory. Never include a user profile,
# local JSON settings, private backups, browser/session files, or QA artifacts.
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
$stage = Join-Path $tempRoot ('NexusDeckPayload-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    if ((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Publish directory may not be a junction or symbolic link.'
    }
    $entries = @(Get-ChildItem -LiteralPath $source -Force -Recurse)
    if (@($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) {
        throw 'Symbolic links and junctions are not allowed in the publish payload.'
    }
    foreach ($item in $entries) {
        if ($item.PSIsContainer) { continue }
        $relative = $item.FullName.Substring($source.TrimEnd('\').Length + 1)
        $allowed = $false
        if ($item.DirectoryName -eq $source) {
            $allowed = ($item.Extension -ieq '.dll') -or
                ($item.Name -iin @('NexusDeck.exe','createdump.exe','NexusDeck.deps.json','NexusDeck.runtimeconfig.json','LICENSE'))
        } elseif ($relative -like 'ui\*') {
            # Include resources from this checkout only, not extra files in publish output.
            $allowed = ((Test-Path -LiteralPath (Join-Path $project $relative) -PathType Leaf) -and
                ($item.Extension -iin @('.html','.js','.css','.png','.ico','.svg','.webp','.woff2'))) -or
                ($relative -imatch '^ui\\locales\\(?:available|ar|cs|de|en|es|fr|it|ja|ko|nl|pl|pt-BR|ru|tr|uk|vi|zh-CN|zh-TW)\.json$')
        } elseif ($relative -imatch '^(?:[a-z]{2,3}(?:-[a-z]{2,8}){0,2}\\.+\.resources\.dll|runtimes\\.+\.dll)$') {
            $allowed = $true
        }
        if ($allowed) {
            # v1.6.9 accepts JS resources under ui/, but its fixed JSON allowlist predates ru.json.
        $destinationName = if ($Portable -and $relative -ieq "ui\locales\ru.json") { "ui\i18n\ru.js" } else { $relative }
        $target = Join-Path $stage $destinationName
            [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
            if ($destinationName -ne $relative) {
                $json = [IO.File]::ReadAllText($item.FullName).TrimEnd()
                [IO.File]::WriteAllText($target, "const nexusDeckRussianCatalog = $json;", [Text.UTF8Encoding]::new($false))
            } else { Copy-Item -LiteralPath $item.FullName -Destination $target }
        }
    }
    foreach ($required in $releaseFiles) {
        $name = if ($Portable -and $required -ieq "ui\locales\ru.json") { "ui\i18n\ru.js" } else { $required }
        if (!(Test-Path -LiteralPath (Join-Path $stage $name) -PathType Leaf)) {
            throw "Release payload is missing $required"
        }
    }
    # The optional browser export helper is included as inert files, never installed into a browser.
    $helper = Join-Path $stage 'browser-helper'
    [void][IO.Directory]::CreateDirectory($helper)
    $helperSource = Join-Path $project 'browser-helper'
    foreach ($name in @('history.js','manifest.json','popup.css','popup.html','popup.js','КАК ИСПОЛЬЗОВАТЬ.txt')) {
        $file = Join-Path $helperSource $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination $helper }
    }

    # Embed the helper's locale in its existing popup so older portable updaters accept it.
    $popup = Join-Path $helper 'popup.html'
    $localeJson = [IO.File]::ReadAllText((Join-Path $helperSource 'popup-ru.json')).Replace('<','\u003C')
    $localeMarkup = '<script id="popup-ru" type="application/json">' + $localeJson + '</script>'
    [IO.File]::WriteAllText($popup, [IO.File]::ReadAllText($popup).Replace('</body>', $localeMarkup + '</body>'), [Text.UTF8Encoding]::new($false))

    $license = Join-Path $project 'LICENSE'
    if (Test-Path -LiteralPath $license -PathType Leaf) {
        Copy-Item -LiteralPath $license -Destination (Join-Path $stage 'LICENSE') -Force
    }

    if ($Portable) {
        $base = "NexusDeck-$version-win-x64-Portable.zip"
        $zip = Join-Path $out $base
        if (Test-Path -LiteralPath $zip) { throw "Archive already exists: $zip" }
        [IO.File]::WriteAllText((Join-Path $stage 'NexusDeck.portable'), "Nexus Deck portable")
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$zip.sha256", "$hash  $base" + [Environment]::NewLine,
            [Text.UTF8Encoding]::new($false))
        Get-Item -LiteralPath $zip
        return
    }

    $args = @("/DPublishDir=$stage", "/DDeckVersion=$version", "/O$out", "/F$base")
    if ($QaBuild) { $args += '/DQaBuild' }
    & $compiler @args (Join-Path $PSScriptRoot 'NexusDeck.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC exited with $LASTEXITCODE" }
    $result = Get-Item -LiteralPath (Join-Path $out "$base.exe")
    $hash = (Get-FileHash -LiteralPath $result.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $out "$base.sha256"), "$hash  $($result.Name)" + [Environment]::NewLine,
        [Text.UTF8Encoding]::new($false))
    $result
} finally {
    $stage = [IO.Path]::GetFullPath($stage)
    if ($stage.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path -Leaf $stage) -match '^NexusDeckPayload-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $stage -PathType Container)) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
