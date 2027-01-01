# Read-only measurement. No playback requests, credentials, browser data or track metadata.
param([int]$PlayerId=0,[ValidateRange(10,86400)][int]$Seconds=120,[string]$Report="target/spotify-memory.csv")
$ErrorActionPreference="Stop"
if(!$PlayerId){
    $players=@(Get-Process -Name hush)
    if($players.Count -ne 1){throw 'Specify -PlayerId for the playing instance.'}
    $PlayerId=$players[0].Id
}
$root=Get-Process -Id $PlayerId
if($root.ProcessName -ne 'hush'){throw 'Expected hush.exe'}
$folder=Split-Path $Report
if($folder){New-Item -ItemType Directory -Force $folder|Out-Null}
$clock=[Diagnostics.Stopwatch]::StartNew()
$last=0
$previous=@{}
$totals=0
$rows=do{
    if($root.HasExited){break}
    $all=Get-CimInstance Win32_Process -Property ParentProcessId,ProcessId,Name,KernelModeTime,UserModeTime,CreationDate
    $ids=@($PlayerId)
    do{
        $children=@($all|Where-Object {$_.ParentProcessId -in $ids -and $_.ProcessId -notin $ids}|ForEach-Object ProcessId)
        $ids+=$children
    }while($children.Count)
    $tree=@($all|Where-Object ProcessId -in $ids)
    $now=$clock.Elapsed.TotalSeconds
    $cpu=0
    $current=@{}
    foreach($proc in $tree){
        $key="$($proc.ProcessId)-$($proc.CreationDate.Ticks)"
        $t=([double]$proc.KernelModeTime+[double]$proc.UserModeTime)/1e7
        $current[$key]=$t
        if($previous.ContainsKey($key)){$cpu+=$t-$previous[$key]}elseif($last){$cpu+=$t}
    }
    $stats=@(Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter (($ids|ForEach-Object {"IDProcess=$_"}) -join ' OR '))
    $totals+=$cpu
    [pscustomobject]@{
        seconds=[math]::Round($now,3)
        processes=$tree.Count
        measured=$stats.Count
        webview=@($tree|Where-Object Name -eq 'msedgewebview2.exe').Count
        privateResidentMiB=[math]::Round(($stats|Measure-Object WorkingSetPrivate -Sum).Sum/1MB,2)
        privateCommitMiB=[math]::Round(($stats|Measure-Object PrivateBytes -Sum).Sum/1MB,2)
        cpuOneCorePercent=if($last){[math]::Round(100*$cpu/($now-$last),3)}
    }
    $previous=$current
    $last=$now
    if($now -lt $Seconds){Start-Sleep -Seconds 4}
}while($now -lt $Seconds)
$rows|Export-Csv -LiteralPath $Report
if($rows.Count -lt 2 -or $root.HasExited){throw 'Player exited before sampling finished'}
if($rows|Where-Object {$_.measured -ne $_.processes}){throw 'Incomplete performance counters. Inspect CSV.'}
$rows|Measure-Object privateResidentMiB,privateCommitMiB,webview -Average -Minimum -Maximum|Select-Object Property,Minimum,Average,Maximum
"Mean CPU % of one core = "+[math]::Round(100*$totals/($last-$rows[0].seconds),3)
"Includes all observed children. CPU for a process exiting between samples can be missed."
