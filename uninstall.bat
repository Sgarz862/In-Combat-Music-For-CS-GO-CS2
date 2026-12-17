@echo off
rem Combat Music: uninstall. Stops this copy, removes it from Windows startup and removes the game cfg.
rem Only things that belong to THIS combat_music folder are touched.
setlocal
set "CM_DIR=%~dp0"
powershell -NoProfile -Command "$d=$env:CM_DIR.TrimEnd('\'); Get-Process CombatMusic,CombatMusicWatcher -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($d+'\',[StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { Stop-Process -Id $_.Id -Force; Write-Host ('stopped: '+$_.ProcessName) }; $w=Join-Path $d 'CombatMusicWatcher.exe'; $st=[Environment]::GetFolderPath('Startup'); $sh=New-Object -ComObject WScript.Shell; Get-ChildItem -LiteralPath $st -Filter '*.lnk' | Where-Object { $sh.CreateShortcut($_.FullName).TargetPath -ieq $w } | ForEach-Object { Remove-Item -LiteralPath $_.FullName; Write-Host ('removed from startup: '+$_.Name) }; $g=Split-Path $d -Parent; foreach($c in (Join-Path $g 'csgo\cfg\gamestate_integration_combatmusic.cfg'),(Join-Path $g 'game\csgo\cfg\gamestate_integration_combatmusic.cfg')){ if(Test-Path -LiteralPath $c){ Remove-Item -LiteralPath $c; Write-Host ('removed: '+$c) } }"
echo.
echo Done. Now you can delete the combat_music folder.
pause
