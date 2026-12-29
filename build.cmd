@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
if not exist obj mkdir obj
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set "CPP=cl /nologo /O2 /MT /EHsc /std:c++17 /source-charset:.1252 /W3"
%CPP% /LD matrix8x8\multi\Engine.cpp /Foobj\Engine.obj /Febin\MatrixAudio.dll /link /IMPLIB:obj\MatrixAudio.lib || exit /b 1
%CPP% /DMATRIX_TEST matrix8x8\multi\Engine.cpp /Foobj\Test.obj /Feobj\Test.exe || exit /b 1
obj\Test.exe || exit /b 1
copy /y LICENSE bin\LICENSE.txt >nul
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "CS=/nologo /optimize+ /platform:x64 /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll"
set "BASE=matrix8x8\multi\Cli.cs matrix8x8\multi\Patch.cs matrix8x8\multi\Core.cs matrix8x8\multi\Commands.cs matrix8x8\multi\AutoMix.cs matrix8x8\multi\Login.cs"
set "UI=/r:System.Windows.Forms.dll /r:System.Drawing.dll matrix8x8\multi\Desk.cs matrix8x8\multi\AutoView.cs matrix8x8\multi\Tray.cs"
"%CSC%" %CS% /target:winexe /main:Desk /out:bin\Matrix8x8Plus.exe %BASE% %UI% || exit /b 1
"%CSC%" %CS% /target:exe /main:Cli /out:bin\MatrixCLI.exe %BASE% || exit /b 1
"%CSC%" %CS% /target:winexe /main:Core /out:bin\MatrixCore.exe %BASE% || exit /b 1
start "" /wait bin\Matrix8x8Plus.exe --test
if errorlevel 1 (type obj\test.log & exit /b 1)
type obj\test.log
copy /y MatrixMulti.md bin\Readme.md >nul
copy /y NOTICE.md bin\NOTICE.md >nul
"%CSC%" %CS% /define:CLI_TEST /target:winexe /main:Desk /out:obj\TestDesk.exe %BASE% %UI% || exit /b 1
"%CSC%" %CS% /define:CLI_TEST /target:exe /main:Cli /out:obj\TestCLI.exe %BASE% || exit /b 1
"%CSC%" %CS% /define:CLI_TEST /target:winexe /main:Core /out:obj\TestCore.exe %BASE% || exit /b 1
%CPP% /LD matrix8x8\multi\TestRemote.cpp /Foobj\TestRemote.obj /Feobj\MatrixTestRemote.dll || exit /b 1
%CPP% /LD /DMATRIX_TEST_DRIVER matrix8x8\multi\Engine.cpp /Foobj\TestEngine.obj /Feobj\MatrixAudio.dll || exit /b 1
pwsh -NoProfile -File matrix8x8\multi\Test-Cli.ps1 || exit /b 1
pwsh -NoProfile -File matrix8x8\multi\Test-Login.ps1 || exit /b 1
