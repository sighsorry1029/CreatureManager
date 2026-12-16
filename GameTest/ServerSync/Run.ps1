#Requires -Version 7.0
# Uses the pinned r2 offline Pair host. Only the final installed Debug build is tested.
[CmdletBinding()]
param(
    [ValidateRange(2,10)][int]$Cycles=2,
    [string]$Baseline="$HOME\.codex\references\valheim\integrations\serversync\versions\valheim-1.0.32-r2"
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$Repo=(Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$gt=Join-Path $Repo 'GameTest'
$pair=Join-Path $Baseline 'verification\pair'
$meta=Get-Content -LiteralPath "$Baseline\manifest.json" -Raw | ConvertFrom-Json
$modName='CreatureManager.dll'
$mod=Join-Path $Repo "bin\Debug\$modName"
$library=Join-Path $Repo 'Libs\ServerSync.dll'
$pin='B4228FF5275B02FB5EF3E939FB798B10E4178F84C565CEE6DC0373731A653F72'
foreach($file in $library,"$Repo\bin\Debug\Libs\ServerSync.dll"){
    if($meta.artifact.sha256 -ne $pin -or (Get-FileHash -LiteralPath $file).Hash -ne $pin){throw "Unexpected ServerSync input: $file"}
}
foreach($file in 'SmokeHost.cs.txt','LocalPair.cs.txt','OfflinePlatform.cs.txt','ValheimGameTestHost.csproj'){
    $expected=@($meta.sourceFiles | Where-Object path -eq "verification/pair/$file")
    if($expected.Count -ne 1 -or (Get-FileHash -LiteralPath "$pair\$file").Hash -ne $expected[0].sha256){throw "Unexpected test host file: $file"}
}
$inputs=[ordered]@{plugin=(Get-FileHash -LiteralPath $mod).Hash;library=$pin}
. "$gt\tools\Scenario.ps1"
$lease=Enter-ValheimScenario -GameTest $gt -Name ServerSyncQueue -Mode Pair
$states=@{}
$nonce=[Guid]::NewGuid().ToString('N')
$id=$lease.Id
$run=$lease.LogRoot
$work=Join-Path $gt 'tools\obj\ServerSync'
$report=Join-Path $run 'queue.json'
$serverLog=Join-Path $run 'Server'
$utf=[Text.UTF8Encoding]::new($false)
$clients=[System.Collections.Generic.List[object]]::new()

function Start-QueueRole([string]$Role,[string]$RunId){
    $rt=$lease.$Role
    $log="$gt\logs\$RunId\$Role"
    $save="$gt\saves\$RunId\$Role"
    foreach ($folder in $log,$save){[void][IO.Directory]::CreateDirectory($folder)}
    [IO.File]::WriteAllLines("$log\request.txt",[string[]]@('Pair',$lease.Port,$nonce,$modName,'','no'),$utf)
    $argsText="-batchmode -nosound -public 0 -vtm $RunId -savedir ""$save"" -logfile ""$log\player.log"""
    if($Role -eq 'Server'){
        $exe='valheim_server.exe'
        $argsText+=" -nographics -port $($lease.Port)"
        [IO.File]::WriteAllText("$log\cycles",$Cycles.ToString())
    }else{
        $exe='valheim.exe'
        $argsText+=' -force-d3d11 -screen-width 960 -screen-height 540'
    }
    $proc=Start-Process -FilePath "$rt\$exe" -WorkingDirectory $rt -WindowStyle Hidden -ArgumentList $argsText -PassThru
    $states[$Role]=[pscustomobject]@{Id=$RunId;Log=$log;Process=$proc;PID=$proc.Id}
    Write-Host "$Role pid=$($proc.Id) $log"
}

function Wait-QueueStage([string]$Role,[string]$Marker=''){
    $state=$states[$Role]
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while(!$state.Process.WaitForExit(250)){
        if($lease.Lease.HasExited){throw 'Lost VTM lease'}
        if($Marker -and (Test-Path -LiteralPath "$($state.Log)\$Marker")){return}
        if($Role -eq 'Client' -and $states.Server.Process.HasExited){throw 'Server stopped'}
        if($clock.Elapsed.TotalSeconds -gt 180){throw "Timed out $Role $Marker"}
    }
    if($Marker -or $state.Process.ExitCode -ne 0 -or !(Select-String -LiteralPath "$($state.Log)\world.log" -Pattern '^COMPLETE status=PASS errors=0 ' -Quiet)){
        throw "Failed $Role $Marker at $($state.Log)"
    }
}
function Save-QueueLog([string]$Role){
    $log=$states[$Role].Log
    Copy-Item -LiteralPath "$($lease.$Role)\BepInEx\LogOutput.log" -Destination "$log\bepinex.log"
    $bad=Select-String -LiteralPath "$log\bepinex.log" -Pattern '^\[(Error|Fatal)\s*:|Exception in ZRpc|NullReferenceException' | Where-Object {
        $Role -ne 'Server' -or $_.Line -notmatch '^\[Error\s*:\s*Unity Log\]\s*(AsyncResourceUpload failed\.|This custom render path shader|Could not find material Hidden/Video|Could not find video decode shader)'
    }
    if($bad){throw "Unexpected errors in $log\bepinex.log"}
}
try{
    [void][IO.Directory]::CreateDirectory($work)
    foreach($role in 'Server','Client'){
        $rt=$lease.$role
        if([IO.Path]::GetFullPath($rt) -ne "$gt\runtime\$role"){throw "Unexpected $role runtime"}
        $data=if($role -eq 'Server'){'valheim_server_Data'}else{'valheim_Data'}
        if(Get-ChildItem -LiteralPath $rt -File -Force | Where-Object Name -Match '^(steam|party|xgaming)'){throw 'Unexpected online backend'}
        if(Get-ChildItem -LiteralPath "$rt\$data\Plugins" -Recurse -Force -File |Where-Object Name -NotIn 'libonigwrap.dll','lib_burst_generated.dll'){throw 'Unexpected native plugin'}
        $dest="$rt\BepInEx\plugins"
        if(Get-ChildItem -LiteralPath $dest -Force){throw 'Expected an isolated scenario'}
        $inputs["$role.game"]=(Get-FileHash -LiteralPath "$rt\$data\Managed\assembly_valheim.dll").Hash
        $inputs["$role.core"]=(Get-FileHash -LiteralPath "$rt\BepInEx\core\BepInEx.dll").Hash
        & dotnet build "$pair\ValheimGameTestHost.csproj" -c Debug --nologo -p:DeployToGame=false -p:NuGetAudit=false "-p:Role=$role" "-p:Runtime=$rt" "-p:BaseIntermediateOutputPath=$work\$role\obj/" "-p:OutputPath=$work\$role\out/" *> "$run\$role\build.log"
        if($LASTEXITCODE -ne 0){throw "Host build failed, see $run\$role\build.log"}
        $hostDll="$work\$role\out\ValheimGameTestHost.dll"
        $inputs["$role.host"]=(Get-FileHash -LiteralPath $hostDll).Hash
        $stage=@($mod,$hostDll)
        foreach($f in $stage){
            Copy-Item -LiteralPath $f -Destination $dest
            if((Get-FileHash -LiteralPath $f).Hash -ne (Get-FileHash -LiteralPath "$dest\$(Split-Path $f -Leaf)").Hash){throw 'Plugin hash mismatch'}
        }
    }
    # The client starts with no YAML. Only the dedicated server owns this AI definition.
    $config=Join-Path $lease.Server 'BepInEx\config\CreatureManager'
    [void][IO.Directory]::CreateDirectory($config)
    $fixture="ai_serversync_$id.yml"
    [IO.File]::WriteAllLines("$serverLog\$fixture",[string[]]@('- ai: Greyling','  monsterAI:','    alertRange: 37.25'),$utf)
    [IO.File]::Copy("$serverLog\$fixture","$config\$fixture",$false)
    $inputs | ConvertTo-Json | Set-Content -LiteralPath "$run\inputs.json"
    Start-QueueRole Server $id
    Wait-QueueStage Server 'ready'
    for($n=1;$n -le $Cycles;$n++){
        $cid="$id-c$n"
        if(Test-Path -LiteralPath "$gt\logs\$cid"){throw 'Duplicate run id'}
        Start-QueueRole Client $cid
        Wait-QueueStage Client
        Save-QueueLog Client
        $state=$states.Client
        $log=$state.Log
        $sent=@(Select-String -LiteralPath "$log\bepinex.log" -Pattern 'Received [1-9]\d* configs and 2 custom values from the server for mod CreatureManager')
        $pong=@(Select-String -LiteralPath "$log\world.log" -Pattern '^RPC pong world=([A-F0-9]+)')
        if($sent.Count -ne 1 -or $pong.Count -ne 1){throw "Missing or duplicate config/RPC in $log"}
        $applied=Select-String -LiteralPath "$log\bepinex.log" -Pattern ', 1 AI definition\(s\), .* from server synchronized YAML bundle\.' -Quiet
        if(!$applied){throw "Server-only AI definition missing in $log"}
        Wait-QueueStage Server "done-$n"
        $clients.Add([ordered]@{pid=$state.PID;run=$cid;received=$sent[0].Line;serverAI=$applied;world=$pong[0].Matches[0].Groups[1].Value})
        Write-Host (Get-Content -LiteralPath "$serverLog\world.log" -Tail 1)
        $state.Process.Dispose()
        $states.Remove('Client')
    }
    [IO.File]::WriteAllText("$serverLog\finish",$id)
    Wait-QueueStage Server
    Save-QueueLog Server
    $samples=@(foreach($line in Get-Content "$serverLog\world.log"){
        if($line -match '^QUEUE cycle=(\d+) phase=(\w+) peers=(\d+) workers=(\d+)'){
            [ordered]@{cycle=[int]$Matches[1];phase=$Matches[2];peers=[int]$Matches[3];workers=[int]$Matches[4]}
        }
    })
    $pings=@(Select-String -LiteralPath "$serverLog\world.log" -Pattern '^RPC ping world=([A-F0-9]+)')
    if($pings.Count -ne $Cycles -or $samples.Count -ne (2*$Cycles+2)){throw 'Incomplete cycles'}
    for($n=0;$n -lt $Cycles;$n++){
        if($clients[$n].world -ne $pings[$n].Matches[0].Groups[1].Value -or $clients[$n].world -ne $clients[0].world){throw 'World changed'}
        if($samples[2*$n+1].peers -ne 1 -or $samples[2*$n+2].peers -ne 0){throw 'Invalid peer count'}
    }
    $delta=$samples[-1].workers-$samples[0].workers
    $summary=[ordered]@{variant='valheim-1.0.32-r2';run=$id;serverPid=$states.Server.PID;inputs=$inputs;clients=$clients;samples=$samples;retained=$delta}
    $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $report
    if(@($samples|Where-Object {$_.workers -ne $samples[0].workers}).Count){throw "Unexpected queue delta $report"}
    Write-Host "Completed $Cycles connections, retained=$delta $report"
}finally{
    try{
        foreach ($role in $states.Keys){
            $st=$states[$role]
            if(!$st.Process.HasExited){$st.Process.Kill();$st.Process.WaitForExit()}
            $st.Process.Dispose()
            $bep="$($lease.$role)\BepInEx\LogOutput.log"
            if(Test-Path -LiteralPath $bep){Copy-Item -LiteralPath $bep -Destination "$($st.Log)\bepinex.log" -Force}
        }
    }finally{Exit-ValheimScenario -Session $lease}
}
