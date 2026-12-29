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
    $processes = foreach ($n in 1..6) {
        Start-Process -FilePath $cli -ArgumentList 'set','A2',$n,'1',($n*10) -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $env:MATRIX_TEST_DIR "result-$n.txt")
    }
    foreach($proc in $processes){
        if(-not $proc.WaitForExit(10000) -or $proc.ExitCode -ne 0){throw 'parallel commands failed'}
    }
    foreach($n in 1..6){
        Assert-CommandResult ((Invoke-TestCommand get A2 $n 1).data[0].percent -eq ($n*10)) 'serialized updates'
    }
}finally{
    if($null -ne $hostApp -and !$hostApp.HasExited){
        if (-not $hostApp.CloseMainWindow() -or -not $hostApp.WaitForExit(2000)){$hostApp.Kill();$hostApp.WaitForExit()}
    }
}
Assert-CommandResult ((Invoke-TestCommand get A3 5 1).data[0].percent -eq 20) 'persistent on exit'
Write-Output 'CLI tests OK: offline, GUI/IPC, UTF-8 names, slot load/save, batch validation, undo, import/export, concurrent calls, restart'
