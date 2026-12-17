@echo off
rem Builds CombatMusicWatcher.exe (starts CombatMusic.exe together with CS:GO).
setlocal
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:"%~dp0..\CombatMusicWatcher.exe" "%~dp0CombatMusicWatcher.cs"
if errorlevel 1 (echo BUILD FAILED & pause & exit /b 1)
echo Built: %~dp0..\CombatMusicWatcher.exe
