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
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /target:winexe /out:bin\MatrixMulti.exe /r:System.Windows.Forms.dll /r:System.Xml.Linq.dll /r:System.Drawing.dll matrix8x8\multi\*.cs || exit /b 1
start "" /wait bin\MatrixMulti.exe --test
if errorlevel 1 (type obj\test.log & exit /b 1)
type obj\test.log
copy /y MatrixMulti.md bin\Readme.md >nul
