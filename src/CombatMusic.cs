// CombatMusic.cs
// Combat music for CS:GO in the spirit of SWAT 4 / Ready or Not.
//
// How it works:
//   * CS:GO itself sends its state through the built-in Game State Integration
//     (file csgo\cfg\gamestate_integration_combatmusic.cfg) to http://127.0.0.1:<port>/.
//   * From that data the program detects a fight (you shoot, you take a hit,
//     you get a kill, you are flashed or on fire) and smoothly fades combat music
//     in, then fades it back out after the fight. Between fights it is silent
//     (rare quiet ambient music between fights: ambient_music = true in config.ini).
//   * Nothing is injected into the game process and its memory is not read,
//     so it works on any server.
//   * No window: the program lives as a tray icon, starts with Windows and
//     wakes up by itself when the game launches.
//
// Command-line flags:
//   --console    window with the log and keyboard controls (for debugging)
//   --autostart  quiet start without the greeting (how Windows launches it)
//   --init       only create config.ini, folders and the game cfg, then exit
//   --headless   no tray, no autostart, no windows (for tests)
//   <path>       a different config.ini
//
// Build: build.bat (needs only .NET Framework 4.x, present on Windows 10/11).

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace CombatMusic
{
    // ===================================================================== Log
    // Writes to combat_music.log (and to the console if there is one) from a
    // separate thread, so output never stalls the music.
    static class Log
    {
        static readonly BlockingCollection<string> queue = new BlockingCollection<string>();
        static Thread writer;
        static StreamWriter file;
        public static volatile bool Debug;

        public static void Start(string logPath)
        {
            if (logPath != null)
            {
                try
                {
                    var fs = new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    file = new StreamWriter(fs, new UTF8Encoding(false));
                    file.AutoFlush = true;
                }
                catch (Exception)
                {
                    file = null;
                }
            }
            writer = new Thread(() =>
            {
                foreach (string line in queue.GetConsumingEnumerable())
                {
                    try { Console.WriteLine(line); } catch (Exception) { }
                    try { if (file != null) file.WriteLine(line); } catch (Exception) { }
                }
            });
            writer.IsBackground = true;
            writer.Start();
        }

        public static void Stop()
        {
            try { queue.CompleteAdding(); } catch (Exception) { }
            if (writer != null) writer.Join(2000);
            if (file != null)
            {
                try { file.Dispose(); } catch (Exception) { }
            }
        }

        public static void Line(string text)
        {
            try { queue.Add(text); } catch (InvalidOperationException) { }
        }

        public static void Info(string format, params object[] args)
        {
            string msg = (args == null || args.Length == 0)
                ? format
                : string.Format(CultureInfo.InvariantCulture, format, args);
            Line(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + msg);
        }

        public static void Dbg(string format, params object[] args)
        {
            if (Debug) Info("[debug] " + format, args);
        }
    }

    // ===================================================================== JSON helpers
    static class J
    {
        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
            return null;
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
                return Convert.ToString(v, CultureInfo.InvariantCulture);
            return null;
        }

        public static int Int(Dictionary<string, object> d, string key, int def)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch (Exception) { return def; }
        }
    }

    // ===================================================================== Settings
    class Config
    {
        public string FilePath;

        public double Volume = 70, CombatVolume = 100, CalmVolume = 55;
        public bool Autostart = true;
        public bool QuitWithGame = false;
        public bool CalmMusic = false, CalmInFreezetime = true, PlayInWarmup = false;   // combat music only by default
        public bool StopOnDeath = true, SpectatorMusic = false, MuteWhenUnfocused = true;

        public double CombatThreshold = 3, CombatWindow = 5, QuietAfter = 6, CombatResume = 30;
        public bool LoopInCombat = true;
        public double PointsShot = 1, PointsDamage = 3, PointsKill = 3, PointsFlashed = 2, PointsBurning = 2;

        public double CombatFadeIn = 2.0, CombatFadeOut = 10.0, TrackFade = 1.5, LoopCrossfade = 4.0, CalmFadeIn = 3.0, CalmFadeOut = 1.0, QuickFade = 2.5;

        public int Port = 3360;
        public string Token = "houndstrike-combat-music";
        public string MusicDir = "music";
        public string GameCfgDir = "";
        public string ProcessName = "csgo,cs2";     // comma-separated: CS:GO (csgo) and CS2 (cs2)
        public string[] ProcessNames = { "csgo", "cs2" };
        public bool CheckProcess = true;
        public bool Debug = false;
        public double RareChance = 0.001;
        public double RarePause = 3;
        public double CalmChance = 0.2;          // chance per round that a calm track plays
        public double CalmToCombatFade = 0.05;   // sec: calm -> combat switch when a fight starts during calm music
        public double CalmLengthMin = 25, CalmLengthMax = 0;    // sec: an ambient track stops at a random moment (max 0 = up to its end)
        public double CalmFullChance = 0.25;                    // chance an ambient track plays all the way through
        public double CalmLowHp = 30;                           // HP below this: one more ambient roll this round (0 = off)
        public double CalmLowHpMultiplier = 3;                  // ...with ambient_chance multiplied by this
        // Music kit: ambient stays silent while the game's own music kit plays.
        public double CalmKitStartGap = 20;                     // sec after the round goes live (start-action music)
        public double CalmKitEndGap = 12;                       // sec before the round / bomb timer runs out (10-second music)
        public double CalmBombTimer = 40;                       // sec, the bomb timer (used if the game sends no timers)
        public double CalmRoundTime = 115;                      // sec, round length (used if the game sends no timers; 0 = unknown)
        public double CalmEdgeFadeMin = 1.5, CalmEdgeFadeMax = 2.0;   // sec: random fade at its start and end

        const string DefaultText = @"; =====================================================================
;  Combat Music for CS:GO: settings
;  After editing, pick ""Restart"" in the tray icon menu.
;  If you change port or token, the program updates the game cfg itself,
;  but the game must then be restarted once.
; =====================================================================

[Volume]
; Music volume 0-100 (easier to change from the tray icon menu)
volume = 70

[Startup]
; Start with Windows: the program waits for the game in the background,
; shown as a music-note icon in the tray
autostart = true
; Close Combat Music when the game closes (handy when the game's launch options
; start it). Off = it stays in the tray, ready for the next game.
quit_with_game = false

[When to play]
; Music during warmup
play_in_warmup = false
; Music fades when you are killed
stop_on_death = true
; Music while spectating a teammate after death (combat is judged by them)
spectator_music = false
; Mute the music while the game window is not active (alt-tab)
mute_when_unfocused = true

[Combat]
; A fight starts when combat_threshold points are gathered within combat_window seconds
combat_threshold = 3
combat_window = 5
; If there are no shots or hits for this many seconds, the music slowly starts
; to fade. A new shot or hit brings it back up.
quiet_after = 6
; If a new fight starts within this many seconds of the previous one ending,
; the same track continues. Otherwise the next one starts.
combat_resume = 30
; If a fight lasts all the way to the end of a track, loop that same track
; instead of switching to another location mid-fight. A new location is only
; picked when a new fight starts. Off = play through other locations' tracks.
loop_in_combat = true
; Seamless loop: how many seconds the end of the track crossfades into its own
; start, so you cannot tell it restarts. 0 = plain restart (built-in gapless).
loop_crossfade = 4
; Points per event
points_shot = 1
points_damage = 3
points_kill = 3
points_flashed = 2
points_burning = 2

[Ambient music]
; Quiet music between fights (tracks in music\ambient). It plays rarely: once in a
; while a round gets one ambient track, then silence again.
ambient_music = true
; Ambient music volume, % of the main volume (low = barely audible)
ambient_volume = 15
; Chance per round that an ambient track plays (0.2 = about one round in five)
ambient_chance = 0.2
; A fight starts while ambient music plays: combat music of the SAME location
; (the file name before the bracket, e.g. ""Red Library Offices"") kicks in
; almost instantly, in this many seconds
ambient_to_combat_fade = 0.05
; An ambient track plays from its start and stops at a random moment, with a fade:
; not earlier than ambient_length_min seconds, not later than ambient_length_max
; (0 = anywhere up to the end of the track)
ambient_length_min = 25
ambient_length_max = 0
; Chance that it plays all the way through instead (0.25 = one time in four)
ambient_full_chance = 0.25
; Low HP: when your HP drops below ambient_low_hp, ambient gets one more chance this round:
; ambient_chance x ambient_low_hp_multiplier (0.2 x 3 = 60%). It starts only after combat
; music has faded out completely. ambient_low_hp = 0 turns this off.
ambient_low_hp = 30
ambient_low_hp_multiplier = 3
; Music kit: ambient keeps quiet while the game's music kit plays: during freezetime,
; for ambient_kit_start_gap seconds after the round starts, and in the last
; ambient_kit_end_gap seconds of the round or of the bomb timer.
; If the game does not send its timers, the program counts them itself with
; ambient_bomb_timer and ambient_round_time (115 = 1:55; 0 = do not guess the round end).
ambient_kit_start_gap = 20
ambient_kit_end_gap = 12
ambient_bomb_timer = 40
ambient_round_time = 115
; Fade at the start and at the end of that piece: random, between min and max seconds
ambient_edge_fade_min = 1.5
ambient_edge_fade_max = 2.0

[Smoothness, seconds]
; Fade-in when a fight starts and when a fight resumes
combat_fade_in = 2.0
; Gradual fade-out once things go quiet (starts after quiet_after)
combat_fade_out = 10.0
; Crossover between tracks: the end of a track fades out, the next fades in
track_fade = 1.5
; Quick fade-out: death, end of round, leaving the match
quick_fade = 2.5

[Technical]
; Port the game sends data to (Game State Integration)
port = 3360
token = houndstrike-combat-music
; Music folder (tracks live in its combat subfolder)
music_dir = music
; The csgo\cfg folder. Empty = find it automatically
game_cfg_dir =
; Game process. For both CS:GO and CS2 at once use: csgo,cs2
process_name = csgo,cs2
check_process = true
; Verbose log
debug = false
";

        public static Config Load(string path)
        {
            var c = new Config();
            c.FilePath = path;
            if (!File.Exists(path))
            {
                File.WriteAllText(path, DefaultText.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
                Log.Info("Created settings file: {0}", path);
            }
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    Log.Info("config.ini, line {0}: unrecognized line, skipping", i + 1);
                    continue;
                }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                try
                {
                    if (!c.Set(key, val)) Log.Info("config.ini, line {0}: unknown setting {1}", i + 1, key);
                }
                catch (Exception)
                {
                    Log.Info("config.ini, line {0}: invalid value \"{1}\" for {2}, keeping the default", i + 1, val, key);
                }
            }
            c.Validate();
            return c;
        }

        bool Set(string k, string v)
        {
            // ambient_* is the current name of the old calm_* settings: both work.
            if (k.StartsWith("ambient_")) k = "calm_" + k.Substring(8);
            switch (k)
            {
                case "volume": Volume = Num(v); return true;
                case "combat_volume": CombatVolume = Num(v); return true;
                case "calm_volume": CalmVolume = Num(v); return true;
                case "autostart": Autostart = Bool(v); return true;
                case "quit_with_game": QuitWithGame = Bool(v); return true;
                case "calm_music": CalmMusic = Bool(v); return true;
                case "calm_in_freezetime": CalmInFreezetime = Bool(v); return true;
                case "play_in_warmup": PlayInWarmup = Bool(v); return true;
                case "stop_on_death": StopOnDeath = Bool(v); return true;
                case "spectator_music": SpectatorMusic = Bool(v); return true;
                case "mute_when_unfocused": MuteWhenUnfocused = Bool(v); return true;
                case "combat_threshold": CombatThreshold = Num(v); return true;
                case "combat_window": CombatWindow = Num(v); return true;
                case "quiet_after": QuietAfter = Num(v); return true;
                case "combat_hold": return true;   // old setting, no longer used
                case "combat_resume": CombatResume = Num(v); return true;
                case "loop_in_combat": LoopInCombat = Bool(v); return true;
                case "points_shot": PointsShot = Num(v); return true;
                case "points_damage": PointsDamage = Num(v); return true;
                case "points_kill": PointsKill = Num(v); return true;
                case "points_flashed": PointsFlashed = Num(v); return true;
                case "points_burning": PointsBurning = Num(v); return true;
                case "combat_fade_in": CombatFadeIn = Num(v); return true;
                case "combat_fade_out": CombatFadeOut = Num(v); return true;
                case "track_fade": TrackFade = Num(v); return true;
                case "loop_crossfade": LoopCrossfade = Num(v); return true;
                case "calm_fade_in": CalmFadeIn = Num(v); return true;
                case "calm_fade_out": CalmFadeOut = Num(v); return true;
                case "quick_fade": QuickFade = Num(v); return true;
                case "port": Port = (int)Num(v); return true;
                case "token": Token = v; return true;
                case "music_dir": MusicDir = v; return true;
                case "game_cfg_dir": GameCfgDir = v; return true;
                case "process_name": ProcessName = v; return true;
                case "check_process": CheckProcess = Bool(v); return true;
                case "debug": Debug = Bool(v); return true;
                case "rare_chance": RareChance = Num(v); return true;
                case "rare_pause": RarePause = Num(v); return true;
                case "calm_chance": CalmChance = Num(v); return true;
                case "calm_to_combat_fade": CalmToCombatFade = Num(v); return true;
                case "calm_length_min": CalmLengthMin = Num(v); return true;
                case "calm_length_max": CalmLengthMax = Num(v); return true;
                case "calm_full_chance": CalmFullChance = Num(v); return true;
                case "calm_low_hp": CalmLowHp = Num(v); return true;
                case "calm_low_hp_multiplier": CalmLowHpMultiplier = Num(v); return true;
                case "calm_kit_start_gap": CalmKitStartGap = Num(v); return true;
                case "calm_kit_end_gap": CalmKitEndGap = Num(v); return true;
                case "calm_bomb_timer": CalmBombTimer = Num(v); return true;
                case "calm_round_time": CalmRoundTime = Num(v); return true;
                case "calm_edge_fade_min": CalmEdgeFadeMin = Num(v); return true;
                case "calm_edge_fade_max": CalmEdgeFadeMax = Num(v); return true;
                default: return false;
            }
        }

        static double Num(string v)
        {
            return double.Parse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static bool Bool(string v)
        {
            switch (v.Trim().ToLowerInvariant())
            {
                case "1": case "true": case "yes": case "on": return true;
                case "0": case "false": case "no": case "off": return false;
            }
            throw new FormatException();
        }

        static double Clamp(double v, double lo, double hi)
        {
            return Math.Max(lo, Math.Min(hi, v));
        }

        void Validate()
        {
            Volume = Clamp(Volume, 0, 100);
            CombatVolume = Clamp(CombatVolume, 0, 100);
            CalmVolume = Clamp(CalmVolume, 0, 100);
            CombatThreshold = Math.Max(0.1, CombatThreshold);
            CombatWindow = Math.Max(0.5, CombatWindow);
            QuietAfter = Math.Max(0.5, QuietAfter);
            CombatResume = Math.Max(0, CombatResume);
            CombatFadeIn = Math.Max(0.05, CombatFadeIn);
            CombatFadeOut = Math.Max(0.05, CombatFadeOut);
            CalmFadeIn = Math.Max(0.05, CalmFadeIn);
            CalmFadeOut = Math.Max(0.05, CalmFadeOut);
            QuickFade = Math.Max(0.05, QuickFade);
            TrackFade = Clamp(TrackFade, 0, 10);
            RareChance = Clamp(RareChance, 0, 1);
            RarePause = Clamp(RarePause, 0, 60);
            CalmChance = Clamp(CalmChance, 0, 1);
            CalmToCombatFade = Clamp(CalmToCombatFade, 0.05, 5);
            CalmLengthMin = Clamp(CalmLengthMin, 0, 3600);
            CalmLengthMax = Clamp(CalmLengthMax, 0, 3600);
            if (CalmLengthMax > 0 && CalmLengthMax < CalmLengthMin) CalmLengthMax = CalmLengthMin;
            CalmFullChance = Clamp(CalmFullChance, 0, 1);
            CalmLowHp = Clamp(CalmLowHp, 0, 100);
            CalmLowHpMultiplier = Clamp(CalmLowHpMultiplier, 0, 100);
            CalmKitStartGap = Clamp(CalmKitStartGap, 0, 120);
            CalmKitEndGap = Clamp(CalmKitEndGap, 0, 60);
            CalmBombTimer = Clamp(CalmBombTimer, 0, 120);
            CalmRoundTime = Clamp(CalmRoundTime, 0, 3600);
            CalmEdgeFadeMin = Clamp(CalmEdgeFadeMin, 0.05, 15);
            CalmEdgeFadeMax = Clamp(CalmEdgeFadeMax, CalmEdgeFadeMin, 15);
            LoopCrossfade = Clamp(LoopCrossfade, 0, 15);
            if (Port < 1 || Port > 65535) Port = 3360;
            Token = (Token ?? "").Replace("\"", "").Trim();
            ProcessName = (ProcessName ?? "").Trim();
            var names = new List<string>();
            foreach (string raw in ProcessName.Split(','))
            {
                string n = raw.Trim();
                if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                if (n.Length > 0 && !names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
            }
            if (names.Count == 0) names.Add("csgo");
            ProcessNames = names.ToArray();
            if (string.IsNullOrWhiteSpace(MusicDir)) MusicDir = "music";
        }

        // Write one value back into config.ini without touching the comments.
        public void Save(string key, string value)
        {
            try
            {
                var lines = File.ReadAllLines(FilePath, Encoding.UTF8).ToList();
                var rx = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=", RegexOptions.IgnoreCase);
                int idx = lines.FindIndex(l => rx.IsMatch(l));
                if (idx >= 0) lines[idx] = key + " = " + value;
                else lines.Add(key + " = " + value);
                File.WriteAllLines(FilePath, lines, new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                Log.Info("Could not save {0} to config.ini: {1}", key, ex.Message);
            }
        }
    }

    // ===================================================================== Deck (one music channel)
    // A deck plays its own folder and smoothly moves the volume toward a target.
    // When the volume reaches zero the track is paused.
    class Deck
    {
        public readonly string Label;
        public double ChannelVolume = 1;   // 0..1, from settings
        public double ResumeWindow;        // sec: within this window after a pause we continue the same track
        public double Fader, Target;       // 0..1
        public double TrackFade = 1.5;     // sec: crossfade between two DIFFERENT tracks
        public double LoopCrossfade = 4;   // sec: crossfade of a track into itself at the loop seam
        public bool Loop;                  // loop the current track instead of advancing to the next
        public double RareChance;          // 0..1, chance per fresh fight of the one-off sound (Data.cs)
        public double RarePause = 3;       // sec: quiet after the one-off sound, then this fight's music fades in
        public bool TraceRare;             // tests only (--headless): log when it plays
        const string RareKey = "rare:";    // stands in for a file path; that sound lives in memory
        public bool OneShot;               // play one track, then stop (calm music) and call Ended
        public Action Ended;               // OneShot: the track played to its end
        public HashSet<string> LinkGroups; // prefer tracks of these locations (calm: those that have combat music)
        string preferGroup;                // next fresh start: a track of this location (calm -> combat link)
        // OneShot (calm): play a random piece of the track with its own fade at both ends.
        public double CutMin, CutMax;              // sec; CutMax 0 = the stop point can be anywhere up to the end
        public double FullChance;                  // 0..1: chance the track plays all the way through
        public double EdgeFadeMin = 1.5, EdgeFadeMax = 2.0;
        double cutLength, edgeFade;                // for the current track; cutLength -1 = not decided yet, 0 = whole track
        double cutU;                               // random 0..1: where between min and max it stops
        bool cutFull;                              // this time: the whole track
        bool cutNow;                               // the piece has played out: stop at the end of this tick

        void RollCut()
        {
            cutU = rng.NextDouble();
            cutFull = rng.NextDouble() < FullChance;
            cutLength = -1;   // decided once the track's length is known (UpdateSingle)
            edgeFade = EdgeFadeMin + rng.NextDouble() * (EdgeFadeMax - EdgeFadeMin);
            cutNow = false;
        }

        // Stop point: the whole track, or a random moment between CutMin and the end (or CutMax).
        void ResolveCut(double dur)
        {
            cutLength = 0;
            if (!cutFull && (CutMin > 0 || CutMax > 0))
            {
                double hi = CutMax > 0 ? Math.Min(CutMax, dur) : dur;
                double lo = Math.Min(CutMin, hi);
                double len = lo + cutU * (hi - lo);
                if (len < dur - 0.5) cutLength = len;
            }
            if (cutLength > 0)
                Log.Info("{0}: stops at {1} of {2}", Label, Mmss(cutLength), Mmss(dur));
            else
                Log.Info("{0}: plays the whole track ({1})", Label, Mmss(dur));
        }

        static string Mmss(double s)
        {
            return TimeSpan.FromSeconds(Math.Round(s)).ToString(@"m\:ss");
        }

        // The piece is over (or the track ended): silence until the brain asks again.
        void FinishOneShot()
        {
            ReleaseAll();
            playing = false;
            current = null;
            cutNow = false;
            if (Ended != null) Ended();
        }

        // One playing track. During a loop seam two voices of the same track overlap:
        // the outgoing one fades out while the incoming one (from the start) fades in,
        // so the loop point cannot be heard.
        class Voice
        {
            public MediaPlayer Player;
            public double Env = 1;    // per-voice volume envelope 0..1
            public double Applied = -1;
            public bool Outgoing;     // true while fading out at a loop seam
            public bool SeamStarted;  // its successor has already been spawned
        }

        readonly Dispatcher dispatcher;
        readonly Random rng = new Random();
        readonly List<string> bag = new List<string>();
        readonly HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> files = new List<string>();
        readonly List<Voice> voices = new List<Voice>();   // usually 1, briefly 2 during a loop crossfade
        string current, lastPlayed;
        bool playing, warnedAllFailed, fadeInTrack, currentNoLoop;
        bool holdSilence;   // after the one-off sound: a short pause before this fight's music
        double holdLeft;    // sec left of that pause
        DateTime pausedAt = DateTime.MinValue;
        double rate = 1;

        public Deck(string label, double resumeWindow, Dispatcher dispatcher)
        {
            Label = label;
            ResumeWindow = resumeWindow;
            this.dispatcher = dispatcher;
        }

        public int Count { get { return files.Count; } }
        public bool Playing { get { return playing; } }

        public void SetFiles(List<string> list)
        {
            files = list;
            bag.Clear();
            failed.Clear();
            warnedAllFailed = false;
            if (current != null && !currentNoLoop && !files.Contains(current, StringComparer.OrdinalIgnoreCase))
            {
                ReleaseAll();
                current = null;
                playing = false;
            }
        }

        public void FadeTo(double target, double seconds)
        {
            Target = Math.Max(0, Math.Min(1, target));
            rate = 1.0 / Math.Max(0.05, seconds);
        }

        public void Tick(double dt, double gain)
        {
            if (Fader < Target) Fader = Math.Min(Target, Fader + rate * dt);
            else if (Fader > Target) Fader = Math.Max(Target, Fader - rate * dt);

            // After the one-off sound: a short pause, then this fight's music fades in
            // (no second roll). If the fight ends first (the deck has faded all the way
            // out), the pause just ends and the next fight starts as usual.
            if (holdSilence)
            {
                holdLeft -= dt;
                if (Target <= 0 && Fader <= 0) holdSilence = false;
                else if (holdLeft <= 0 && Target > 0)
                {
                    holdSilence = false;
                    Fader = 0;   // fade in, as at the start of a fight
                    Begin(false);
                }
            }

            if (Target > 0 && !playing && !holdSilence) Begin(true);
            else if (playing && Target <= 0 && Fader <= 0) PauseOut();
            if (!playing) return;

            // Main fader (quadratic: smoother to the ear) scales the whole deck.
            double baseVol = Math.Max(0, Math.Min(1, gain * ChannelVolume * Fader * Fader));

            if (Loop && LoopCrossfade > 0.05 && !currentNoLoop) UpdateLoop();
            else UpdateSingle();

            for (int i = 0; i < voices.Count; i++)
            {
                Voice v = voices[i];
                double vol = Math.Max(0, Math.Min(1, baseVol * v.Env));
                if (Math.Abs(vol - v.Applied) >= 0.0005)
                {
                    try { v.Player.Volume = vol; } catch (Exception) { }
                    v.Applied = vol;
                }
            }
            if (cutNow) FinishOneShot();
        }

        // One voice. For a NON-loop deck we fade its head in and its tail out
        // (TrackFade), so consecutive different tracks cross over.
        void UpdateSingle()
        {
            if (voices.Count == 0) return;
            Voice v = voices[0];
            if (OneShot)
            {
                // Calm: a random piece from the start, faded in and out by edgeFade.
                double p, d;
                if (!PosDur(v, out p, out d) || d <= 0) { v.Env = 0; return; }   // not opened yet
                if (cutLength < 0) ResolveCut(d);
                double end = cutLength > 0 ? Math.Min(d, cutLength) : d;
                double f = Math.Min(edgeFade, end / 3);
                double e = 1;
                if (f > 0 && p < f) e = Math.Min(e, p / f);
                if (f > 0 && end - p < f) e = Math.Min(e, Math.Max(0, (end - p) / f));
                v.Env = e * e;
                if (end < d && p >= end) cutNow = true;   // a shorter piece: cut it here (a full track ends by itself)
                return;
            }
            double env = 1;
            if (!Loop && TrackFade > 0)
            {
                double pos, dur;
                if (PosDur(v, out pos, out dur))
                {
                    if (fadeInTrack && pos < TrackFade) env = Math.Min(env, pos / TrackFade);
                    if (dur > TrackFade * 1.5 && dur - pos < TrackFade) env = Math.Min(env, Math.Max(0, (dur - pos) / TrackFade));
                }
            }
            v.Env = env * env;
        }

        // Loop with a crossfade: near the end of the current voice, start the same
        // track again from the beginning and equal-power crossfade between them, so
        // the seam is inaudible.
        void UpdateLoop()
        {
            Voice primary = null, outgoing = null;
            foreach (Voice v in voices) { if (v.Outgoing) outgoing = v; else primary = v; }
            if (primary == null) return;

            double pos, dur;
            bool known = PosDur(primary, out pos, out dur);
            double cf = (known && dur > 0) ? Math.Min(LoopCrossfade, dur / 3.0) : LoopCrossfade;

            // Begin a seam: spawn the next playthrough, turn the current one into the outgoing.
            if (outgoing == null && !primary.SeamStarted && Target > 0 && known && dur > 0 && cf > 0.05
                && dur - pos <= cf && current != null && !failed.Contains(current))
            {
                primary.SeamStarted = true;
                primary.Outgoing = true;
                outgoing = primary;
                primary = MakeVoice(current);
                try { primary.Player.Play(); } catch (Exception) { }
                Log.Dbg("{0}: loop crossfade", Label);
            }

            if (outgoing != null)
            {
                double op, od;
                double remaining = PosDur(outgoing, out op, out od) ? Math.Max(0, od - op) : 0;
                double denom = cf > 0.05 ? cf : 0.05;
                double u = Math.Max(0, Math.Min(1, (denom - remaining) / denom));   // 0 at seam start -> 1 at its end
                outgoing.Env = Math.Cos(u * Math.PI / 2);
                primary.Env = Math.Sin(u * Math.PI / 2);
            }
            else
            {
                primary.Env = 1;
            }
        }

        static bool PosDur(Voice v, out double pos, out double dur)
        {
            pos = 0; dur = 0;
            try
            {
                MediaPlaybackSession s = v.Player.PlaybackSession;
                pos = s.Position.TotalSeconds;
                dur = s.NaturalDuration.TotalSeconds;
                return true;
            }
            catch (Exception) { return false; }
        }

        public void Skip()
        {
            if (!playing) return;
            ReleaseAll();
            currentNoLoop = false;
            if (!OpenNextVoice()) playing = false;
        }

        // Location of the track playing now ("red library offices"), or null.
        public string CurrentGroup
        {
            get { return playing && current != null && !currentNoLoop ? GroupOf(current) : null; }
        }

        // The next fresh start plays a track of this location, if there is one.
        public void PreferGroup(string group)
        {
            preferGroup = group;
        }

        public bool HasGroup(string group)
        {
            return group != null && files.Any(f => !failed.Contains(f) && SameLocation(GroupOf(f), group));
        }

        // A track's location matches if it is the same, or if the track names several
        // locations ("A-Bomb Nightclub  Old Granite Hotel (Combat 1)" serves both).
        public static bool SameLocation(string trackGroup, string want)
        {
            if (trackGroup == null || want == null) return false;
            return trackGroup == want || (want.Length >= 4 && trackGroup.Contains(want));
        }

        public HashSet<string> Groups()
        {
            return new HashSet<string>(files.Select(f => GroupOf(f)));
        }

        // Pre-opened track for an instant linked start: while ambient of a location plays,
        // the combat track of that location is opened and paused at volume 0, so when a
        // fight starts it sounds at once, with no file loading delay.
        Voice preparedVoice;
        string preparedPath;

        string PickOfLocation(string want)
        {
            var same = files.Where(f => !failed.Contains(f) && SameLocation(GroupOf(f), want)).ToList();
            if (same.Count == 0) return null;
            var notLast = same.Where(f => !string.Equals(f, lastPlayed, StringComparison.OrdinalIgnoreCase)).ToList();
            if (notLast.Count > 0) same = notLast;
            return same[rng.Next(same.Count)];
        }

        public void Prepare(string group)
        {
            if (playing || group == null) return;
            if (preparedVoice != null && SameLocation(GroupOf(preparedPath), group)) return;   // already ready
            DropPrepared();
            string pick = PickOfLocation(group);
            if (pick == null) return;
            Voice v = MakeVoice(pick);
            voices.Remove(v);   // kept aside until the fight starts
            preparedVoice = v;
            preparedPath = pick;
            Log.Dbg("{0}: prepared {1}", Label, Path.GetFileName(pick));
        }

        public void DropPrepared()
        {
            if (preparedVoice == null) return;
            Dispose(preparedVoice);
            preparedVoice = null;
            preparedPath = null;
        }

        void Begin(bool mayRare)
        {
            string want = preferGroup;
            preferGroup = null;
            if (want != null && HasGroup(want))
            {
                // Linked start (calm -> combat of the same location): no resume, no one-off sound.
                ReleaseAll();
                currentNoLoop = false;
                string pick;
                Voice lv;
                if (preparedVoice != null && SameLocation(GroupOf(preparedPath), want) && !failed.Contains(preparedPath))
                {
                    pick = preparedPath;
                    lv = preparedVoice;
                    voices.Add(lv);
                    preparedVoice = null;
                    preparedPath = null;
                }
                else
                {
                    DropPrepared();
                    pick = PickOfLocation(want);
                    lv = MakeVoice(pick);
                }
                bag.Remove(pick);
                current = lastPlayed = pick;
                fadeInTrack = false;
                try { lv.Player.Play(); } catch (Exception) { }
                Log.Info("Playing ({0}, linked): {1}", Label, Path.GetFileName(pick));
                playing = true;
                return;
            }
            DropPrepared();

            bool resume = voices.Count > 0 && current != null && (DateTime.Now - pausedAt).TotalSeconds <= ResumeWindow;
            if (resume)
            {
                foreach (Voice v in voices) { try { v.Player.Play(); } catch (Exception) { } }
                playing = true;
                return;
            }
            ReleaseAll();
            // Fresh fight: a tiny chance of the one-off sound instead of this fight's music.
            currentNoLoop = false;
            string next = null;
            if (mayRare && RareChance > 0 && rng.NextDouble() < RareChance && Rare.Ready)
            {
                next = RareKey;
                currentNoLoop = true;   // plays once, never loops
            }
            else
            {
                if (files.Count == 0) return;
                next = PickNext();
            }
            if (next == null)
            {
                if (!warnedAllFailed && files.Count > 0)
                {
                    warnedAllFailed = true;
                    Log.Info("{0}: none of the files could be played.", Label);
                }
                return;
            }
            current = next;
            if (!currentNoLoop) lastPlayed = next;   // keep it out of the normal rotation
            fadeInTrack = false;   // fight start: the main fader raises the volume
            if (OneShot) RollCut();
            Voice voice = MakeVoice(next);
            try { voice.Player.Play(); } catch (Exception) { }
            if (OneShot) Log.Info("Playing ({0}): {1}, fade {2:0.0} s", Label, Path.GetFileName(next), edgeFade);
            else if (!currentNoLoop) Log.Info("Playing ({0}): {1}", Label, Path.GetFileName(next));
            else if (TraceRare) Log.Info("{0}: rare", Label);
            playing = true;
        }

        void PauseOut()
        {
            // Collapse to the single loudest voice and pause it, so a resume continues cleanly.
            Voice keep = null;
            foreach (Voice v in voices) if (keep == null || v.Env >= keep.Env) keep = v;
            for (int i = voices.Count - 1; i >= 0; i--)
                if (voices[i] != keep) { Dispose(voices[i]); voices.RemoveAt(i); }
            if (keep != null)
            {
                keep.Outgoing = false;
                keep.SeamStarted = false;
                try { keep.Player.Pause(); } catch (Exception) { }
            }
            playing = false;
            pausedAt = DateTime.Now;
        }

        // Create a voice for a file, wire its events, add it to the list. Volume starts at 0.
        Voice MakeVoice(string path)
        {
            // Windows.Media.Playback goes through Media Foundation and does not need
            // Windows Media Player. Events arrive on other threads, so we marshal them back.
            var p = new MediaPlayer();
            p.CommandManager.IsEnabled = false;   // do not show up in the Windows media panel
            p.AudioCategory = MediaPlayerAudioCategory.GameMedia;
            p.AutoPlay = false;
            p.IsLoopingEnabled = Loop && LoopCrossfade <= 0.05 && !currentNoLoop;   // the one-off sound never loops
            p.Volume = 0;
            var voice = new Voice { Player = p, Env = 0, Applied = 0 };
            p.MediaEnded += (s, e) => dispatcher.BeginInvoke(new Action(() => OnEnded(voice)));
            p.MediaFailed += (s, e) =>
            {
                string why = e.Error + (string.IsNullOrEmpty(e.ErrorMessage) ? "" : ": " + e.ErrorMessage.Trim());
                dispatcher.BeginInvoke(new Action(() => OnFailed(voice, why)));
            };
            try
            {
                p.Source = path == RareKey ? Rare.Open() : MediaSource.CreateFromUri(new Uri(path, UriKind.Absolute));
            }
            catch (Exception ex)
            {
                string why = ex.Message;
                dispatcher.BeginInvoke(new Action(() => OnFailed(voice, why)));
            }
            voices.Add(voice);
            return voice;
        }

        // Advance a NON-loop deck (or recover after a failure) to the next track.
        bool OpenNextVoice()
        {
            string next = PickNext();
            if (next == null)
            {
                current = null;
                if (!warnedAllFailed && files.Count > 0)
                {
                    warnedAllFailed = true;
                    Log.Info("{0}: none of the files could be played.", Label);
                }
                return false;
            }
            current = lastPlayed = next;
            fadeInTrack = true;
            if (OneShot) RollCut();
            Voice v = MakeVoice(next);
            try { v.Player.Play(); } catch (Exception) { }
            Log.Info("Playing ({0}): {1}", Label, Path.GetFileName(next));
            return true;
        }

        void Dispose(Voice v)
        {
            if (v == null) return;
            try { v.Player.Pause(); v.Player.Source = null; v.Player.Dispose(); } catch (Exception) { }
        }

        void ReleaseAll()
        {
            foreach (Voice v in voices) Dispose(v);
            voices.Clear();
        }

        // Random order with no repeats until every track has played.
        // We never put two tracks of the same location back to back: after
        // "Red Library Offices" a different location plays, with any variation.
        string PickNext()
        {
            // Calm deck: prefer tracks whose location also has combat music, so a fight
            // that starts during calm music continues the same location.
            if (LinkGroups != null && LinkGroups.Count > 0)
            {
                // Same as combat music: a shuffled deck, no repeats until every track has
                // played, never the same location twice in a row.
                string lg = lastPlayed != null ? GroupOf(lastPlayed) : null;
                var linked = files.Where(f => !failed.Contains(f) && LinkGroups.Any(g => SameLocation(g, GroupOf(f)))).ToList();
                if (linked.Count > 0)
                {
                    bag.RemoveAll(f => !linked.Contains(f));
                    if (bag.Count == 0) bag.AddRange(linked.OrderBy(f => rng.Next()));
                    int pick = bag.FindIndex(f => GroupOf(f) != lg);
                    if (pick < 0)
                    {
                        // Only the last location is left in the deck: reshuffle a fresh deck.
                        bag.Clear();
                        bag.AddRange(linked.OrderBy(f => rng.Next()));
                        pick = bag.FindIndex(f => GroupOf(f) != lg);
                        if (pick < 0) pick = 0;
                    }
                    string f2 = bag[pick];
                    bag.RemoveAt(pick);
                    return f2;
                }
            }

            for (int pass = 0; pass < 2; pass++)
            {
                if (bag.Count == 0)
                {
                    var usable = files.Where(f => !failed.Contains(f)).ToList();
                    if (usable.Count == 0) return null;
                    bag.AddRange(usable.OrderBy(f => rng.Next()));
                }
                string lastGroup = lastPlayed != null ? GroupOf(lastPlayed) : null;

                // First look for a track of a different location than the last one.
                int pick = -1;
                for (int i = 0; i < bag.Count; i++)
                {
                    if (failed.Contains(bag[i])) continue;
                    if (lastGroup == null || GroupOf(bag[i]) != lastGroup) { pick = i; break; }
                }
                // Only tracks of the same location are left (there is just one):
                // take any, trying not to repeat the exact same file.
                if (pick < 0)
                {
                    for (int i = 0; i < bag.Count; i++)
                    {
                        if (failed.Contains(bag[i])) continue;
                        if (pick < 0) pick = i;
                        if (!string.Equals(bag[i], lastPlayed, StringComparison.OrdinalIgnoreCase)) { pick = i; break; }
                    }
                }

                if (pick >= 0)
                {
                    string f = bag[pick];
                    bag.RemoveAt(pick);
                    return f;
                }
                bag.Clear();   // only failed files left: refill on the next pass
            }
            return null;
        }

        // Location = the file name up to the "(" bracket: "Red Library Offices (Combat 1)" -> "red library offices".
        // A plain file without a bracket has its whole name as the location, so
        // different songs count as different locations and happily play in a row.
        static string GroupOf(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            int paren = name.IndexOf('(');
            string g = paren > 0 ? name.Substring(0, paren) : name;
            return g.Trim().ToLowerInvariant();
        }

        void OnEnded(Voice v)
        {
            if (!voices.Contains(v)) return;
            voices.Remove(v);
            Dispose(v);
            if (!playing) return;
            if (currentNoLoop)
            {
                // The one-off sound just finished: a short pause, then this fight's music (see Tick).
                currentNoLoop = false;
                current = null;
                playing = false;
                holdSilence = true;
                holdLeft = RarePause;
                if (TraceRare) Log.Info("{0}: rare ended", Label);
                return;
            }
            if (Loop)
            {
                // A loop seam normally spawned the successor already; only act if nothing is left.
                if (voices.Count == 0)
                {
                    if (Target > 0 && current != null && !failed.Contains(current))
                    {
                        Voice nv = MakeVoice(current);
                        try { nv.Player.Play(); } catch (Exception) { }
                    }
                    else playing = false;
                }
                return;
            }
            if (OneShot)
            {
                // Calm music: one track, then silence until the brain asks again.
                FinishOneShot();
                return;
            }
            // Non-loop deck: move on to the next track.
            if (Target > 0 && OpenNextVoice()) return;
            playing = false;
            current = null;
        }

        void OnFailed(Voice v, string why)
        {
            if (v == preparedVoice)
            {
                failed.Add(preparedPath);
                Log.Info("{0}: could not open {1} ({2}). Try mp3 or wav.", Label, Path.GetFileName(preparedPath), why);
                DropPrepared();
                return;
            }
            if (voices.Contains(v)) { voices.Remove(v); Dispose(v); }
            if (currentNoLoop)
            {
                // The one-off sound failed: quietly carry on with normal music.
                currentNoLoop = false;
                current = null;
                if (TraceRare) Log.Info("{0}: rare failed ({1})", Label, why);
            }
            else if (current != null)
            {
                failed.Add(current);
                Log.Info("{0}: could not play {1} ({2}). Try mp3 or wav.", Label, Path.GetFileName(current), why);
            }
            if (!playing) return;
            if (voices.Count == 0)
            {
                current = null;
                if (Target > 0 && OpenNextVoice()) return;
                playing = false;
            }
        }

        public string Status()
        {
            Voice primary = null;
            foreach (Voice v in voices) if (!v.Outgoing) primary = v;
            string pos = "";
            if (primary != null)
            {
                try { pos = " " + primary.Player.PlaybackSession.Position.ToString(@"m\:ss"); } catch (Exception) { }
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.00}->{2:0} v{3} {4}{5}",
                Label, Fader, Target, voices.Count, playing && current != null && !currentNoLoop ? Path.GetFileName(current) : "-", pos);
        }
    }

    // ===================================================================== Combat logic
    enum GameStatus { NoGame = 0, Waiting = 1, Ready = 2, Combat = 3 }

    class Brain
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        readonly Config cfg;
        readonly Deck calm, combat;

        // What the game sent
        bool connected, tokenWarned;
        DateTime lastPayload;
        string providerId, playerId, mapName, mapPhase, roundPhase;
        int health = -1, roundKills = -1, flashed, burning;
        Dictionary<string, int> ammo = new Dictionary<string, int>();

        // Game process and window focus
        bool processRunning, hintShown, focused, gameEverRan;
        HashSet<int> gamePids = new HashSet<int>();
        DateTime processSeenAt, lastProcessCheck, lastFocusCheck, lastDebug;
        DateTime lastTick = DateTime.Now;
        double focusGain = 1;

        // Combat
        readonly List<KeyValuePair<DateTime, double>> points = new List<KeyValuePair<DateTime, double>>();
        bool inCombat, quietFading;
        DateTime lastCombatEvent;

        // Calm music: rolled once per round (calm_chance); one track, then silence.
        readonly Random rng = new Random();
        bool calmThisRound, prevCombatOn, instantCombat;
        bool lowHpRolled;   // the low-HP ambient roll already happened this round

        public bool TestCombat, TestCalm, Muted;
        public bool TestLink;                    // test: calm music, then combat after 5 s (same location)
        DateTime testLinkAt;
        public Action<string, string> Notify;   // balloon notification: title, text
        public Action QuitRequested;             // ask the program to exit (quit_with_game)

        public Brain(Config cfg, Deck calm, Deck combat)
        {
            this.cfg = cfg;
            this.calm = calm;
            this.combat = combat;
            calm.Ended = delegate
            {
                if (!TestCalm) { calmThisRound = false; Log.Info("Ambient track ended, silence until a later round."); }
            };
        }

        // Turn all tests off.
        public void StopTests()
        {
            TestCombat = TestCalm = TestLink = false;
        }

        // Test: calm music now, combat of the same location in 5 seconds.
        public void StartLinkTest()
        {
            StopTests();
            TestLink = true;
            TestCalm = true;
            testLinkAt = DateTime.Now.AddSeconds(5);
            Log.Info("Test: ambient music, combat in 5 seconds.");
        }

        // ---------------------------------------------------------- music kit cues
        // The game's music kit plays at round start (freezetime + the first seconds of
        // the round), in the last 10 seconds of the round or of the bomb timer, at round
        // end and when you die. Ambient keeps quiet at those moments.
        DateTime liveSince = DateTime.MaxValue, bombPlantedAt = DateTime.MaxValue;
        string cdPhase;                 // phase_countdowns, if the game sends it
        DateTime cdEndsAt = DateTime.MinValue, lastCdAt = DateTime.MinValue;
        bool cdSeen;
        string lastKitCue;

        void TrackKitTimers(Dictionary<string, object> root, Dictionary<string, object> round, string newRoundPhase)
        {
            DateTime now = DateTime.Now;
            if (newRoundPhase == "live" && roundPhase != "live") liveSince = now;
            else if (newRoundPhase != "live" && newRoundPhase != null) liveSince = DateTime.MaxValue;

            string bomb = J.Str(round, "bomb");
            if (bomb == "planted") { if (bombPlantedAt == DateTime.MaxValue) bombPlantedAt = now; }
            else bombPlantedAt = DateTime.MaxValue;

            var pc = J.Obj(root, "phase_countdowns");
            string endsIn = J.Str(pc, "phase_ends_in");
            double sec;
            if (pc != null && endsIn != null
                && double.TryParse(endsIn, NumberStyles.Float, CultureInfo.InvariantCulture, out sec))
            {
                if (!cdSeen) { cdSeen = true; Log.Info("The game sends round timers: ambient follows them exactly."); }
                cdPhase = J.Str(pc, "phase");
                cdEndsAt = now.AddSeconds(sec);
                lastCdAt = now;
            }
        }

        // null = no music kit cue now, otherwise what is playing.
        string KitCue(DateTime now)
        {
            if (roundPhase == "freezetime") return "round start";
            if (roundPhase != "live") return null;   // round over / unknown: handled elsewhere
            if (cfg.CalmKitStartGap > 0 && liveSince != DateTime.MaxValue
                && (now - liveSince).TotalSeconds < cfg.CalmKitStartGap) return "round start";
            if (cfg.CalmKitEndGap > 0)
            {
                if ((now - lastCdAt).TotalSeconds < 10 && (cdPhase == "live" || cdPhase == "bomb"))
                {
                    if ((cdEndsAt - now).TotalSeconds <= cfg.CalmKitEndGap)
                        return cdPhase == "bomb" ? "bomb about to explode" : "last seconds of the round";
                }
                else
                {
                    // No timers from the game: count ourselves.
                    if (bombPlantedAt != DateTime.MaxValue && cfg.CalmBombTimer > 0
                        && (now - bombPlantedAt).TotalSeconds >= cfg.CalmBombTimer - cfg.CalmKitEndGap)
                        return "bomb about to explode";
                    if (bombPlantedAt == DateTime.MaxValue && cfg.CalmRoundTime > 0 && liveSince != DateTime.MaxValue
                        && (now - liveSince).TotalSeconds >= cfg.CalmRoundTime - cfg.CalmKitEndGap)
                        return "last seconds of the round";
                }
            }
            return null;
        }

        void RollCalm(string why)
        {
            calmThisRound = cfg.CalmMusic && calm.Count > 0 && rng.NextDouble() < cfg.CalmChance;
            if (calmThisRound) Log.Info("Ambient music this round ({0}).", why);
        }

        public GameStatus Status
        {
            get
            {
                if (TestCombat || inCombat) return GameStatus.Combat;
                if (connected) return GameStatus.Ready;
                if (processRunning) return GameStatus.Waiting;
                return GameStatus.NoGame;
            }
        }

        // ---------------------------------------------------------- data from the game
        public void OnPayload(Dictionary<string, object> root)
        {
            if (!string.IsNullOrEmpty(cfg.Token) && J.Str(J.Obj(root, "auth"), "token") != cfg.Token)
            {
                if (!tokenWarned)
                {
                    tokenWarned = true;
                    Log.Info("Got data with a different token, ignoring it. Restart the game so it re-reads the cfg.");
                }
                return;
            }

            lastPayload = DateTime.Now;
            if (!connected)
            {
                connected = true;
                Log.Info("Game connected, data is coming in.");
                if (combat.Count == 0 && Notify != null)
                    Notify("Combat Music", "The game connected, but there is no music. Put tracks into the music\\combat folder.");
            }

            var provider = J.Obj(root, "provider");
            var map = J.Obj(root, "map");
            var round = J.Obj(root, "round");
            var player = J.Obj(root, "player");
            var state = J.Obj(player, "state");

            string newProvider = J.Str(provider, "steamid");
            string newPlayer = J.Str(player, "steamid");
            string newMap = J.Str(map, "name");
            string newMapPhase = J.Str(map, "phase");
            string newRoundPhase = J.Str(round, "phase");
            // No state block = player unknown; block present but no health = treat as alive.
            int newHealth = state == null ? -1 : J.Int(state, "health", 100);
            int newKills = J.Int(state, "round_kills", -1);
            int newFlashed = J.Int(state, "flashed", 0);
            int newBurning = J.Int(state, "burning", 0);
            TrackKitTimers(root, round, newRoundPhase);

            bool samePlayer = newPlayer != null && newPlayer == playerId;
            bool own = newProvider == null || newPlayer == null || newProvider == newPlayer;

            if (newMap != mapName)
            {
                if (newMap != null) Log.Info("Map: {0} ({1})", newMap, J.Str(map, "mode") ?? "?");
                else Log.Info("You left the match.");
            }
            if (newMap != null && newMapPhase != null && newMapPhase != mapPhase) Log.Info("Match: {0}", PhaseName(newMapPhase));
            if (newRoundPhase == "freezetime" && roundPhase != "freezetime")
            {
                Log.Info("----- new round -----");
                lowHpRolled = false;
                RollCalm("new round");
            }
            else if (newMap != null && mapName == null)
            {
                RollCalm("joined a match");
            }
            if (samePlayer && own && health > 0 && newHealth == 0) Log.Info("You died.");

            int shots = TrackAmmo(J.Obj(player, "weapons"), samePlayer);

            bool countable = newMap != null && samePlayer && (own || cfg.SpectatorMusic)
                             && IsLive(newRoundPhase, newMap) && PhaseAllowed(newMapPhase) && health > 0;
            if (countable)
            {
                if (newHealth >= 0 && newHealth < health)
                    AddPoints(cfg.PointsDamage, "you took a hit (-" + (health - newHealth) + " HP)");
                if (roundKills >= 0 && newKills > roundKills)
                    AddPoints(cfg.PointsKill * (newKills - roundKills), "kill");
                if (newFlashed > 0 && flashed == 0)
                    AddPoints(cfg.PointsFlashed, "flashed");
                if (newBurning > 0 && burning == 0)
                    AddPoints(cfg.PointsBurning, "on fire");
                if (shots > 0)
                    AddPoints(cfg.PointsShot * shots, shots == 1 ? "shot" : "shots x" + shots);
            }

            providerId = newProvider;
            playerId = newPlayer;
            mapName = newMap;
            mapPhase = newMapPhase;
            roundPhase = newRoundPhase;
            health = newHealth;
            roundKills = newKills;
            flashed = newFlashed;
            burning = newBurning;
            Evaluate();
        }

        // Shots are counted from the drop in the active weapon's magazine.
        int TrackAmmo(Dictionary<string, object> weapons, bool samePlayer)
        {
            var next = new Dictionary<string, int>();
            int shots = 0;
            if (weapons != null)
            {
                foreach (var kv in weapons)
                {
                    var w = kv.Value as Dictionary<string, object>;
                    if (w == null) continue;
                    int clip = J.Int(w, "ammo_clip", -1);
                    if (clip < 0) continue;
                    string key = kv.Key + "|" + J.Str(w, "name");
                    string wstate = J.Str(w, "state");
                    int prev;
                    if (samePlayer && ammo.TryGetValue(key, out prev) && clip < prev && (wstate == null || wstate == "active"))
                    {
                        int d = prev - clip;
                        if (d <= 8) shots += d;   // a big jump = picked up another weapon, not shooting
                    }
                    next[key] = clip;
                }
            }
            ammo = next;
            return shots;
        }

        void AddPoints(double value, string reason)
        {
            DateTime now = DateTime.Now;
            points.Add(new KeyValuePair<DateTime, double>(now, value));
            double sum = CurrentPoints(now);
            Log.Dbg("event: {0} (+{1}, {2} of {3} within {4}s)", reason, value, sum, cfg.CombatThreshold, cfg.CombatWindow);
            if (inCombat)
            {
                lastCombatEvent = now;
                if (quietFading)
                {
                    quietFading = false;
                    Log.Info(">>> fighting again ({0}), music returns", reason);
                }
                return;
            }
            if (sum >= cfg.CombatThreshold)
            {
                inCombat = true;
                quietFading = false;
                lastCombatEvent = now;
                Log.Info(">>> COMBAT! ({0})", reason);
            }
        }

        double CurrentPoints(DateTime now)
        {
            points.RemoveAll(p => (now - p.Key).TotalSeconds > cfg.CombatWindow);
            return points.Sum(p => p.Value);
        }

        // ---------------------------------------------------------- on a timer
        public void Tick()
        {
            DateTime now = DateTime.Now;
            double dt = (now - lastTick).TotalSeconds;
            lastTick = now;
            if (dt < 0 || dt > 0.5) dt = 0.05;

            // While there is no game, check less often: the program uses almost no resources.
            if ((now - lastProcessCheck).TotalSeconds >= (processRunning ? 1.0 : 2.0))
            {
                lastProcessCheck = now;
                CheckProcess(now);
            }
            if (!processRunning)
            {
                focused = false;
            }
            else if ((now - lastFocusCheck).TotalSeconds >= 0.2)
            {
                lastFocusCheck = now;
                CheckFocus();
            }

            if (connected && (now - lastPayload).TotalSeconds > 30)
            {
                Log.Info("The game stopped sending data.");
                ResetGame();
            }

            // quiet_after seconds without events: the music slowly fades.
            // Faded all the way out: the fight is over.
            if (inCombat)
            {
                if (!quietFading && (now - lastCombatEvent).TotalSeconds > cfg.QuietAfter)
                {
                    quietFading = true;
                    Log.Info("... quiet for {0}s, music fading down", cfg.QuietAfter);
                }
                if (quietFading && combat.Fader <= 0)
                {
                    inCombat = false;
                    quietFading = false;
                    points.Clear();
                    Log.Info("<<< fight died down");
                }
            }

            if (TestLink && TestCalm && now >= testLinkAt)
            {
                TestCalm = false;
                TestCombat = true;
                Log.Info("Test: combat!");
            }

            Evaluate();

            bool audible = TestCombat || TestCalm || !cfg.MuteWhenUnfocused || focused;
            double ft = audible ? 1 : 0;
            double step = dt / 0.4;
            focusGain = focusGain < ft ? Math.Min(ft, focusGain + step) : Math.Max(ft, focusGain - step);
            double gain = Muted ? 0 : cfg.Volume / 100.0 * focusGain;
            calm.Tick(dt, gain);
            combat.Tick(dt, gain);

            if (Log.Debug && (now - lastDebug).TotalSeconds >= 1)
            {
                lastDebug = now;
                Log.Dbg("{0}{1} | combat: {2}, points {3:0.#} | game focused: {4}",
                    cfg.CalmMusic ? calm.Status() + " | " : "", combat.Status(),
                    inCombat ? (quietFading ? "fading" : "yes") : "no",
                    CurrentPoints(now), focused ? "yes" : "no");
            }
        }

        void Evaluate()
        {
            string block = BlockReason();
            bool live = IsLive(roundPhase, mapName);
            if (inCombat && (block != null || !live))
            {
                inCombat = false;
                quietFading = false;
                points.Clear();
                Log.Info("<<< combat interrupted: {0}", block ?? "round over");
            }

            // A fight starts while calm music plays: combat music of the same location
            // comes in almost at once, and calm music leaves just as fast.
            bool combatOn = TestCombat || inCombat;
            if (combatOn && !prevCombatOn)
            {
                string g = calm.CurrentGroup;
                if (calm.Fader > 0.02 && g != null)
                {
                    instantCombat = true;
                    if (!combat.Playing && combat.HasGroup(g)) combat.PreferGroup(g);
                    else if (!combat.HasGroup(g)) Log.Info("No combat track for \"{0}\", taking any.", g);
                }
                calmThisRound = false;   // calm music is rare: not again this round
            }
            if (!combatOn) instantCombat = false;
            prevCombatOn = combatOn;

            // While ambient plays, keep the combat track of its location opened and ready,
            // so a fight that starts now sounds at once.
            if (!combatOn)
            {
                string ag = calm.CurrentGroup;
                if (calm.Playing && ag != null) combat.Prepare(ag);
                else combat.DropPrepared();
            }

            // Low HP (below ambient_low_hp): once per round, one more ambient roll with a
            // multiplied chance. It waits until combat music is completely gone.
            if (cfg.CalmMusic && cfg.CalmLowHp > 0 && !lowHpRolled && !combatOn && block == null && live
                && health > 0 && health < cfg.CalmLowHp && combat.Fader <= 0.01 && calm.Count > 0)
            {
                lowHpRolled = true;
                double chance = Math.Min(1, cfg.CalmChance * cfg.CalmLowHpMultiplier);
                if (!calmThisRound && rng.NextDouble() < chance)
                {
                    calmThisRound = true;
                    Log.Info("Low HP ({0}): ambient music ({1:0}% chance).", health, chance * 100);
                }
                else Log.Dbg("low HP ({0}): ambient roll missed ({1:0}%)", health, chance * 100);
            }

            // Combat music: loud during a fight, slow fade in quiet,
            // quick fade on death, at the end of a round, etc.
            if (TestCombat || (inCombat && !quietFading)) combat.FadeTo(1, instantCombat ? cfg.CalmToCombatFade : cfg.CombatFadeIn);
            else if (inCombat) combat.FadeTo(0, cfg.CombatFadeOut);
            else combat.FadeTo(0, cfg.QuickFade);
            if (instantCombat && combat.Fader >= 1) instantCombat = false;

            // Ambient never talks over combat music: a new ambient track waits until the
            // combat music has faded out completely.
            // ...and never over the game's music kit (round start, last 10 seconds, bomb).
            string kit = TestCalm ? null : KitCue(DateTime.Now);
            if (kit != lastKitCue)
            {
                if (kit != null && cfg.CalmMusic && (calmThisRound || calm.Playing)) Log.Info("Music kit ({0}): ambient waits.", kit);
                lastKitCue = kit;
            }
            bool calmOn = !combatOn && (TestCalm || (cfg.CalmMusic && calmThisRound && block == null && kit == null
                          && (calm.Playing || combat.Fader <= 0.01)
                          && (live || (roundPhase == "freezetime" && cfg.CalmInFreezetime))));
            // A fresh calm track brings its own fade-in (calm_edge_fade); the main fader only
            // smooths a return while a track is still playing.
            if (calmOn) calm.FadeTo(1, calm.Playing ? cfg.CalmFadeIn : 0.05);
            else calm.FadeTo(0, combatOn ? cfg.CalmToCombatFade : kit != null ? cfg.CalmEdgeFadeMax : cfg.QuickFade);
        }

        // null = music is allowed, otherwise the reason why not.
        string BlockReason()
        {
            if (!connected) return "no data from the game";
            if (cfg.CheckProcess && !processRunning) return "game closed";
            if (mapName == null) return "not in a match";
            if (mapPhase == "warmup" && !cfg.PlayInWarmup) return "warmup";
            if (mapPhase == "intermission" || mapPhase == "gameover") return "intermission";
            bool own = providerId == null || playerId == null || providerId == playerId;
            if (!own && !cfg.SpectatorMusic) return "spectating";
            if (cfg.StopOnDeath && health <= 0) return "you are dead";
            return null;
        }

        static bool IsLive(string roundPhase, string map)
        {
            return roundPhase == "live" || (roundPhase == null && map != null);
        }

        bool PhaseAllowed(string phase)
        {
            if (phase == "intermission" || phase == "gameover") return false;
            return phase != "warmup" || cfg.PlayInWarmup;
        }

        static string PhaseName(string p)
        {
            switch (p)
            {
                case "warmup": return "warmup";
                case "live": return "in progress";
                case "intermission": return "intermission";
                case "gameover": return "match over";
                default: return p;
            }
        }

        void ResetGame()
        {
            connected = false;
            providerId = playerId = mapName = mapPhase = roundPhase = null;
            health = roundKills = -1;
            flashed = burning = 0;
            ammo.Clear();
            points.Clear();
            inCombat = false;
            quietFading = false;
        }

        void CheckProcess(DateTime now)
        {
            var pids = new HashSet<int>();
            try
            {
                foreach (string name in cfg.ProcessNames)
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        pids.Add(p.Id);
                        p.Dispose();
                    }
            }
            catch (Exception) { }

            bool running = pids.Count > 0;
            if (running && !processRunning)
            {
                processSeenAt = now;
                hintShown = false;
                gameEverRan = true;
                Log.Info("Game started.");
            }
            else if (!running && processRunning)
            {
                ResetGame();
                if (cfg.QuitWithGame && gameEverRan)
                {
                    Log.Info("Game closed, quitting Combat Music.");
                    processRunning = false;
                    if (QuitRequested != null) QuitRequested();
                    return;
                }
                Log.Info("Game closed, waiting for the next launch.");
            }
            processRunning = running;
            gamePids = pids;

            if (running && !connected && !hintShown && (now - processSeenAt).TotalSeconds > 120)
            {
                hintShown = true;
                Log.Info("Game is running but sends no data. Restart the game: the cfg is read only at startup.");
                if (Notify != null)
                    Notify("Combat Music", "CS:GO is running but sends no data. Restart the game and the music will work.");
            }
        }

        void CheckFocus()
        {
            uint pid = 0;
            try { GetWindowThreadProcessId(GetForegroundWindow(), out pid); } catch (Exception) { }
            focused = pid != 0 && gamePids.Contains((int)pid);
        }
    }

    // ===================================================================== game cfg
    static class GameCfg
    {
        public const string FileName = "gamestate_integration_combatmusic.cfg";

        public static string Build(Config c)
        {
            var sb = new StringBuilder();
            sb.Append("// Generated by CombatMusic.exe (combat music). Delete this file to turn it off.\r\n");
            sb.Append("\"HoundStrike Combat Music\"\r\n{\r\n");
            sb.Append("\t\"uri\"       \"http://127.0.0.1:" + c.Port.ToString(CultureInfo.InvariantCulture) + "/\"\r\n");
            sb.Append("\t\"timeout\"   \"1.0\"\r\n");
            sb.Append("\t\"buffer\"    \"0.0\"\r\n");
            sb.Append("\t\"throttle\"  \"0.1\"\r\n");
            sb.Append("\t\"heartbeat\" \"5.0\"\r\n");
            if (!string.IsNullOrEmpty(c.Token))
                sb.Append("\t\"auth\"\r\n\t{\r\n\t\t\"token\" \"" + c.Token + "\"\r\n\t}\r\n");
            sb.Append("\t\"data\"\r\n\t{\r\n");
            sb.Append("\t\t\"provider\"       \"1\"\r\n");
            sb.Append("\t\t\"map\"            \"1\"\r\n");
            sb.Append("\t\t\"round\"          \"1\"\r\n");
            sb.Append("\t\t\"player_id\"      \"1\"\r\n");
            sb.Append("\t\t\"player_state\"   \"1\"\r\n");
            sb.Append("\t\t\"player_weapons\" \"1\"\r\n");
            sb.Append("\t\t\"phase_countdowns\" \"1\"\r\n");   // round / bomb timers: keeps ambient off the music kit's cues
            sb.Append("\t}\r\n}\r\n");
            return sb.ToString();
        }

        // Search up the tree from the program's folder for the GSI cfg folder.
        // CS:GO keeps it at <install>\csgo\cfg; CS2 at <install>\game\csgo\cfg.
        public static string FindCfgDir(string startDir)
        {
            var dir = new DirectoryInfo(startDir);
            for (int i = 0; i < 6 && dir != null; i++, dir = dir.Parent)
            {
                // CS2 first when its exe is here (a CS2 folder can keep an old, unused csgo\cfg)
                string cs2 = Path.Combine(dir.FullName, "game", "csgo", "cfg");
                bool isCs2 = File.Exists(Path.Combine(dir.FullName, "game", "bin", "win64", "cs2.exe"));
                if (isCs2 && Directory.Exists(cs2)) return cs2;
                string csgo = Path.Combine(dir.FullName, "csgo", "cfg");
                if (Directory.Exists(csgo)) return csgo;
                if (Directory.Exists(cs2)) return cs2;
            }
            return null;
        }

        // true = file written or changed (the game must be restarted).
        public static bool Write(Config c, string file)
        {
            string text = Build(c);
            if (File.Exists(file) && File.ReadAllText(file) == text) return false;
            File.WriteAllText(file, text, Encoding.ASCII);
            return true;
        }
    }

    // ===================================================================== Receiving data from the game
    // A minimal HTTP server bound to 127.0.0.1 only: nothing outside can connect to it.
    class GsiServer
    {
        readonly int port;
        readonly Action<string> onBody;
        TcpListener listener;
        volatile bool stopped;

        public GsiServer(int port, Action<string> onBody)
        {
            this.port = port;
            this.onBody = onBody;
        }

        public void Start()
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.ExclusiveAddressUse = true;
            listener.Start();
            var t = new Thread(AcceptLoop);
            t.IsBackground = true;
            t.Name = "gsi";
            t.Start();
        }

        public void Stop()
        {
            stopped = true;
            try { if (listener != null) listener.Stop(); } catch (Exception) { }
        }

        void AcceptLoop()
        {
            while (!stopped)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { Handle(client); });
                }
                catch (Exception ex)
                {
                    if (stopped) return;
                    Log.Dbg("GSI: {0}", ex.Message);
                    Thread.Sleep(200);
                }
            }
        }

        void Handle(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 5000;
                    NetworkStream s = client.GetStream();

                    string head = ReadHead(s);
                    if (head == null) return;
                    string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    bool isPost = lines[0].StartsWith("POST", StringComparison.OrdinalIgnoreCase);
                    int length = 0;
                    bool expectContinue = false;
                    foreach (string line in lines)
                    {
                        int i = line.IndexOf(':');
                        if (i <= 0) continue;
                        string name = line.Substring(0, i).Trim();
                        string value = line.Substring(i + 1).Trim();
                        if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                            int.TryParse(value, out length);
                        else if (name.Equals("Expect", StringComparison.OrdinalIgnoreCase)
                                 && value.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
                            expectContinue = true;
                    }
                    if (length < 0 || length > 8 * 1024 * 1024) return;
                    if (expectContinue) Send(s, "HTTP/1.1 100 Continue\r\n\r\n", null);

                    byte[] body = ReadExact(s, length);
                    if (body == null) return;
                    // Parse first, respond after: the game will not send the next packet
                    // until we respond, so packet order is preserved.
                    if (isPost && body.Length > 0) onBody(Encoding.UTF8.GetString(body));

                    byte[] text = Encoding.UTF8.GetBytes(isPost ? "" : "CombatMusic is running\n");
                    Send(s, "HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: "
                            + text.Length + "\r\nConnection: close\r\n\r\n", text);
                }
            }
            catch (Exception ex)
            {
                Log.Dbg("GSI connection: {0}", ex.Message);
            }
        }

        static void Send(Stream s, string head, byte[] body)
        {
            byte[] h = Encoding.ASCII.GetBytes(head);
            s.Write(h, 0, h.Length);
            if (body != null && body.Length > 0) s.Write(body, 0, body.Length);
            s.Flush();
        }

        static string ReadHead(Stream s)
        {
            var buf = new List<byte>(512);
            while (buf.Count < 65536)
            {
                int b = s.ReadByte();
                if (b < 0) return null;
                buf.Add((byte)b);
                int n = buf.Count;
                if (n >= 4 && buf[n - 4] == 13 && buf[n - 3] == 10 && buf[n - 2] == 13 && buf[n - 1] == 10)
                    return Encoding.ASCII.GetString(buf.ToArray(), 0, n - 4);
            }
            return null;
        }

        static byte[] ReadExact(Stream s, int length)
        {
            var data = new byte[length];
            int got = 0;
            while (got < length)
            {
                int r = s.Read(data, got, length - got);
                if (r <= 0) return null;
                got += r;
            }
            return data;
        }
    }

    // ===================================================================== Program
    static class Program
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int nStdHandle);
        [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr handle, out uint mode);
        [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr handle, uint mode);
        [DllImport("kernel32.dll")] static extern bool AllocConsole();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "HoundStrike Combat Music";
        static readonly string[] AudioExt = { ".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac", ".ogg" };

        static Config cfg;
        static Deck calm, combat;
        static Brain brain;
        static GsiServer server;
        static Dispatcher dispatcher;
        static DispatcherTimer timer;
        static FileSystemWatcher watcher;
        static string exePath, exeDir, cfgPath, musicDir, logPath;
        static bool customConfig, consoleMode, headless, quietStart, keysEnabled;
        static DateTime rescanAt = DateTime.MaxValue;

        // Tray
        static NotifyIcon tray;
        static Icon[] icons;
        static Icon mutedIcon;
        static ToolStripMenuItem statusItem, volumeItem, muteItem, testItem, calmItem, ambientVolumeItem, testCalmItem, testLinkItem, autostartItem;
        static ContextMenuStrip menuStrip;
        static readonly HashSet<ToolStripItem> menuClosers = new HashSet<ToolStripItem>();
        static bool allowMenuClose;
        static DateTime menuRefreshedAt;
        static GameStatus? shownStatus;
        static bool shownMuted;

        [STAThread]
        static int Main(string[] args)
        {
            bool init = false;
            foreach (string a in args)
            {
                switch (a.ToLowerInvariant())
                {
                    case "--init": init = true; break;
                    case "--console": consoleMode = true; break;
                    case "--autostart": quietStart = true; break;
                    case "--headless": headless = true; break;
                    default: cfgPath = a; break;
                }
            }

            if (consoleMode)
            {
                AllocConsole();
                try { Console.Title = "Combat Music - CS:GO"; } catch (Exception) { }
                DisableQuickEdit();
            }
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (Exception) { }
            try { SetProcessDPIAware(); } catch (Exception) { }
            // Background music helper: run below the game so it never steals CPU from it.
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            Application.EnableVisualStyles();

            exePath = Application.ExecutablePath;
            exeDir = Path.GetDirectoryName(exePath);
            customConfig = cfgPath != null;
            cfgPath = Path.GetFullPath(cfgPath ?? Path.Combine(exeDir, "config.ini"));
            logPath = Path.Combine(Path.GetDirectoryName(cfgPath), "combat_music.log");

            // Only one copy runs: the second one reports that the first is already running.
            Mutex mutex = null;
            if (!headless && !init)
            {
                mutex = new Mutex(false, @"Local\HoundStrikeCombatMusic");
                bool got;
                try { got = mutex.WaitOne(TimeSpan.FromSeconds(3)); }
                catch (AbandonedMutexException) { got = true; }
                if (!got)
                {
                    mutex.Dispose();
                    if (!quietStart)
                        MessageBox.Show("Combat Music is already running: the music-note icon in the tray by the clock.",
                            "Combat Music", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
            }

            Log.Start(init ? null : logPath);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Info("Crash: {0}", e.ExceptionObject);
            int code;
            try
            {
                code = Run(init);
            }
            catch (Exception ex)
            {
                Log.Info("Error: {0}", ex);
                ShowError("Combat Music stopped because of an error:\n" + ex.Message + "\n\nDetails are in combat_music.log.");
                code = 1;
            }

            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
            }
            if (watcher != null) watcher.Dispose();
            if (server != null) server.Stop();
            Log.Stop();
            if (mutex != null)
            {
                try { mutex.ReleaseMutex(); } catch (Exception) { }
                mutex.Dispose();
            }
            return code;
        }

        static int Run(bool init)
        {
            cfg = Config.Load(cfgPath);
            Log.Debug = cfg.Debug;
            string cfgDir = Path.GetDirectoryName(cfgPath);

            musicDir = Resolve(cfgDir, cfg.MusicDir);
            EnsureFolder(Path.Combine(musicDir, "combat"), "PUT_COMBAT_TRACKS_HERE.txt",
                "Put combat tracks here (mp3 or wav work best; wma, m4a and flac usually play too).\r\n" +
                "They play when a firefight starts, in random order.\r\n" +
                "The program picks up new files by itself. This txt file can be deleted.\r\n");
            if (cfg.CalmMusic) EnsureCalmFolder();

            string gsiDir = string.IsNullOrEmpty(cfg.GameCfgDir) ? GameCfg.FindCfgDir(exeDir) : Resolve(cfgDir, cfg.GameCfgDir);
            string gsiFile = null;
            bool gsiChanged = false;
            if (gsiDir != null && Directory.Exists(gsiDir))
            {
                gsiFile = Path.Combine(gsiDir, GameCfg.FileName);
                gsiChanged = GameCfg.Write(cfg, gsiFile);
            }

            if (init)
            {
                Log.Info("Settings: {0}", cfgPath);
                Log.Info("Music:    {0}", musicDir);
                if (gsiFile != null) Log.Info("Game cfg: {0}{1}", gsiFile, gsiChanged ? " (written)" : " (already in place)");
                else Log.Info("The csgo\\cfg folder was not found! Set game_cfg_dir in config.ini.");
                return 0;
            }

            Log.Line("============================================================");
            Log.Line("  Combat Music for CS:GO: combat music like in SWAT 4");
            Log.Line("============================================================");
            Log.Info("Program:   {0}", exePath);
            Log.Info("Settings:  {0}", cfgPath);
            Log.Info("Music:     {0}", musicDir);
            if (gsiFile != null)
                Log.Info("Game cfg:  {0}{1}", gsiFile, gsiChanged ? "  (written: if the game is open, restart it)" : "");
            else
                Log.Info("!! Could not find the csgo\\cfg folder. Set game_cfg_dir in config.ini.");
            Log.Info("Port:      {0}", cfg.Port);
            Log.Info("Volume:    {0}", cfg.Volume);

            dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.UnhandledException += (s, e) =>
            {
                Log.Info("Error: {0}", e.Exception);
                e.Handled = true;
            };
            calm = new Deck("ambient", 0, dispatcher);   // every calm moment starts a fresh track
            calm.OneShot = true;                         // one track, then silence (calm music is rare)
            calm.CutMin = cfg.CalmLengthMin;
            calm.CutMax = cfg.CalmLengthMax;
            calm.FullChance = cfg.CalmFullChance;
            calm.EdgeFadeMin = cfg.CalmEdgeFadeMin;
            calm.EdgeFadeMax = cfg.CalmEdgeFadeMax;
            combat = new Deck("combat", cfg.CombatResume, dispatcher);
            calm.ChannelVolume = cfg.CalmVolume / 100.0;
            combat.ChannelVolume = cfg.CombatVolume / 100.0;
            calm.TrackFade = cfg.TrackFade;
            combat.TrackFade = cfg.TrackFade;
            combat.Loop = cfg.LoopInCombat;   // calm music still advances through its tracks
            combat.LoopCrossfade = cfg.LoopCrossfade;
            combat.RareChance = cfg.RareChance;
            combat.RarePause = cfg.RarePause;
            combat.TraceRare = headless;
            ScanMusic();
            brain = new Brain(cfg, calm, combat);
            brain.QuitRequested = Quit;   // quit_with_game: exit when the game closes

            server = new GsiServer(cfg.Port, body => OnBody(body, cfgDir));
            try
            {
                server.Start();
            }
            catch (SocketException)
            {
                server = null;
                Log.Info("Port {0} is already taken by another program.", cfg.Port);
                ShowError("Port " + cfg.Port + " is taken by another program.\n" +
                          "Change port in config.ini (the game cfg updates itself) and start Combat Music again.");
                return 1;
            }

            if (!headless)
            {
                ApplyAutostart();
                CreateTray();
                brain.Notify = (title, text) => tray.ShowBalloonTip(10000, title, text, ToolTipIcon.Info);
                bool gameRunning = false;
                foreach (string name in cfg.ProcessNames)
                {
                    Process[] running = Process.GetProcessesByName(name);
                    if (running.Length > 0) gameRunning = true;
                    foreach (Process p in running) p.Dispose();
                }
                if (gsiChanged && gameRunning)
                    brain.Notify("Combat Music", "Restart CS:GO once: the game will pick up the new cfg and the music will work.");
                else if (!quietStart)
                    brain.Notify("Combat Music is running",
                        "Music-note icon in the tray by the clock (it may hide under the ^ arrow). " +
                        "The music will start by itself when a fight begins in the game.");
            }
            WatchMusic();

            if (consoleMode)
            {
                Log.Line("");
                Log.Line("Keys:  + / -  volume      M  mute      N  next track");
                Log.Line("       T  test music without the game" + (cfg.CalmMusic ? "   C  test ambient   L  ambient -> combat in 5 s" : ""));
                Log.Line("       R  rescan music  D  verbose log  Q  quit");
                Log.Line("");
            }
            Log.Info("Waiting for the game...");

            keysEnabled = consoleMode && !Console.IsInputRedirected;
            timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
            timer.Interval = TimeSpan.FromMilliseconds(50);
            timer.Tick += delegate { OnTick(); };
            timer.Start();
            Dispatcher.Run();

            Log.Info("Exit.");
            return 0;
        }

        static void OnTick()
        {
            brain.Tick();
            if (keysEnabled) HandleKeys();
            if (DateTime.Now >= rescanAt)
            {
                rescanAt = DateTime.MaxValue;
                ScanMusic();
            }
            UpdateTray();
            // The menu stays open between clicks: keep its check marks and status current.
            if (menuStrip != null && menuStrip.Visible && (DateTime.Now - menuRefreshedAt).TotalSeconds >= 0.5)
            {
                menuRefreshedAt = DateTime.Now;
                RefreshMenu();
            }

            // While there is no game and nothing is playing, the timer ticks less often.
            bool active = brain.Status != GameStatus.NoGame || combat.Fader > 0 || calm.Fader > 0;
            TimeSpan want = TimeSpan.FromMilliseconds(active ? 50 : 250);
            if (timer.Interval != want) timer.Interval = want;
        }

        static void OnBody(string body, string cfgDir)
        {
            Dictionary<string, object> root;
            try
            {
                var js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                root = js.DeserializeObject(body) as Dictionary<string, object>;
            }
            catch (Exception ex)
            {
                Log.Dbg("GSI: could not parse JSON: {0}", ex.Message);
                return;
            }
            if (root == null) return;
            if (Log.Debug)
            {
                try { File.WriteAllText(Path.Combine(cfgDir, "gsi_last.json"), body, new UTF8Encoding(false)); }
                catch (Exception) { }
            }
            dispatcher.BeginInvoke(new Action(delegate { brain.OnPayload(root); }));
        }

        // ---------------------------------------------------------- actions
        // Volume from the tray menu applies at once. While a slider moves it is only
        // marked "to save"; it is written to config.ini once the menu closes.
        static bool volumeDirty, ambientVolumeDirty;

        static void SetVolume(double v) { SetVolume(v, true); }
        static void SetVolume(double v, bool save)
        {
            cfg.Volume = Math.Max(0, Math.Min(100, v));
            if (save) SaveVolumes(true, false); else volumeDirty = true;
        }

        static void SetAmbientVolume(double v) { SetAmbientVolume(v, true); }
        static void SetAmbientVolume(double v, bool save)
        {
            cfg.CalmVolume = Math.Max(0, Math.Min(100, v));
            calm.ChannelVolume = cfg.CalmVolume / 100.0;
            if (save) SaveVolumes(false, true); else ambientVolumeDirty = true;
        }

        static void SaveVolumes(bool main, bool ambient)
        {
            if (main || volumeDirty)
            {
                volumeDirty = false;
                Log.Info("Volume: {0}", cfg.Volume);
                cfg.Save("volume", cfg.Volume.ToString(CultureInfo.InvariantCulture));
            }
            if (ambient || ambientVolumeDirty)
            {
                ambientVolumeDirty = false;
                Log.Info("Ambient volume: {0}", cfg.CalmVolume);
                cfg.Save("ambient_volume", cfg.CalmVolume.ToString(CultureInfo.InvariantCulture));
            }
        }

        // A volume panel inside a menu: a box to type the exact % on top and a slider
        // below. Both change the volume at once.
        class VolumePanel
        {
            public NumericUpDown Box;
            public TrackBar Slider;
            Func<double> get;
            Action<double> set;
            bool syncing;

            public ToolStripControlHost Build(string caption, Func<double> getter, Action<double> setter)
            {
                get = getter;
                set = setter;
                var panel = new Panel { Width = 230, Height = 82, BackColor = SystemColors.Menu };
                var label = new Label { Text = caption, AutoSize = true, Left = 8, Top = 11 };
                Box = new NumericUpDown { Minimum = 0, Maximum = 100, Increment = 1, Width = 60, Left = 160, Top = 7, TextAlign = HorizontalAlignment.Right };
                Slider = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 1, LargeChange = 5, Left = 2, Top = 36, Width = 226, Height = 40 };
                panel.Controls.Add(label);
                panel.Controls.Add(Box);
                panel.Controls.Add(Slider);
                Box.ValueChanged += delegate { if (!syncing) Apply((double)Box.Value); };
                Box.KeyUp += delegate
                {
                    // Typed digits count at once, without leaving the box.
                    decimal d;
                    if (decimal.TryParse(Box.Text, out d) && d >= 0 && d <= 100 && d != Box.Value) Box.Value = d;
                };
                Slider.ValueChanged += delegate { if (!syncing) Apply(Slider.Value); };
                var host = new ToolStripControlHost(panel);
                host.AutoSize = false;
                host.Size = panel.Size;
                host.Margin = new Padding(0);
                return host;
            }

            void Apply(double v)
            {
                set(v);
                Refresh(false);
            }

            // Show the current value (skips a control the user is typing into).
            public void Refresh(bool all)
            {
                int v = (int)Math.Round(Math.Max(0, Math.Min(100, get())));
                syncing = true;
                if (Slider.Value != v) Slider.Value = v;
                if ((all || !Box.Focused) && Box.Value != v) Box.Value = v;
                syncing = false;
            }
        }

        static VolumePanel volumePanel, ambientVolumePanel;

        static void ToggleMute()
        {
            brain.Muted = !brain.Muted;
            Log.Info(brain.Muted ? "Sound muted." : "Sound on.");
        }

        static void ToggleTest()
        {
            bool on = !brain.TestCombat || brain.TestLink;
            brain.StopTests();
            brain.TestCombat = on;
            Log.Info(brain.TestCombat ? "Music test: on." : "Music test: off.");
            if (brain.TestCombat && combat.Count == 0 && brain.Notify != null)
                brain.Notify("Combat Music", "There are no tracks in the music\\combat folder yet.");
        }

        static bool NoCalmTracks()
        {
            if (cfg.CalmMusic && calm.Count > 0) return false;
            if (brain.Notify != null)
                brain.Notify("Combat Music", cfg.CalmMusic
                    ? "There are no ambient tracks in the music\\ambient folder yet."
                    : "Ambient music is off: turn on \"Ambient music\" in this menu.");
            return true;
        }

        static void ToggleCalmTest()
        {
            bool on = !brain.TestCalm || brain.TestLink;
            brain.StopTests();
            if (on && NoCalmTracks()) return;
            brain.TestCalm = on;
            Log.Info(on ? "Ambient music test: on." : "Ambient music test: off.");
        }

        // Calm music on/off from the tray menu (saved to config.ini as calm_music).
        static void ToggleCalmMusic()
        {
            cfg.CalmMusic = !cfg.CalmMusic;
            cfg.Save("ambient_music", cfg.CalmMusic ? "true" : "false");
            if (cfg.CalmMusic) EnsureCalmFolder();
            else if (brain.TestCalm || brain.TestLink) brain.StopTests();
            ScanMusic();
            Log.Info(cfg.CalmMusic ? "Ambient music: on." : "Ambient music: off.");
        }

        static void ToggleLinkTest()
        {
            if (brain.TestLink) { brain.StopTests(); Log.Info("Ambient -> combat test: off."); return; }
            if (NoCalmTracks()) return;
            brain.StartLinkTest();
        }

        static void NextTrack()
        {
            combat.Skip();
            calm.Skip();
        }

        static void OpenMusicFolder()
        {
            try
            {
                Process p = Process.Start("explorer.exe", "\"" + Path.Combine(musicDir, "combat") + "\"");
                if (p != null) p.Dispose();
            }
            catch (Exception ex) { Log.Info("Could not open the folder: {0}", ex.Message); }
        }

        static void OpenInNotepad(string path)
        {
            try
            {
                Process p = Process.Start("notepad.exe", "\"" + path + "\"");
                if (p != null) p.Dispose();
            }
            catch (Exception ex) { Log.Info("Could not open {0}: {1}", path, ex.Message); }
        }

        static void Restart()
        {
            try
            {
                string args = (customConfig ? "\"" + cfgPath + "\" " : "") + "--autostart" + (consoleMode ? " --console" : "");
                var psi = new ProcessStartInfo(exePath, args);
                psi.WorkingDirectory = exeDir;
                psi.UseShellExecute = false;
                Process p = Process.Start(psi);
                if (p != null) p.Dispose();
            }
            catch (Exception ex)
            {
                Log.Info("Could not restart: {0}", ex.Message);
                return;
            }
            Quit();
        }

        static void Quit()
        {
            SaveVolumes(false, false);
            if (timer != null) timer.Stop();
            if (tray != null) tray.Visible = false;
            dispatcher.InvokeShutdown();
        }

        // ---------------------------------------------------------- autostart (HKCU\...\Run)
        static string AutostartCommand()
        {
            return "\"" + exePath + "\" " + (customConfig ? "\"" + cfgPath + "\" " : "") + "--autostart";
        }

        static bool IsAutostartRegistered()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string v = k == null ? null : k.GetValue(RunValue) as string;
                    return v != null && v.IndexOf(exePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on)
                    {
                        string cmd = AutostartCommand();
                        if (!string.Equals(k.GetValue(RunValue) as string, cmd)) k.SetValue(RunValue, cmd);
                    }
                    else if (k.GetValue(RunValue) != null)
                    {
                        k.DeleteValue(RunValue, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Info("Could not change autostart: {0}", ex.Message);
            }
        }

        static void ApplyAutostart()
        {
            if (cfg.Autostart)
            {
                SetAutostart(true);
                Log.Info("Start with Windows: on.");
            }
            else if (IsAutostartRegistered())
            {
                SetAutostart(false);
                Log.Info("Start with Windows: off.");
            }
        }

        static void ToggleAutostart()
        {
            bool on = !IsAutostartRegistered();
            SetAutostart(on);
            cfg.Autostart = on;
            cfg.Save("autostart", on ? "true" : "false");
            Log.Info(on ? "Start with Windows turned on." : "Start with Windows turned off.");
        }

        // ---------------------------------------------------------- tray
        static void CreateTray()
        {
            icons = new Icon[4];
            icons[(int)GameStatus.NoGame] = MakeIcon(Color.FromArgb(120, 120, 120));
            icons[(int)GameStatus.Waiting] = MakeIcon(Color.FromArgb(214, 140, 20));
            icons[(int)GameStatus.Ready] = MakeIcon(Color.FromArgb(40, 120, 205));
            icons[(int)GameStatus.Combat] = MakeIcon(Color.FromArgb(205, 40, 40));
            mutedIcon = MakeIcon(Color.FromArgb(55, 55, 55));

            // The menu stays open after a click (volume, tests, switches), so several
            // things can be changed in a row. It closes on a click outside it, on Esc,
            // and after the items that open something or end the program.
            var menu = new ContextMenuStrip();
            menuStrip = menu;
            statusItem = new ToolStripMenuItem("Combat Music");
            statusItem.Enabled = false;
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());

            volumeItem = new ToolStripMenuItem("Volume");
            volumePanel = new VolumePanel();
            volumeItem.DropDownItems.Add(volumePanel.Build("Volume, %:", () => cfg.Volume, v => SetVolume(v, false)));
            volumeItem.DropDownOpening += delegate { volumePanel.Refresh(true); };
            menu.Items.Add(volumeItem);
            muteItem = MenuAction("Mute", delegate { ToggleMute(); }, false);
            menu.Items.Add(muteItem);
            testItem = MenuAction("Test music", delegate { ToggleTest(); }, false);
            menu.Items.Add(testItem);
            calmItem = MenuAction("Ambient music", delegate { ToggleCalmMusic(); }, false);
            menu.Items.Add(calmItem);
            ambientVolumeItem = new ToolStripMenuItem("Ambient volume");
            ambientVolumePanel = new VolumePanel();
            ambientVolumeItem.DropDownItems.Add(ambientVolumePanel.Build("Ambient, % of volume:", () => cfg.CalmVolume, v => SetAmbientVolume(v, false)));
            ambientVolumeItem.DropDownOpening += delegate { ambientVolumePanel.Refresh(true); };
            menu.Items.Add(ambientVolumeItem);
            testCalmItem = MenuAction("Test ambient music", delegate { ToggleCalmTest(); }, false);
            menu.Items.Add(testCalmItem);
            testLinkItem = MenuAction("Test ambient -> combat in 5 s", delegate { ToggleLinkTest(); }, false);
            menu.Items.Add(testLinkItem);
            menu.Items.Add(MenuAction("Next track", delegate { NextTrack(); }, false));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Open music folder", delegate { OpenMusicFolder(); }, true));
            menu.Items.Add(MenuAction("Settings (config.ini)", delegate { OpenInNotepad(cfgPath); }, true));
            menu.Items.Add(MenuAction("Log", delegate { OpenInNotepad(logPath); }, true));
            autostartItem = MenuAction("Start with Windows", delegate { ToggleAutostart(); }, false);
            menu.Items.Add(autostartItem);
            menu.Items.Add(MenuAction("Restart (apply settings)", delegate { Restart(); }, true));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Exit", delegate { Quit(); }, true));
            menu.Opening += delegate { RefreshMenu(); };
            menu.Closed += delegate { SaveVolumes(false, false); };
            KeepOpen(menu);
            KeepOpen(volumeItem.DropDown);
            KeepOpen(ambientVolumeItem.DropDown);

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenMusicFolder(); };
            UpdateTray();
            tray.Visible = true;
        }

        // A menu item. closes = false: the menu stays open after the click and the
        // check marks update at once.
        static ToolStripMenuItem MenuAction(string text, Action act, bool closes)
        {
            var it = new ToolStripMenuItem(text);
            it.Click += delegate
            {
                act();
                if (!closes && tray != null && tray.Visible) RefreshMenu();
            };
            if (closes) menuClosers.Add(it);
            return it;
        }

        // Cancel the automatic close after a click, unless the clicked item is a "closer".
        static void KeepOpen(ToolStripDropDown dd)
        {
            dd.ItemClicked += (s, e) => { allowMenuClose = menuClosers.Contains(e.ClickedItem); };
            dd.Closing += (s, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && !allowMenuClose) e.Cancel = true;
            };
            dd.Closed += delegate { allowMenuClose = false; };
        }

        static void RefreshMenu()
        {
            statusItem.Text = "Combat Music: " + (brain.Muted ? "muted" : StatusText(brain.Status));
            volumeItem.Text = "Volume: " + cfg.Volume.ToString("0", CultureInfo.InvariantCulture) + "%";
            volumePanel.Refresh(false);
            muteItem.Checked = brain.Muted;
            testItem.Checked = brain.TestCombat && !brain.TestLink;
            testCalmItem.Checked = brain.TestCalm && !brain.TestLink;
            testLinkItem.Checked = brain.TestLink;
            calmItem.Checked = cfg.CalmMusic;
            ambientVolumeItem.Text = "Ambient volume: " + cfg.CalmVolume.ToString("0", CultureInfo.InvariantCulture) + "%";
            ambientVolumeItem.Enabled = cfg.CalmMusic;
            ambientVolumePanel.Refresh(false);
            testCalmItem.Enabled = testLinkItem.Enabled = cfg.CalmMusic;
            autostartItem.Checked = IsAutostartRegistered();
        }

        static void UpdateTray()
        {
            if (tray == null) return;
            GameStatus st = brain.Status;
            bool muted = brain.Muted;
            if (shownStatus.HasValue && shownStatus.Value == st && shownMuted == muted) return;
            shownStatus = st;
            shownMuted = muted;
            tray.Icon = muted ? mutedIcon : icons[(int)st];
            string text = "Combat Music: " + (muted ? "muted" : StatusText(st));
            tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        static string StatusText(GameStatus st)
        {
            switch (st)
            {
                case GameStatus.Waiting: return "game running, waiting for data";
                case GameStatus.Ready: return "game connected";
                case GameStatus.Combat: return "combat!";
                default: return "waiting for the game";
            }
        }

        // The icon is drawn on the fly: a colored circle with a music note. Color = state.
        static Icon MakeIcon(Color color)
        {
            int n = Math.Max(16, SystemInformation.SmallIconSize.Width);
            using (var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var fill = new SolidBrush(color))
                using (var font = new Font("Segoe UI Symbol", n * 0.66f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fmt = new StringFormat())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    g.FillEllipse(fill, 0, 0, n - 1, n - 1);
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    g.DrawString("♫", font, Brushes.White, new RectangleF(0, n * 0.04f, n, n), fmt);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        // ---------------------------------------------------------- music on disk
        static void ScanMusic()
        {
            List<string> c = ListAudio(Path.Combine(musicDir, "combat"));
            combat.SetFiles(c);
            Log.Info("Combat tracks: {0}{1}", c.Count, c.Count == 0 ? "   <- put music into music\\combat" : "");
            if (cfg.CalmMusic)
            {
                List<string> k = ListAudio(Path.Combine(musicDir, "ambient"));
                calm.SetFiles(k);
                calm.LinkGroups = combat.Groups();   // prefer calm tracks that have combat music of the same location
                Log.Info("Ambient tracks: {0}{1}", k.Count, k.Count == 0 ? "   (silence between fights)" : "");
            }
            else
            {
                calm.SetFiles(new List<string>());
            }
        }

        // New and removed files are picked up by themselves, 1.5 s after the last change.
        static void WatchMusic()
        {
            try
            {
                watcher = new FileSystemWatcher(musicDir);
                watcher.IncludeSubdirectories = true;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
                FileSystemEventHandler changed = (s, e) => ScheduleRescan();
                watcher.Created += changed;
                watcher.Deleted += changed;
                watcher.Changed += changed;
                watcher.Renamed += (s, e) => ScheduleRescan();
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                Log.Info("Could not watch the music folder: {0}", ex.Message);
            }
        }

        static void ScheduleRescan()
        {
            dispatcher.BeginInvoke(new Action(() => rescanAt = DateTime.Now.AddSeconds(1.5)));
        }

        static List<string> ListAudio(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => AudioExt.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // ---------------------------------------------------------- console (--console)
        static void HandleKeys()
        {
            try
            {
                while (Console.KeyAvailable)
                {
                    ConsoleKeyInfo k = Console.ReadKey(true);
                    switch (k.Key)
                    {
                        case ConsoleKey.OemPlus:
                        case ConsoleKey.Add:
                            SetVolume(cfg.Volume + 5);
                            break;
                        case ConsoleKey.OemMinus:
                        case ConsoleKey.Subtract:
                            SetVolume(cfg.Volume - 5);
                            break;
                        case ConsoleKey.M:
                            ToggleMute();
                            break;
                        case ConsoleKey.T:
                            ToggleTest();
                            break;
                        case ConsoleKey.C:
                            ToggleCalmTest();
                            break;
                        case ConsoleKey.L:
                            ToggleLinkTest();
                            break;
                        case ConsoleKey.N:
                            NextTrack();
                            break;
                        case ConsoleKey.R:
                            ScanMusic();
                            break;
                        case ConsoleKey.D:
                            Log.Debug = !Log.Debug;
                            Log.Info(Log.Debug ? "Verbose log: on." : "Verbose log: off.");
                            break;
                        case ConsoleKey.Q:
                        case ConsoleKey.Escape:
                            Quit();
                            return;
                    }
                }
            }
            catch (InvalidOperationException)
            {
                keysEnabled = false;
            }
        }

        static void DisableQuickEdit()
        {
            // Otherwise clicking the console window "freezes" the program and the music.
            try
            {
                IntPtr h = GetStdHandle(-10);
                uint mode;
                if (GetConsoleMode(h, out mode)) SetConsoleMode(h, (mode & ~0x0040u) | 0x0080u);
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------- odds and ends
        static void ShowError(string text)
        {
            if (consoleMode)
            {
                try
                {
                    Console.WriteLine(text);
                    Console.WriteLine("Press any key to close this window...");
                    Console.ReadKey(true);
                }
                catch (Exception) { }
            }
            else if (!headless)
            {
                MessageBox.Show(text, "Combat Music", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static string Resolve(string baseDir, string p)
        {
            return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(baseDir, p));
        }

        static void EnsureCalmFolder()
        {
            // The folder used to be called "calm": rename an old one so its tracks are kept.
            string oldDir = Path.Combine(musicDir, "calm"), newDir = Path.Combine(musicDir, "ambient");
            if (Directory.Exists(oldDir) && !Directory.Exists(newDir))
            {
                try
                {
                    Directory.Move(oldDir, newDir);
                    string oldNote = Path.Combine(newDir, "PUT_CALM_TRACKS_HERE.txt");
                    if (File.Exists(oldNote)) File.Delete(oldNote);
                }
                catch (Exception ex) { Log.Info("Could not rename music\\calm to music\\ambient: {0}", ex.Message); }
            }
            EnsureFolder(newDir, "PUT_AMBIENT_TRACKS_HERE.txt",
                "Put ambient music here, e.g. \"Red Library Offices (Ambient).mp3\".\r\n" +
                "It plays rarely and quietly while there is no fight. If a fight starts,\r\n" +
                "combat music of the same location (name before the bracket) kicks in.\r\n" +
                "This txt file can be deleted.\r\n");
        }

        static void EnsureFolder(string dir, string noteName, string noteText)
        {
            if (Directory.Exists(dir)) return;
            Directory.CreateDirectory(dir);
            try { File.WriteAllText(Path.Combine(dir, noteName), noteText, new UTF8Encoding(true)); }
            catch (Exception) { }
        }
    }
}
