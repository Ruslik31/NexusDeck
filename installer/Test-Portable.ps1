[CmdletBinding()]
param([Parameter(Mandatory)][string]$Archive)
$ErrorActionPreference='Stop'
$Archive=(Resolve-Path -LiteralPath $Archive).ProviderPath
$base=Split-Path -Leaf $Archive
if($base -notmatch '^NexusDeck-\d+\.\d+\.\d+(?:\.\d+)?-win-x64-Portable\.zip$'){throw 'Not a Nexus Deck portable package'}
$expected=((Get-Content -LiteralPath "$Archive.sha256" -Raw).Trim() -split '\s+')[0]
if($expected -notmatch '^[0-9a-fA-F]{64}$' -or (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $expected){throw 'Portable SHA-256 mismatch'}
$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
$root=Join-Path $temp ('NexusDeckPortableQA-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try{
 Expand-Archive -LiteralPath $Archive -DestinationPath $root
 foreach($file in @('NexusDeck.portable','NexusDeck.exe','NexusDeck.dll','coreclr.dll','ui/index.html','LICENSE','browser-helper/manifest.json','ui/locales/en.json','ui/i18n/ru.js','browser-helper/popup.html')){
  if(!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)){throw "Missing $file"}
 }
 if(!(Select-String -Quiet -SimpleMatch 'id="popup-ru"' -LiteralPath (Join-Path $root 'browser-helper/popup.html'))){throw 'Missing packaged browser-helper locale'}
 if(Test-Path -LiteralPath (Join-Path $root 'portable-data')){throw 'Unexpected portable user data'}
 $blocked='key.dat','user.json','mods.json','settings.json'
 if(@(Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object Name -In $blocked).Count){throw 'Unexpected files in portable archive'}
 foreach($case in @('startup-window','storage')){
  $p=Start-Process -FilePath (Join-Path $root 'NexusDeck.exe') -ArgumentList "--qa-$case" -WindowStyle Hidden -PassThru
  if(!$p.WaitForExit(20000)){Stop-Process -Id $p.Id;throw "Portable QA timeout: $case"}
  if($p.ExitCode -ne 0){throw "Portable QA failed to start: $case"}
  $report=Get-Content -LiteralPath (Join-Path $root "qa-$case.json") -Raw | ConvertFrom-Json
  if($case -eq 'startup-window' -and !$report.passed){throw 'Portable startup checks failed'}
  if($case -eq 'storage' -and (!$report.portableStoresDataBesideExe -or !$report.portableProfileAndDownloadsAreIsolated -or !$report.portableDoesNotTouchInstalledData)){throw 'Portable storage checks failed'}
 }
 'Portable QA passed: checksum, runtime, browser helper, launch, isolated storage.'
}finally{
 $root=[IO.Path]::GetFullPath($root)
 if($root.StartsWith($temp,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $root) -match '^NexusDeckPortableQA-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $root)){
  Remove-Item -LiteralPath $root -Recurse -Force
 }
}
