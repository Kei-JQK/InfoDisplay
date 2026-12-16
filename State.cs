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
        /// <summary>The counts in memory include this world's file (loaded at the world's start, or merged since).</summary>
        private static bool _fromFile;
        /// <summary>A new world with seed 0 (an empty seed field) that no save names yet: its own key for this session.</summary>
        private static string _newKey;

        /// <summary>
        /// The save file this world was loaded from, or null for a new or joined world. The game's own flag for it
        /// (DataFromMenuScript.load) is cleared on the world's first frame, and its savefilename is never cleared:
        /// the hooks on SetLoad and ResetStuff keep the answer for the whole session.
        /// </summary>
        internal static string LoadedSave;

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
            _fromFile = true;   // a reset is what the file should say, also when Remember is turned on later
            _dirty = true;
            Write();
        }

        /// <summary>
        /// Remember turned on in the middle of a world. If the world began with Remember off, the counts in memory
        /// started at zero and only hold this session: add the file's counts to them before anything is written,
        /// instead of writing the session's counts over the world's saved ones.
        /// </summary>
        internal static void RememberChanged()
        {
            if (!Plugin.Remember.Value || _key == null) return;
            if (!_fromFile)
            {
                int day; long deaths, munkas, rabbits;
                if (Read(_key, out day, out deaths, out munkas, out rabbits))
                {
                    Plugin.Day = Math.Max(1, day + Plugin.Day - 1);
                    Plugin.Deaths += deaths;
                    Plugin.MunkasKilled += munkas;
                    Plugin.RabbitsKilled += rabbits;
                    Plugin.Log.LogInfo("Remember on: " + _key + " now day " + Plugin.Day + ", " + Plugin.Deaths + " deaths, " +
                        Plugin.MunkasKilled + " munkas, " + Plugin.RabbitsKilled + " rabbits (its file's counts plus this session's)");
                }
            }
            _fromFile = true;
            _dirty = true;
            Write();
        }

        /// <summary>
        /// The game saved the world (a manual save or an autosave): a seed-0 world has no other name, so the save's
        /// file name is written into the index with this world's key, and loading that save later finds the counts.
        /// </summary>
        internal static void Saved(string saveText)
        {
            if (_key == null || _seed != 0 || string.IsNullOrEmpty(saveText)) return;
            SaveIndex.Set(SaveIndex.FileOf(saveText), _key);
        }

        /// <summary>A world unloaded: a later new seed-0 world is another world.</summary>
        internal static void ForgetNewWorld()
        {
            _newKey = null;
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
                // the game sets savefilename when it loads a save and never clears it: in a new world, or a joined
                // one, it is still the last loaded save's name. Only a loaded world is that save.
                if (LoadedSave != null) name = LoadedSave;
                else if (menu.load && !string.IsNullOrEmpty(menu.savefilename)) name = Path.GetFileName(menu.savefilename);
            }

            var data = savedatascript.s;
            if (data != null && data.data != null && data.data.properties != null)
            {
                int loaded = data.data.properties.seed;
                if (loaded != 0) seed = loaded;
            }

            // seed 0 and no loaded save: only a world started from New Game is a new world here (a joined one
            // with a host on seed 0 has nothing to be named by, as before)
            if (seed == 0 && string.IsNullOrEmpty(name) && (menu == null || !menu.newgame || menu.multi)) return false;

            string key;
            if (seed != 0) key = "seed-" + seed.ToString(CultureInfo.InvariantCulture);
            else if (!string.IsNullOrEmpty(name)) key = SaveIndex.Find(name) ?? "save-" + SafeName(name);
            else
            {
                // a new seed-0 world: nothing names it yet. It gets its own key; its saves are written into the
                // index (SaveIndex) as the game makes them, so loading any of them later finds these counts.
                if (_newKey == null) _newKey = "new-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                key = _newKey;
            }
            if (key == _key)
            {
                // another save of the same world loaded (an autosave, a manual save): keep the file's header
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
            _fromFile = Plugin.Remember.Value;
            if (_fromFile) Load();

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
            int day; long deaths, munkas, rabbits;
            if (!Read(_key, out day, out deaths, out munkas, out rabbits)) return;
            Plugin.Day = day;
            Plugin.Deaths = deaths;
            Plugin.MunkasKilled = munkas;
            Plugin.RabbitsKilled = rabbits;
        }

        /// <summary>A world file's counts; false when it has none (or can't be read).</summary>
        private static bool Read(string key, out int day, out long deaths, out long munkas, out long rabbits)
        {
            day = 1; deaths = 0; munkas = 0; rabbits = 0;
            try
            {
                string path = FilePath(key);
                if (!File.Exists(path)) return false;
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
                            day = n < 1L ? 1 : n > int.MaxValue ? int.MaxValue : (int)n;
                            break;
                        case "deaths":
                            deaths = n < 0L ? 0L : n;
                            break;
                        case "munkas":
                            munkas = n < 0L ? 0L : n;
                            break;
                        case "rabbits":
                            rabbits = n < 0L ? 0L : n;
                            break;
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                Warn("read", e);
                return false;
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

    /// <summary>
    /// Which world (key) each save of a seed-0 world belongs to, in BepInEx/config/InfoDisplay/saves.txt as
    /// "&lt;save file&gt;=&lt;key&gt;". Only seed-0 worlds need it: a seed names a world by itself. The game's three autosaves
    /// rotate (autosave1 -&gt; 2 -&gt; 3) before each autosave; the index follows the same moves.
    /// </summary>
    internal static class SaveIndex
    {
        private static System.Collections.Generic.Dictionary<string, string> _map;

        private static string IndexPath { get { return Path.Combine(Paths.ConfigPath, "InfoDisplay", "saves.txt"); } }

        /// <summary>The file name the game loads a save from (DataFromMenuScript.savefilename's file name).</summary>
        internal static string FileOf(string saveText)
        {
            return Path.GetFileName(pathscript.SaveDataName(saveText));
        }

        internal static string Find(string saveFile)
        {
            string key;
            return Map().TryGetValue(saveFile, out key) ? key : null;
        }

        internal static void Set(string saveFile, string key)
        {
            string old;
            if (Map().TryGetValue(saveFile, out old) && old == key) return;
            _map[saveFile] = key;
            Store();
        }

        /// <summary>Before the game's autosave: the same file moves as newSaveScreenScript.AutoSave makes.</summary>
        internal static void BeforeAutosave()
        {
            var m = Map();
            if (m.Count == 0) return;
            string a1 = FileOf(pathscript.autosaveName1), a2 = FileOf(pathscript.autosaveName2), a3 = FileOf(pathscript.autosaveName3);
            bool e1 = File.Exists(pathscript.SaveDataName(pathscript.autosaveName1));
            bool e2 = File.Exists(pathscript.SaveDataName(pathscript.autosaveName2));
            bool e3 = File.Exists(pathscript.SaveDataName(pathscript.autosaveName3));
            if (!e1) return;
            bool changed = false;
            if (e3 && e2) changed |= m.Remove(a3);
            string k;
            if (e2 && m.TryGetValue(a2, out k)) { m[a3] = k; m.Remove(a2); changed = true; }
            else if (e2) changed |= m.Remove(a3);
            if (m.TryGetValue(a1, out k)) { m[a2] = k; m.Remove(a1); changed = true; }
            else changed |= m.Remove(a2);
            if (changed) Store();
        }

        private static System.Collections.Generic.Dictionary<string, string> Map()
        {
            if (_map != null) return _map;
            _map = new System.Collections.Generic.Dictionary<string, string>();
            try
            {
                if (File.Exists(IndexPath))
                    foreach (var line in File.ReadAllLines(IndexPath))
                    {
                        int at = line.IndexOf('=');
                        if (at > 0 && !line.StartsWith("#")) _map[line.Substring(0, at).Trim()] = line.Substring(at + 1).Trim();
                    }
            }
            catch (Exception e) { Plugin.Log.LogWarning("could not read " + IndexPath + ": " + e.Message); }
            return _map;
        }

        private static void Store()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(IndexPath));
                var sb = new StringBuilder("# Info Display: the world each save of a seed-0 world belongs to (save file=world key).\n");
                foreach (var kv in _map) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
                File.WriteAllText(IndexPath, sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning("could not write " + IndexPath + ": " + e.Message); }
        }
    }
}
