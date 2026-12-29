$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference=$false
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$env:MATRIX_TEST_DIR = Join-Path (Resolve-Path obj) ('cli-' + [Guid]::NewGuid().ToString('N'))
$cli = Join-Path (Resolve-Path obj) 'TestCLI.exe'
function Invoke-TestCommand {
    $raw = & $cli @args
    if ($LASTEXITCODE -ne 0) { throw "$args failed ($LASTEXITCODE) $raw" }
    return ($raw | ConvertFrom-Json)
}
function Assert-CommandResult ($result,$label) {
    if (-not $result) { throw "Failed $label" }
}
function Assert-RejectedCommand {
    $raw = & $cli @args
    if ($LASTEXITCODE -eq 0 -or ($raw | ConvertFrom-Json).ok) { throw "Should reject $args" }
}
$hostApp=$null
try {
    Assert-CommandResult (-not (Invoke-TestCommand status).running) 'offline'
    Invoke-TestCommand set A3 5 1 82.5 A3 6 2 77 B3 8 1 12 | Out-Null
    Invoke-TestCommand save 2 '后环绕 电影' | Out-Null
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 82.5) 'offline read'
    Assert-RejectedCommand set A3 5 1 51 A9 1 1 33
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 82.5) 'atomic offline'
    Assert-RejectedCommand load 8
    Assert-RejectedCommand export (Join-Path $env:MATRIX_TEST_DIR 'Current.xml')
    Assert-RejectedCommand set A3 1 1 NaN
    Assert-RejectedCommand set A3 0 1 50
    Assert-RejectedCommand set A3 1 1 101
    $core = Invoke-TestCommand start
    Assert-CommandResult ($core.running -and $core.connected -and $core.corePid -gt 0) 'headless connect'
    $next = Invoke-TestCommand start
    Assert-CommandResult ($next.corePid -eq $core.corePid) 'idempotent start'
    Assert-CommandResult ((Invoke-TestCommand status).data.blocks -gt 0) 'native callbacks without GUI'
    Assert-CommandResult (-not (Invoke-TestCommand disconnect).connected) 'disconnect'
    Assert-CommandResult ((Invoke-TestCommand connect).corePid -eq $core.corePid) 'resume same process'
    $hostApp = Start-Process -FilePath .\obj\TestDesk.exe -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 650
    Assert-CommandResult ((Invoke-TestCommand status).running) 'attached'
    Assert-CommandResult ((Invoke-TestCommand list).data[1].name -eq '后环绕 电影') 'Chinese labels'
    Assert-CommandResult ((Invoke-TestCommand set A3 5 1 20 b3 8 1 59).running) 'online batch'
    Assert-CommandResult ((Invoke-TestCommand get b3 8 1).data[0].percent -eq 59) 'online value'
    Invoke-TestCommand save 3 '游戏' | Out-Null
    Assert-CommandResult ((Invoke-TestCommand load '后环绕 电影').preset -eq 2) 'named load'
    Assert-CommandResult ((Invoke-TestCommand get B3 8 1).data[0].percent -eq 12) 'all buses restored'
    Assert-CommandResult ((Invoke-TestCommand load 3).preset -eq 3) 'number load'
    Assert-RejectedCommand set A3 5 1 51 A3 9 1 33
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'atomic online'
    Invoke-TestCommand clear A3 | Out-Null
    Assert-CommandResult ((Invoke-TestCommand get A3).data.Count -eq 0) 'clear'
    Invoke-TestCommand undo | Out-Null
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'undo'
    $path = Join-Path $env:MATRIX_TEST_DIR '路由 01.xml'
    Invoke-TestCommand export $path | Out-Null
    Invoke-TestCommand reset A3 | Out-Null
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 0) 'reset'
    Invoke-TestCommand import $path | Out-Null
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'xml round trip'
    Start-Sleep -Milliseconds 700
    $snapshot = Get-Content (Join-Path $env:MATRIX_TEST_DIR 'gui-state.json') -Raw | ConvertFrom-Json
    Assert-CommandResult ($snapshot.corePid -eq $core.corePid -and $snapshot.connected -and $snapshot.data.g[132] -eq 0.2) 'GUI mirrors core'
    $closeFlag=Join-Path $env:MATRIX_TEST_DIR 'close-view'
    Set-Content -LiteralPath $closeFlag -Value 'close isolated test GUI'
    Assert-CommandResult ($hostApp.WaitForExit(4500) -and $hostApp.ExitCode -eq 0) 'normal GUI exit'
    Remove-Item -LiteralPath $closeFlag
    $after = Invoke-TestCommand status
    Assert-CommandResult ($after.connected -and $after.corePid -eq $core.corePid) 'audio survives GUI exit'
    $processes = foreach ($n in 1..6) {
        Start-Process -FilePath $cli -ArgumentList 'set','A2',$n,'1',($n*10) -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $env:MATRIX_TEST_DIR "result-$n.txt")
    }
    foreach($proc in $processes){
        if(-not $proc.WaitForExit(10000) -or $proc.ExitCode -ne 0){throw 'parallel commands failed'}
    }
    foreach($n in 1..6){
        Assert-CommandResult ((Invoke-TestCommand get A2 $n 1).data[0].percent -eq ($n*10)) 'serialized updates'
    }
    $last = Invoke-TestCommand status
    Assert-CommandResult ($last.connected -and $last.data.blocks -gt $after.data.blocks) 'still processing'
    Remove-Item -LiteralPath (Join-Path $env:MATRIX_TEST_DIR 'gui-state.json')
    $hostApp = Start-Process -FilePath .\obj\TestDesk.exe -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 950
    $again = Get-Content (Join-Path $env:MATRIX_TEST_DIR 'gui-state.json') -Raw | ConvertFrom-Json
    Assert-CommandResult ($again.corePid -eq $core.corePid -and $again.connected -and $again.data.g[64] -eq 0.1) 'reopen with active audio'
    Set-Content -LiteralPath $closeFlag -Value 'close again'
    Assert-CommandResult ($hostApp.WaitForExit(4500) -and $hostApp.ExitCode -eq 0) 'normal GUI re-exit'
    # Simulated VAIO only. Verify automatic switching while the desktop client is closed.
    $signal = Join-Path $env:MATRIX_TEST_DIR 'mask.txt'
    function Set-TestSignal([int]$bits) {
        [IO.File]::WriteAllText($signal, [string]$bits)
    }
    function Read-Auto {
        return (Invoke-TestCommand auto status).autoMix
    }
    function Wait-AutoState([string]$state) {
        $limit = [Diagnostics.Stopwatch]::StartNew()
        do {
            $r=Read-Auto
            if ($r.state -eq $state) { return $r }
            Start-Sleep -Milliseconds 60
        } while ($limit.ElapsedMilliseconds -lt 3200)
        throw "Missing state $state. Got $($r | ConvertTo-Json -Compress)"
    }
    Assert-CommandResult ((Read-Auto).state -eq 'off') 'off by default'
    Assert-RejectedCommand auto presets 2 2
    Assert-RejectedCommand auto presets 1 2
    Assert-RejectedCommand auto sub --source A3
    Assert-RejectedCommand auto sub --threshold -300
    Assert-CommandResult ((Read-Auto).state -eq 'off') 'invalid settings leave state unchanged'
    $before=Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Current.xml')
    Set-TestSignal 259
    $legacy=Invoke-TestCommand auto sub --threshold -55 --hold 150 --reset 500
    Assert-CommandResult ($legacy.warning -match 'threshold' -and $legacy.autoMix.detection -eq 'nonzero') 'legacy CLI threshold retired'
    Assert-CommandResult ((Wait-AutoState stereo).activeMask -eq 3) 'tiny left and right trigger stereo'
    foreach($bit in 4,8,16,32,64,128){
        Set-TestSignal (256 + $bit)
        Start-Sleep -Milliseconds 110
        $s=Wait-AutoState multichannel
        Assert-CommandResult ($s.lockMask -eq $bit -and $s.activeMask -eq $bit -and $s.route -eq 'native') 'tiny activity on each non-front channel'
    }
    Set-TestSignal 257
    Start-Sleep -Milliseconds 600
    $s=Read-Auto
    Assert-CommandResult ($s.locked -and $s.lockMask -eq 128 -and $s.activeMask -eq 1) 'tiny level keeps lock with remembered channel'
    Set-TestSignal 0
    Start-Sleep -Milliseconds 700
    $s=Read-Auto
    Assert-CommandResult (!$s.locked -and $s.lockMask -eq 0 -and $s.state -eq 'silent') 'exact zero unlocks and clears lights'
    Write-Output 'Zero detection OK: 1e-8 on channels 1-8, digital silence, native lock history, legacy option'
    Set-TestSignal 0
    Invoke-TestCommand auto sub --hold 400 --reset 1000 | Out-Null
    Start-Sleep -Milliseconds 600
    Assert-CommandResult ((Read-Auto).route -eq 'hold') 'silence cannot upmix'
    Set-TestSignal 3
    Assert-CommandResult ((Wait-AutoState stereo).route -eq 'upmix') 'bass engaged'
    Set-TestSignal 8
    Assert-CommandResult ((Wait-AutoState multichannel).locked) 'LFE locks'
    Set-TestSignal 3
    Start-Sleep -Milliseconds 750
    Assert-CommandResult ((Read-Auto).state -eq 'locked') 'front-only passage keeps native'
    Set-TestSignal 0
    Start-Sleep -Milliseconds 220
    Assert-CommandResult ((Read-Auto).locked) 'short silence'
    Set-TestSignal 1
    Wait-AutoState locked | Out-Null
    Set-TestSignal 0
    Start-Sleep -Milliseconds 1250
    $s=Read-Auto
    Assert-CommandResult (!$s.locked -and $s.state -eq 'silent' -and $s.route -eq 'native') 'unlock without switching'
    Set-TestSignal 3
    Assert-CommandResult ((Wait-AutoState stereo).route -eq 'upmix') 'second stereo wait'
    Set-TestSignal -1
    Wait-AutoState paused | Out-Null
    $afterBass=Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Current.xml')
    Assert-CommandResult ($before.Hash -eq $afterBass.Hash) 'bass untouched matrix'
    Set-TestSignal 3
    $presetFiles=Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Preset-*.xml')
    Invoke-TestCommand auto presets 2 3 --hold 300 --reset 800 | Out-Null
    Wait-AutoState stereo | Out-Null
    Assert-CommandResult ((Invoke-TestCommand status).preset -eq 3) 'stereo calls preset 3'
    Set-TestSignal 4
    Wait-AutoState multichannel | Out-Null
    Assert-CommandResult ((Invoke-TestCommand status).preset -eq 2) 'center calls preset 2'
    Assert-RejectedCommand load 8
    Assert-CommandResult ((Read-Auto).settings.enabled) 'empty slot does not disengage'
    Invoke-TestCommand set A3 5 1 66 | Out-Null
    Assert-CommandResult ((Read-Auto).state -eq 'paused') 'manual route edit still pauses'
    Invoke-TestCommand auto resume | Out-Null
    Wait-AutoState multichannel | Out-Null
    Invoke-TestCommand load 3 | Out-Null
    Assert-CommandResult ((Read-Auto).state -eq 'off') 'manual preset disables automation'
    Assert-RejectedCommand auto resume
    Assert-CommandResult ((Invoke-TestCommand status).preset -eq 3) 'native signal cannot override manual selection'
    Invoke-TestCommand auto on | Out-Null
    Wait-AutoState multichannel | Out-Null
    Assert-CommandResult ((Invoke-TestCommand status).preset -eq 2) 'resume native'
    $afterPreset=Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Preset-*.xml')
    Assert-CommandResult (($presetFiles.Hash -join ',') -eq ($afterPreset.Hash -join ',')) 'presets preserved'
    Invoke-TestCommand auto sub | Out-Null
    Set-TestSignal 3
    Wait-AutoState stereo | Out-Null
    Assert-RejectedCommand load 8
    Assert-CommandResult ((Read-Auto).route -eq 'upmix') 'invalid recall preserves bass'
    $manual=Invoke-TestCommand load '游戏'
    Assert-CommandResult ($manual.preset -eq 3 -and $manual.autoMix.state -eq 'off' -and $manual.autoMix.route -eq 'hold') 'manual named load disengages bass'
    Invoke-TestCommand stop | Out-Null
    Assert-CommandResult ((Read-Auto).state -eq 'off') 'manual takeover persisted'
    $matrixHash=(Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Current.xml')).Hash
    Invoke-TestCommand auto save '低音 测试' | Out-Null
    $profile=Join-Path $env:MATRIX_TEST_DIR 'AutoProfiles\mix-低音 测试.json'
    $saved=Get-Content -Raw -LiteralPath $profile
    Assert-CommandResult ($saved -notmatch 'threshold') 'new profile omits threshold'
    [IO.File]::WriteAllText($profile,$saved.Insert(1,'"threshold":-55,'))
    Assert-CommandResult ((Invoke-TestCommand auto list).data[0] -eq '低音 测试') 'independent template list'
    Assert-CommandResult ((Read-Auto).state -eq 'off') 'save does not enable'
    Assert-RejectedCommand auto save '../bad'
    Assert-RejectedCommand auto load '空'
    Invoke-TestCommand auto sub --hz 75 | Out-Null
    Assert-CommandResult ((Invoke-TestCommand auto load '低音 测试').autoMix.settings.hz -eq 120) 'restore independent bass profile'
    Assert-CommandResult ((Get-FileHash (Join-Path $env:MATRIX_TEST_DIR 'Current.xml')).Hash -eq $matrixHash) 'no matrix saved in template'
    Invoke-TestCommand auto on | Out-Null
    Assert-CommandResult ((Invoke-TestCommand load 3).autoMix.state -eq 'off') 'same slot and offline manual recall'
    Invoke-TestCommand auto sub | Out-Null

    Assert-CommandResult (-not (Invoke-TestCommand stop).running) 'stop'
    $other = Invoke-TestCommand start --offline
    Assert-CommandResult ($other.running -and !$other.connected) 'offline startup'
    Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'restart restore'
    Assert-CommandResult ((Read-Auto).state -eq 'offline') 'auto persisted, offline'
    Write-Output 'Auto tests OK: silence, stereo, native lock, unlock, pause, sub, presets, persistence'
}finally{
    Invoke-TestCommand stop | Out-Null
    if($null -ne $hostApp -and !$hostApp.HasExited){
        if (-not $hostApp.CloseMainWindow() -or -not $hostApp.WaitForExit(2000)){$hostApp.Kill();$hostApp.WaitForExit()}
    }
}
Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'persistent on exit'
Write-Output 'CLI tests OK: independent start/stop, native OUT test device, GUI sync and exit, offline, GUI/IPC, UTF-8 names, slot load/save, batch validation, undo, import/export, concurrent calls, restart'
