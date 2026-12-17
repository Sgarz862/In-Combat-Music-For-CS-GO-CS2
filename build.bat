@echo off
rem Builds CombatMusic.exe with the .NET Framework 4 compiler that ships with Windows.
rem Audio goes through Windows.Media.Playback (Media Foundation), so Windows Media Player is not needed.
setlocal
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
if not exist "%FW%\csc.exe" (
  echo .NET Framework 4 compiler ^(csc.exe^) not found.
  pause
  exit /b 1
)

set REFS=/r:%FW%\WPF\WindowsBase.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:%FW%\System.Runtime.WindowsRuntime.dll /r:%FW%\System.Runtime.dll /r:%FW%\System.Runtime.InteropServices.WindowsRuntime.dll
for %%f in (%WINDIR%\System32\WinMetadata\*.winmd) do call set REFS=%%REFS%% /r:%%f

rem winexe = no console window; the program lives in the system tray.
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%~dp0CombatMusic.exe" %REFS% "%~dp0src\*.cs"
if errorlevel 1 (
  echo.
  echo BUILD FAILED
  pause
  exit /b 1
)
echo Built: %~dp0CombatMusic.exe
