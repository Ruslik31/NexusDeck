[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path)

$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
    throw "Missing $Path. Copy release-notes/template.md and write both sections."
}

$body = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Path).ProviderPath).Replace("`r`n", "`n").Trim()
$sections = [regex]::Match($body, '(?s)\A## English\n\s*(?<en>.+?)\n## Русский\n\s*(?<ru>.+)\z')
if (!$sections.Success -or $sections.Groups['en'].Value -cnotmatch '[A-Za-z]{2}' -or
    $sections.Groups['ru'].Value -cnotmatch '[А-Яа-яЁё]{2}' -or
    [regex]::Matches($body, '(?m)^## (English|Русский)$').Count -ne 2 -or
    $body.Contains('<!-- Replace') -or $body.Contains('<!-- Замени')) {
    throw 'Release notes must include actual changes under "## English", followed by "## Русский".'
}
