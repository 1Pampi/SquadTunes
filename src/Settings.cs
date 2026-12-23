using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SquadTunes
{
    sealed class Settings
    {
        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SquadTunes"); }
        }

        public string Program = "", MicId = "";
        public float MusicVolume = 0.5f, MicVolume = 1f;
        public bool OnlyFriends, Duck = true, Cue = true, English, AutoBroadcast, HideOnClose = true, TipShown, InStartMenu = true, KeepDevices = true;
        public string[] Devices = new string[6];
        // Order: broadcast, who hears, louder, quieter, microphone.
        public readonly int[] Keys = DefaultKeys();

        readonly string file;
        public Settings(string file) { this.file = file; }

        static int[] DefaultKeys()
        {
            const System.Windows.Forms.Keys m = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt;
            return new[] { (int)(m | System.Windows.Forms.Keys.Home), (int)(m | System.Windows.Forms.Keys.End),
                (int)(m | System.Windows.Forms.Keys.PageUp), (int)(m | System.Windows.Forms.Keys.PageDown), (int)(m | System.Windows.Forms.Keys.Insert) };
        }

        public void Load()
        {
            var map = new Dictionary<string, string>();
            try
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) map[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            string v;
            if (map.TryGetValue("program", out v)) Program = v;
            if (map.TryGetValue("micId", out v)) MicId = v;
            MusicVolume = Number(map, "music", MusicVolume, 1f);
            MicVolume = Number(map, "mic", MicVolume, 2f);
            OnlyFriends = Flag(map, "onlyFriends", OnlyFriends);
            Duck = Flag(map, "duck", Duck);
            Cue = Flag(map, "cue", Cue);
            English = Flag(map, "english", English);
            AutoBroadcast = Flag(map, "autoBroadcast", AutoBroadcast);
            HideOnClose = Flag(map, "hideOnClose", HideOnClose);
            TipShown = Flag(map, "tipShown", TipShown);
            InStartMenu = Flag(map, "startMenu", InStartMenu);
            KeepDevices = Flag(map, "keepDevices", KeepDevices);
            for (int i = 0; i < Devices.Length; i++) if (map.TryGetValue("device" + i, out v) && v != "") Devices[i] = v;
            for (int i = 0; i < Keys.Length; i++)
            {
                int k;
                if (map.TryGetValue("key" + i, out v) && int.TryParse(v, out k)) Keys[i] = k;
            }
        }

        public void Save()
        {
            var c = CultureInfo.InvariantCulture;
            var lines = new List<string> {
                "program=" + Program, "micId=" + MicId, "music=" + MusicVolume.ToString(c), "mic=" + MicVolume.ToString(c),
                "onlyFriends=" + OnlyFriends, "duck=" + Duck, "cue=" + Cue, "english=" + English,
                "autoBroadcast=" + AutoBroadcast, "hideOnClose=" + HideOnClose, "tipShown=" + TipShown, "startMenu=" + InStartMenu, "keepDevices=" + KeepDevices };
            for (int i = 0; i < Devices.Length; i++) lines.Add("device" + i + "=" + Devices[i]);
            for (int i = 0; i < Keys.Length; i++) lines.Add("key" + i + "=" + Keys[i]);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file, lines.ToArray());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static float Number(Dictionary<string, string> map, string key, float fallback, float max)
        {
            string v; float f;
            if (map.TryGetValue(key, out v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f >= 0)
                return Math.Min(f, max);
            return fallback;
        }

        static bool Flag(Dictionary<string, string> map, string key, bool fallback)
        {
            string v; bool b;
            return map.TryGetValue(key, out v) && bool.TryParse(v, out b) ? b : fallback;
        }

        public static string KeyText(int value)
        {
            if (value == 0) return "—";
            var k = (System.Windows.Forms.Keys)value;
            string s = "";
            if ((k & System.Windows.Forms.Keys.Control) != 0) s += "Ctrl + ";
            if ((k & System.Windows.Forms.Keys.Alt) != 0) s += "Alt + ";
            if ((k & System.Windows.Forms.Keys.Shift) != 0) s += "Shift + ";
            k &= System.Windows.Forms.Keys.KeyCode;
            string name = k.ToString();
            if (k == System.Windows.Forms.Keys.PageDown) name = "PageDown"; // .NET calls it "Next"
            if (k >= System.Windows.Forms.Keys.D0 && k <= System.Windows.Forms.Keys.D9) name = name.Substring(1);
            return s + name;
        }
    }
}
