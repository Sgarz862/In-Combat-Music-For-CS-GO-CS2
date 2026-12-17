// CombatMusicWatcher.cs
// Tiny background helper: waits for CS:GO or CS2 (csgo.exe / cs2.exe from this game folder) to start
// and then launches CombatMusic.exe. CombatMusic closes itself when the game closes
// (quit_with_game = true in config.ini). No window, no tray icon, almost no CPU.
// Started from the Windows Startup folder (shortcuts "Combat Music Watcher ...").
//
// Build: watcher\build_watcher.bat

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

static class CombatMusicWatcher
{
    static string exeDir, gameDir, musicExe;

    static int Main()
    {
        exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        // one watcher per game folder (CS:GO Legacy and HoundStrike can each have their own)
        string id = exeDir.ToLowerInvariant().GetHashCode().ToString("X8");
        bool created;
        using (var mutex = new Mutex(true, @"Local\CombatMusicWatcher_" + id, out created))
        {
            if (!created) return 0;   // already running for this folder

            gameDir = Path.GetDirectoryName(exeDir);                 // ...\csgo legacy
            musicExe = Path.Combine(exeDir, "CombatMusic.exe");

            bool launchedThisSession = false;
            while (true)
            {
                try
                {
                    bool game = GameRunning();
                    if (game && !launchedThisSession)
                    {
                        if (!MusicRunning() && File.Exists(musicExe))
                        {
                            var psi = new ProcessStartInfo(musicExe, "--autostart");
                            psi.WorkingDirectory = exeDir;
                            psi.UseShellExecute = false;
                            Process.Start(psi);
                        }
                        launchedThisSession = true;   // if you exit it from the tray, it stays closed until the next game launch
                    }
                    else if (!game)
                    {
                        launchedThisSession = false;
                    }
                }
                catch { }
                Thread.Sleep(2000);
            }
        }
    }

    // CS:GO: <game>\csgo.exe. CS2: <game>\game\bin\win64\cs2.exe. Both are inside this game folder.
    static readonly string[] GameProcesses = { "csgo", "cs2" };

    static bool GameRunning()
    {
        foreach (string name in GameProcesses)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    string path = p.MainModule.FileName;
                    if (path.StartsWith(gameDir + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { return true; }   // can't read the path: trust the name
                finally { p.Dispose(); }
            }
        }
        return false;
    }

    static bool MusicRunning()
    {
        var list = Process.GetProcessesByName("CombatMusic");
        bool any = list.Length > 0;
        foreach (var p in list) p.Dispose();
        return any;
    }
}
