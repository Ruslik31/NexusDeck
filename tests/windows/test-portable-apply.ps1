[CmdletBinding()]
param([string]$ReleaseZip)
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ('NexusDeckPortableQA-'+[Guid]::NewGuid().ToString('N'))
$src=Join-Path $root 'src'
$old=Join-Path $root 'old'
$new=Join-Path $root 'new'
$zip=Join-Path $root 'update.zip'
[void][IO.Directory]::CreateDirectory($src)
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType>
<AssemblyName>NexusDeck</AssemblyName><TargetFramework>net10.0-windows</TargetFramework>
<UseWindowsForms>true</UseWindowsForms><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>
"@ | Set-Content -LiteralPath (Join-Path $src 'Fixture.csproj')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../../src/Updates/PortableAppUpdate.cs'),(Join-Path $PSScriptRoot '../../src/App/DeckInstance.cs') -Destination $src
@"
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
static class Probe
{
 static readonly string[] Required=["NexusDeck.exe","NexusDeck.portable","NexusDeck.dll","NexusDeck.runtimeconfig.json",
  "NexusDeck.deps.json","coreclr.dll","hostfxr.dll","hostpolicy.dll","ui/index.html","ui/locales/available.json"];
 static void Main(string[] args)
 {
  if(PortableAppUpdate.TryRunHelper(args))return;
  var root=AppContext.BaseDirectory;
  if(args.FirstOrDefault()=="--portable-probe-start")
  {
   string result="ready";
   try
   {
    using var gate=DeckInstance.Start(portableApplication:root)??throw new InvalidOperationException();
    PortableAppUpdate.PrepareAndStartAsync(args[1],root,Environment.ProcessId,CancellationToken.None,args[2]).GetAwaiter().GetResult();
   }
   catch(Exception e){result=e.ToString();}
   File.WriteAllText(Path.Combine(root,"handoff.txt"),result);return;
  }
  if(args.FirstOrDefault()=="--portable-probe-safety"){Safety(args[1],args[2]);return;}
  if(args.FirstOrDefault()=="--portable-probe-package")
  {
   try
   {
    Directory.CreateDirectory(args[2]);
    using var zip=File.OpenRead(args[1]);
    typeof(PortableAppUpdate).GetMethod("Extract",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[zip,args[2],CancellationToken.None]);
    typeof(PortableAppUpdate).GetMethod("ValidateInstallation",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[args[2]]);
    File.WriteAllText(args[3],"Accepted package with "+Directory.EnumerateFiles(args[2],"*",SearchOption.AllDirectories).Count()+" packaged files");
   }catch(Exception e){File.WriteAllText(args[3],e.ToString());}
   return;
  }
  File.WriteAllText(Path.Combine(root,"restarted.txt"),Assembly.GetExecutingAssembly().GetName().Version!.ToString());
 }
 static bool Rejects(string name,int attributes=0)
 {
  using var data=new MemoryStream();
  using(var zip=new ZipArchive(data,ZipArchiveMode.Create,leaveOpen:true))
  {
   foreach(var file in Required)zip.CreateEntry(file);
   if(name.Length>0){var extra=zip.CreateEntry(name);extra.ExternalAttributes=attributes;}
  }
  data.Position=0;using var archive=new ZipArchive(data,ZipArchiveMode.Read);
  var validate=typeof(PortableAppUpdate).GetMethod("ValidateArchive",BindingFlags.NonPublic|BindingFlags.Static)!;
  try{validate.Invoke(null,[archive]);return false;}
  catch(TargetInvocationException ex){return ex.InnerException is InvalidDataException;}
 }
 static void Safety(string root,string report)
 {
  Directory.CreateDirectory(root);
  var results=new Dictionary<string,bool>
  {
   ["acceptsRequiredEntries"]=!Rejects(""),
   ["rejectsParentTraversal"]=Rejects("../outside.dll"),
   ["rejectsBackslashPaths"]=Rejects("ui\\child.js"),
   ["rejectsAbsolutePath"]=Rejects("/NexusDeck.dll"),
   ["rejectsAlternateStreams"]=Rejects("ui/index.html:stream"),
   ["rejectsCaseInsensitiveDuplicate"]=Rejects("UI/INDEX.HTML"),
   ["rejectsAmbiguousCaseDirectory"]=Rejects("UI/extra.js"),
   ["rejectsDeviceNames"]=Rejects("COM1.dll"),
   ["rejectsTrailingDot"]=Rejects("ui/folder./script.js"),
   ["rejectsRoamingData"]=Rejects("portable-data/state.json"),
   ["rejectsSettings"]=Rejects("settings.json"),
   ["rejectsExecutableUI"]=Rejects("ui/run.exe"),
   ["rejectsSymlinks"]=Rejects("ui/symlink.js",unchecked((int)0xa0000000)),
   ["rejectsWindowsReparsePoint"]=Rejects("ui/reparse.js",(int)FileAttributes.ReparsePoint)
  };
  var stage=Path.Combine(root,".nexusdeck-update-"+Guid.NewGuid().ToString("N"));
  var payload=Path.Combine(stage,"payload");Directory.CreateDirectory(payload);
  foreach(var name in Required)
  {
   var path=Path.Combine(payload,name);
   Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,"new");
  }
  var userPath=Path.Combine(root,"portable-data","data");Directory.CreateDirectory(userPath);
  File.WriteAllText(Path.Combine(userPath,"library.json"),"preserved");
  File.WriteAllText(Path.Combine(root,"NexusDeck.dll"),"original");
  var locked=Path.Combine(root,"NexusDeck.exe");File.WriteAllText(locked,"original exe");
  using(var hold=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.Read))
  {
   try{typeof(PortableAppUpdate).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[root,stage]);results["rollbackReported"]=false;}
   catch(TargetInvocationException ex){results["rollbackReported"]=ex.InnerException?.GetType().Name=="RolledBackUpdateException";}
  }
  results["rollbackRestoredOldDll"]=File.ReadAllText(Path.Combine(root,"NexusDeck.dll"))=="original";
  results["rollbackRestoredOldExe"]=File.ReadAllText(locked)=="original exe";
  results["rollbackRemovedNewFiles"]=!File.Exists(Path.Combine(root,"hostfxr.dll"));
  results["rollbackPreservedUserData"]=File.ReadAllText(Path.Combine(userPath,"library.json"))=="preserved";
  File.WriteAllText(report,JsonSerializer.Serialize(results));
 }
}
"@ | Set-Content -LiteralPath (Join-Path $src 'Probe.cs')
foreach($v in @('1.0.0','2.0.0')){
 $dest=if($v -eq '1.0.0'){$old}else{$new}
 & dotnet publish (Join-Path $src 'Fixture.csproj') -c Release -r win-x64 --self-contained true "-p:Version=$v" -o $dest | Out-Host
 if($LASTEXITCODE -ne 0){throw 'Fixture publish failed.'}
 [void][IO.Directory]::CreateDirectory((Join-Path $dest 'ui\locales'))
 foreach($pair in @(@('NexusDeck.portable','Nexus Deck portable'),@('ui\index.html',"App $v"),@('ui\locales\available.json','[]'))){
  [IO.File]::WriteAllText((Join-Path $dest $pair[0]),$pair[1])
 }
 Get-ChildItem -LiteralPath $dest -Filter '*.pdb' -File | ForEach-Object {Remove-Item -LiteralPath $_.FullName}
}
$safetyPath=Join-Path $root 'safety.json'
$exe=Join-Path $old 'NexusDeck.exe'
if($ReleaseZip){
 $real=(Resolve-Path -LiteralPath $ReleaseZip).Path
 $packageReport=Join-Path $root 'package.txt'
 $p=Start-Process -FilePath $exe -ArgumentList ('--portable-probe-package "{0}" "{1}" "{2}"' -f $real,(Join-Path $root 'packaged'),$packageReport) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(30000) -or !(Test-Path -LiteralPath $packageReport)){throw "Package validation did not finish in $root"}
 $verified=Get-Content -LiteralPath $packageReport -Raw
 if($verified -notmatch '^Accepted package with [1-9][0-9]* packaged files$'){throw $verified}
 $verified
}
$p=Start-Process -FilePath $exe -ArgumentList ('--portable-probe-safety "{0}" "{1}"' -f (Join-Path $root 'rollback'),$safetyPath) -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(20000) -or !(Test-Path -LiteralPath $safetyPath)){throw "Safety probe did not finish in $root"}
$safety=Get-Content -LiteralPath $safetyPath -Raw | ConvertFrom-Json
$safety | ConvertTo-Json
if(@($safety.PSObject.Properties | Where-Object Value -ne $true).Count){throw "Safety checks failed in $root"}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($new,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
[void][IO.Directory]::CreateDirectory((Join-Path $old 'portable-data\downloads'))
[IO.File]::WriteAllText((Join-Path $old 'portable-data\downloads\personal.zip'),'preserved')
[IO.File]::WriteAllText((Join-Path $old 'portable-data\settings.json'),'saved')
[IO.File]::WriteAllText((Join-Path $old 'personal.txt'),'untouched')
function Run-Update($digest){
 $p=Start-Process -FilePath $exe -ArgumentList ('--portable-probe-start "{0}" {1}' -f $zip,$digest) -WindowStyle Hidden -PassThru
 if(!$p.WaitForExit(30000)){throw "Update probe did not exit in $root"}
 Get-Content -LiteralPath (Join-Path $old 'handoff.txt') -Raw
}
if((Run-Update ('a'*64)) -notmatch 'checksum'){throw 'Modified archive hash was not rejected.'}
$unchanged=Join-Path $old 'ui\locales\available.json'
$originalTimestamp=[DateTime]::new(2001,1,1,0,0,0,[DateTimeKind]::Utc)
[IO.File]::SetLastWriteTimeUtc($unchanged,$originalTimestamp)
$handoff=Run-Update $hash
if($handoff -ne 'ready'){throw "Could not hand off portable update in $root : $handoff"}
$restarted=Join-Path $old 'restarted.txt'
for($i=0;$i -lt 160;$i++){if(Test-Path -LiteralPath $restarted){break}; Start-Sleep -Milliseconds 250}
if(!(Test-Path -LiteralPath $restarted)){throw "Updated app did not restart ($root)"}
$checks=[ordered]@{
 ExactHashRequired=$true
 UpdatedLauncher=(Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -eq '2.0.0'
 NewAppStarted=(Get-Content -LiteralPath $restarted -Raw) -eq '2.0.0.0'
 NewUi=(Get-Content -LiteralPath (Join-Path $old 'ui\index.html') -Raw) -eq 'App 2.0.0'
 PreservedDownloads=(Get-Content -LiteralPath (Join-Path $old 'portable-data\downloads\personal.zip') -Raw) -eq 'preserved'
 PreservedSettings=(Get-Content -LiteralPath (Join-Path $old 'portable-data\settings.json') -Raw) -eq 'saved'
 UnchangedFileNotReplaced=([IO.File]::GetLastWriteTimeUtc($unchanged) -eq $originalTimestamp)
 PreservedUnrelatedFile=(Get-Content -LiteralPath (Join-Path $old 'personal.txt') -Raw) -eq 'untouched'
 RemovedPendingMarker=!(Test-Path -LiteralPath (Join-Path $old 'NexusDeck.update-pending'))
 RemovedPrivateStage=@(Get-ChildItem -LiteralPath $old -Directory -Force -Filter '.nexusdeck-update-*').Count -eq 0
}
[pscustomobject]$checks | ConvertTo-Json
if(@($checks.Keys | Where-Object {!$checks[$_]}).Count){throw "Portable update lifecycle check failed in $root"}
"Portable update validation and lifecycle passed ($root)"
