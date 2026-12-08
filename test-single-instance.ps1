[CmdletBinding()]
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference='Stop'
$Exe=(Resolve-Path -LiteralPath $Exe).Path
$scope=[Guid]::NewGuid().ToString('N')
$root=Join-Path ([IO.Path]::GetTempPath()) "NexusDeck-InstanceQA-$scope"
[void][IO.Directory]::CreateDirectory($root)
$ownerFile=Join-Path $root 'owner.txt'
$secondFile=Join-Path $root 'second.txt'
$thirdFile=Join-Path $root 'third.txt'
function Probe($output,[switch]$Signal) {
 $arguments="--qa-single-instance $scope `"$output`""
 if($Signal){$arguments+=' signal'}
 Start-Process -FilePath $Exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
}
$owner=$null;$second=$null;$third=$null
try{
 $owner=Probe $ownerFile
 $until=[DateTime]::UtcNow.AddSeconds(5)
 while(!(Test-Path -LiteralPath "$ownerFile.ready") -and [DateTime]::UtcNow -lt $until -and !$owner.HasExited){Start-Sleep -Milliseconds 50}
 if(!(Test-Path -LiteralPath "$ownerFile.ready")){throw 'First process failed to get the lock'}
 $second=Probe $secondFile -Signal
 if(!$second.WaitForExit(6000) -or [IO.File]::ReadAllText($secondFile) -ne 'secondary'){throw 'Second process failed to defer'}
 if(!$owner.WaitForExit(6000) -or [IO.File]::ReadAllText($ownerFile) -ne 'activated'){throw 'First process did not receive activation'}
 $third=Probe $thirdFile -Signal
 if(!$third.WaitForExit(6000) -or [IO.File]::ReadAllText($thirdFile) -ne 'unexpected-primary'){throw 'Lock was not released on exit'}
 'Single-instance QA: second process deferred, first received activation, lock released.'
}finally{
 foreach($p in @($owner,$second,$third)){if($p -and !$p.HasExited){Stop-Process -Id $p.Id -ErrorAction SilentlyContinue}}
 foreach($f in @($ownerFile,"$ownerFile.ready",$secondFile,$thirdFile)){if(Test-Path -LiteralPath $f){Remove-Item -LiteralPath $f}}
 if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root}
}
