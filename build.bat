@echo off
setlocal
cd /d "%~dp0"
title CoreTune - Derleme

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [HATA] .NET Framework 4.x derleyicisi bulunamadi.
  pause & exit /b 1
)
set "REFS=/r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll"
set "OPTS=/nologo /target:winexe /codepage:65001 /optimize+ /win32icon:assets\CoreTune.ico /win32manifest:app.manifest"

if not exist "assets\CoreTune.ico" powershell -NoProfile -ExecutionPolicy Bypass -File "tools\make-icon.ps1"
if not exist build mkdir build
if not exist dist mkdir dist

echo [1/2] Uygulama derleniyor...
"%CSC%" %OPTS% %REFS% /out:build\CoreTune.exe /recurse:src\*.cs
if errorlevel 1 goto :fail
copy /y BENIOKU.md build\ >nul

echo [2/2] Kurulum dosyasi derleniyor...
"%CSC%" %OPTS% %REFS% /out:dist\CoreTune_Setup.exe ^
  /resource:build\CoreTune.exe,CoreTune.exe /resource:BENIOKU.md,BENIOKU.md ^
  src\Core\AppInfo.cs src\Core\Theme.cs src\Core\Controls.cs installer\Setup\SetupForm.cs
if errorlevel 1 goto :fail

echo.
echo Tamamlandi:
echo   build\CoreTune.exe          tasinabilir surum
echo   dist\CoreTune_Setup.exe     kurulum dosyasi
if /i not "%1"=="/q" pause
exit /b 0

:fail
echo.
echo [HATA] Derleme basarisiz.
if /i not "%1"=="/q" pause
exit /b 1
