using System;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace InfoDisplay
{
    /// <summary>
    /// The day, death and kill counts kept for each world between sessions.
    ///
    /// The game has no day counter and no kill statistics, so they are this mod's own numbers; they
    /// live in BepInEx/config/InfoDisplay/&lt;world&gt;.txt and never in the save. A world is named by
    /// its seed (saveproperties.seed), which every autosave of the same playthrough shares - so dying
    /// and being reloaded into the autosave does not reset the count - and falls back to the save
    /// slot's name when a save has no seed.
    ///
    /// Writes are debounced: a kill or a new day only marks the state dirty, and one small text file
    /// is written at most every two seconds (a death writes at once, because the game may reload a
    /// save right after it). Nothing here runs on a frame the player does not already spend in the
    /// world, and no state is read or written outside a world load.
    /// </summary>
    internal static class State
    {
        private static string _key;
        private static string _saveName;
        private static int _seed;
        private static bool _dirty;
        private static float _nextWrite;
        private static bool _quitHooked;
        private static bool _warned;
        private static string _dir;

        /// <summary>Bumped whenever a different world is loaded; the HUD watches it to reset its day tracking.</summary>
        internal static int WorldSerial { get; private set; }

        internal static string WorldName
        {
            get { return string.IsNullOrEmpty(_saveName) ? (_key ?? "no world") : _saveName; }
        }

        private static string Dir
        {
            get
            {
                if (_dir == null) _dir = Path.Combine(Paths.ConfigPath, "InfoDisplay");
                return _dir;
            }
        }

        /// <summary>Called four times a second while a world is up.</summary>
        internal static void Tick()
        {
            if (!_quitHooked)
            {
                _quitHooked = true;
                Application.quitting += Flush;
            }
            Resolve();
            if (_dirty && Time.unscaledTime >= _nextWrite) Write();
        }

        internal static void MarkDirty()
        {
            _dirty = true;
        }

        /// <summary>A death: write now instead of waiting for the debounce.</summary>
        internal static void MarkDirtyNow()
        {
            _dirty = true;
            Write();
        }

        internal static void ResetNow()
        {
            _dirty = true;
            Write();
        }

        /// <summary>Writes the state if something changed (game quitting, scene unloading).</summary>
        internal static void Flush()
        {
            if (_dirty) Write();
        }

        /// <summary>
        /// Finds the world's identity and, when it changed, starts that world's counts (from its file
        /// when Remember is on). Returns true when a different world was picked up.
        ///
        /// The seed comes from DataFromMenuScript.seed first: it is set the moment a world begins -
        /// a new game generates it, a player joining a host receives it, a loaded save copies its own
        /// into it (savedatascript.RefreshProperties writes saveproperties.seed from it). Waiting for
        /// the loaded save's seed instead lost everything counted before the first save of a new
        /// world, and never resolved at all for a multiplayer guest, whose save has no seed yet.
        /// The loaded save's seed is still read, and wins when it is non-zero, so the two agree.
        /// </summary>
        private static bool Resolve()
        {
            string name = null;
            int seed = 0;

            var menu = DataFromMenuScript.s;
            if (menu != null)
            {
                seed = menu.seed;
                if (!string.IsNullOrEmpty(menu.savefilename))
                    name = Path.GetFileName(menu.savefilename);
            }

            var data = savedatascript.s;
            if (data != null && data.data != null && data.data.properties != null)
            {
                int loaded = data.data.properties.seed;
                if (loaded != 0) seed = loaded;
            }

            if (seed == 0 && string.IsNullOrEmpty(name)) return false;

            string key = seed != 0
                ? "seed-" + seed.ToString(CultureInfo.InvariantCulture)
                : "save-" + SafeName(name);
            if (key == _key)
            {
                // the slot name appears with the first save of a new world: keep the file's header
                // current without touching the counts
                if (!string.IsNullOrEmpty(name) && name != _saveName)
                {
                    _saveName = name;
                    _dirty = true;
                }
                return false;
            }

            _key = key;
            _saveName = name;
            _seed = seed;
            WorldSerial++;

            Plugin.Day = 1;
            Plugin.Deaths = 0;
            Plugin.MunkasKilled = 0;
            Plugin.RabbitsKilled = 0;
            if (Plugin.Remember.Value) Load();

            _dirty = true;
            _nextWrite = Time.unscaledTime + 2f;
            Plugin.Log.LogInfo("world " + key + (string.IsNullOrEmpty(name) ? "" : " (" + name + ")") +
                ": day " + Plugin.Day + ", " + Plugin.Deaths + " deaths, " + Plugin.MunkasKilled +
                " munkas, " + Plugin.RabbitsKilled + " rabbits");
            return true;
        }

        private static string FilePath(string key)
        {
            return Path.Combine(Dir, key + ".txt");
        }

        private static void Load()
        {
            try
            {
                string path = FilePath(_key);
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int at = line.IndexOf('=');
                    if (at <= 0) continue;
                    string k = line.Substring(0, at).Trim();
                    string v = line.Substring(at + 1).Trim();
                    long n;
                    if (!long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) continue;
                    switch (k)
                    {
                        case "day":
                            Plugin.Day = n < 1L ? 1 : n > int.MaxValue ? int.MaxValue : (int)n;
                            break;
                        case "deaths":
                            Plugin.Deaths = n < 0L ? 0L : n;
                            break;
                        case "munkas":
                            Plugin.MunkasKilled = n < 0L ? 0L : n;
                            break;
                        case "rabbits":
                            Plugin.RabbitsKilled = n < 0L ? 0L : n;
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                Warn("read", e);
            }
        }

        private static void Write()
        {
            _dirty = false;
            _nextWrite = Time.unscaledTime + 2f;
            if (_key == null) return;
            if (!Plugin.Remember.Value) return;

            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder(160);
                sb.Append("# Info Display counters for one world (this mod's own file, not the save).\n");
                sb.Append("# save= the save slot it was made in; seed= the world it belongs to.\n");
                sb.Append("save=").Append(OneLine(_saveName)).Append('\n');
                sb.Append("seed=").Append(_seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("day=").Append(Plugin.Day.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("deaths=").Append(Plugin.Deaths.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("munkas=").Append(Plugin.MunkasKilled.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("rabbits=").Append(Plugin.RabbitsKilled.ToString(CultureInfo.InvariantCulture)).Append('\n');
                File.WriteAllText(FilePath(_key), sb.ToString());
            }
            catch (Exception e)
            {
                Warn("write", e);
            }
        }

        /// <summary>log a file problem once; a broken config folder must not spam the log every two seconds.</summary>
        private static void Warn(string what, Exception e)
        {
            if (_warned) return;
            _warned = true;
            Plugin.Log.LogWarning("could not " + what + " " + Dir + " (" + e.GetType().Name + ": " + e.Message + "); counts stay in memory");
        }

        private static string SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "unknown";
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '-' || c == '_' || c == '.';
                sb.Append(ok ? c : '_');
            }
            string s = sb.ToString();
            return s.Length > 64 ? s.Substring(0, 64) : s;
        }

        private static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
