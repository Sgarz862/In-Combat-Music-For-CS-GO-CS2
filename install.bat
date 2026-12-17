@echo off
rem Combat Music: install. Writes the game cfg and makes the watcher start with Windows.
setlocal
set "CM_DIR=%~dp0"
if not exist "%~dp0CombatMusic.exe" (
  echo CombatMusic.exe not found next to this file.
  pause
  exit /b 1
)
if exist "%~dp0..\csgo\cfg\" goto found
if exist "%~dp0..\game\csgo\cfg\" goto found
echo The combat_music folder must be inside the game folder:
echo   CS:GO: ...\Counter-Strike Global Offensive\combat_music  (next to csgo.exe)
echo   CS2:   ...\Counter-Strike Global Offensive\combat_music  (next to the game folder)
echo Move it there and run install.bat again. Nothing was changed.
pause
exit /b 1

:found
echo [1/3] Writing the game cfg (gamestate_integration_combatmusic.cfg)...
start "" /wait "%~dp0CombatMusic.exe" --init

echo [2/3] Adding the watcher to Windows startup...
powershell -NoProfile -Command "$d=$env:CM_DIR.TrimEnd('\'); $w=Join-Path $d 'CombatMusicWatcher.exe'; $st=[Environment]::GetFolderPath('Startup'); $sh=New-Object -ComObject WScript.Shell; foreach($f in Get-ChildItem -LiteralPath $st -Filter '*.lnk'){ if($sh.CreateShortcut($f.FullName).TargetPath -ieq $w){ Write-Host ('      already there: '+$f.Name); exit 0 } }; $g=Split-Path (Split-Path $d -Parent) -Leaf; $n='Combat Music Watcher ('+$g+').lnk'; $p=Join-Path $st $n; $i=2; while(Test-Path -LiteralPath $p){ $n='Combat Music Watcher ('+$g+' '+$i+').lnk'; $p=Join-Path $st $n; $i++ }; $l=$sh.CreateShortcut($p); $l.TargetPath=$w; $l.WorkingDirectory=$d; $l.Save(); Write-Host ('      added: '+$n)"

echo [3/3] Starting the watcher...
start "" "%~dp0CombatMusicWatcher.exe"

echo.
echo Done. Put your music into music\combat and music\ambient, then start the game
echo (restart it if it is already open). The music-note icon appears in the tray.
pause
