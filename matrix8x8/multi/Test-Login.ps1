$ErrorActionPreference='Stop'
$env:MATRIX_TEST_DIR = Join-Path (Resolve-Path obj) ('login-'+[Guid]::NewGuid().ToString('N'))
New-Item -Path $env:MATRIX_TEST_DIR -ItemType Directory | Out-Null
$state=Join-Path $env:MATRIX_TEST_DIR 'tray-state.txt'
$close=Join-Path $env:MATRIX_TEST_DIR 'close-view'
$delay=Join-Path $env:MATRIX_TEST_DIR 'not-ready'
function Invoke-LoginTest {
    $reply=& .\obj\TestCLI.exe @args | ConvertFrom-Json
    if(!$reply.ok){throw "$args failed $($reply.error)"}
    $reply
}
function Wait-ViewState([string]$target) {
    for($i=0;$i -lt 70;$i++){
        if((Test-Path $state) -and (Get-Content $state -Raw -ErrorAction SilentlyContinue) -eq $target){return}
        Start-Sleep -Milliseconds 100
    }
    throw "Expected view state $target"
}
function Close-LoginView {
    Set-Content $close 'exit'
    if(!$view.WaitForExit(5000) -or $view.ExitCode -ne 0){throw 'Could not exit test view'}
    Remove-Item -LiteralPath $close,$state
}
try{
    foreach($mode in 'window','core','off','tray'){
        $data=(Invoke-LoginTest startup $mode).data
        if($data.mode -ne $mode -or (Invoke-LoginTest startup status).data.mode -ne $mode){throw 'Failed mode round-trip'}
        if($mode -ne 'off' -and !$data.commandLine.EndsWith("--login $mode")){throw 'Bad command'}
    }
    Set-Content $delay 'simulate Voicemeeter starting slowly'
    $view=Start-Process .\obj\TestDesk.exe -ArgumentList '--login','tray' -PassThru -WindowStyle Hidden
    Wait-ViewState tray
    $s=Invoke-LoginTest status
    if(!$s.waitingForAudio -or $s.connected){throw 'Startup must wait for audio'}
    Remove-Item -LiteralPath $delay
    for($i=0;$i -lt 16;$i++){
        $s=Invoke-LoginTest status
        if($s.connected){break}
        Start-Sleep -Milliseconds 300
    }
    if(!$s.connected -or $s.waitingForAudio){throw 'Connection did not recover'}
    $wake=Start-Process .\obj\TestDesk.exe -PassThru -WindowStyle Hidden
    if(!$wake.WaitForExit(3500)){throw 'Duplicate GUI'}
    Wait-ViewState window
    Set-Content (Join-Path $env:MATRIX_TEST_DIR 'hide-view') 'hide'
    Wait-ViewState tray
    Close-LoginView
    if(!(Invoke-LoginTest status).connected){throw 'Exit view stopped core'}
    Invoke-LoginTest stop | Out-Null
    $headless=Start-Process .\obj\TestCore.exe -ArgumentList '--login','core' -PassThru -WindowStyle Hidden
    if(!$headless.WaitForExit(5000) -or $headless.ExitCode -ne 0 -or !(Invoke-LoginTest status).connected -or (Test-Path $state)){throw 'Headless login'}
    Invoke-LoginTest stop | Out-Null
    $view=Start-Process .\obj\TestDesk.exe -ArgumentList '--login','window' -PassThru -WindowStyle Hidden
    Wait-ViewState window
    if(!(Invoke-LoginTest status).connected){throw 'Visible login'}
    Close-LoginView
    Invoke-LoginTest disconnect | Out-Null
    Set-Content $delay 'cancel'
    if(!(Invoke-LoginTest start --login).waitingForAudio){throw 'Expected retry'}
    Invoke-LoginTest disconnect | Out-Null
    Remove-Item -LiteralPath $delay
    Start-Sleep -Milliseconds 3400
    $s=Invoke-LoginTest status
    if($s.connected -or $s.waitingForAudio){throw 'Manual cancel did not stop retries'}
    Write-Output 'Login tests OK: tray-only startup, delayed device, restore, hide, UI exit, core-only, window, cancel'
}finally{
    if($view -and !$view.HasExited){
        Set-Content $close 'exit'
        if(!$view.WaitForExit(3000)){$view.Kill()}
    }
    Invoke-LoginTest stop | Out-Null
}
