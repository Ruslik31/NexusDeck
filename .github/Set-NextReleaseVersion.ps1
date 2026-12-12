[CmdletBinding()]
param(
    [string]$ExpectedVersion,
    [switch]$Rehearsal
)

$ErrorActionPreference = 'Stop'
$path = 'NexusDeck.csproj'
$content = Get-Content -LiteralPath $path -Raw
[xml]$project = $content
$versions = @($project.Project.PropertyGroup.Version | Where-Object { $_ })
if ($versions.Count -ne 1) { throw "Expected one <Version> in $path; found $($versions.Count)." }
$version = $versions[0]
$parsed = [regex]::Match($version, '^(\d+)\.(\d+)\.(\d+)$')
if (!$parsed.Success) { throw "Expected a three-part version; got '$version'." }
$major = [int]$parsed.Groups[1].Value
$minor = [int]$parsed.Groups[2].Value
$patch = [int]$parsed.Groups[3].Value
do {
    $patch++
    if ($patch -ge 10) { $patch = 0; $minor++ }
    if ($minor -ge 10) { $minor = 0; $major++ }
    $nextVersion = "$major.$minor.$patch"

    # A public test release can reserve a version without advancing main.
    $existingTag = git ls-remote origin "refs/tags/v$nextVersion"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not check whether v$nextVersion is already tagged."
    }
} while ($existingTag)

if ($ExpectedVersion -and $ExpectedVersion -cne $nextVersion) {
    throw "The next available version changed from $ExpectedVersion to $nextVersion. Run the workflow again."
}

if (!$Rehearsal) {
    & ./release-notes/Test-ReleaseNotes.ps1 -Path "release-notes/v$nextVersion.md"
}

$updated = ([regex]'<Version>\d+\.\d+\.\d+</Version>').Replace($content, "<Version>$nextVersion</Version>", 1)
if ($updated -eq $content) { throw 'Could not update the project version.' }
Set-Content -LiteralPath $path -Value $updated -Encoding utf8NoBOM -NoNewline
return $nextVersion
