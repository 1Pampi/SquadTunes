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

        public string Program = "", MicId = "", RemoteKey = "", Known = "", Targets = "discord.exe;cs2.exe";
        public int X = int.MinValue, Y, Wide, High;
        public bool Full;
        public int Theme; // 0 like Windows, 1 dark, 2 light
        public float MusicVolume = 0.5f;
        public bool OnlyFriends, Duck = true, Cue = true, English, AutoBroadcast, HideOnClose = true, TipShown, InStartMenu = true, KeepDevices = true, AutoConnect = true, Remote;
        public float ClipVolume = 0.7f;
        public int ClipWho; // 0 everyone, 1 only friends, 2 only the user
        public string[] Devices = new string[6];
        // Order: broadcast, who hears, louder, quieter, keep the last seconds, stop the clips.
        public readonly int[] Keys = DefaultKeys();

        readonly string file;
        public Settings(string file) { this.file = file; }

        // Lists of programs are kept as "a.exe;b.exe".
        public static string[] Split(string list) { return list.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries); }
        public static bool Has(string list, string exe) { return Array.IndexOf(Split(list), exe) >= 0; }
        public static string Switch(string list, string exe)
        {
            var all = new List<string>(Split(list));
            if (!all.Remove(exe)) all.Add(exe);
            return string.Join(";", all.ToArray());
        }

        public static int[] DefaultKeys()
        {
            const System.Windows.Forms.Keys m = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt;
            return new[] { (int)(m | System.Windows.Forms.Keys.Home), (int)(m | System.Windows.Forms.Keys.End),
                (int)(m | System.Windows.Forms.Keys.PageUp), (int)(m | System.Windows.Forms.Keys.PageDown),
                (int)(m | System.Windows.Forms.Keys.Insert), (int)(m | System.Windows.Forms.Keys.Back) };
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
            if (map.Count == 0) English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "he"; // the first time: the language of Windows
            string v;
            if (map.TryGetValue("program", out v)) Program = v;
            if (map.TryGetValue("micId", out v)) MicId = v;
            if (map.TryGetValue("targets", out v)) Targets = v;
            int x, y;
            if (map.TryGetValue("x", out v) && int.TryParse(v, out x) && map.TryGetValue("y", out v) && int.TryParse(v, out y)) { X = x; Y = y; }
            if (map.TryGetValue("wide", out v) && int.TryParse(v, out x) && map.TryGetValue("high", out v) && int.TryParse(v, out y)) { Wide = x; High = y; }
            Full = Flag(map, "full", Full);
            Theme = (int)Number(map, "theme", Theme, 2f);
            MusicVolume = Number(map, "music", MusicVolume, 1f);
            ClipVolume = Number(map, "clips", ClipVolume, 1f);
            ClipWho = (int)Number(map, "clipWho", ClipWho, 2f);
            OnlyFriends = Flag(map, "onlyFriends", OnlyFriends);
            Duck = Flag(map, "duck", Duck);
            Cue = Flag(map, "cue", Cue);
            English = Flag(map, "english", English);
            AutoBroadcast = Flag(map, "autoBroadcast", AutoBroadcast);
            HideOnClose = Flag(map, "hideOnClose", HideOnClose);
            TipShown = Flag(map, "tipShown", TipShown);
            InStartMenu = Flag(map, "startMenu", InStartMenu);
            KeepDevices = Flag(map, "keepDevices", KeepDevices);
            AutoConnect = Flag(map, "autoConnect", AutoConnect);
            if (map.TryGetValue("known", out v)) Known = v;
            Remote = Flag(map, "remote", Remote);
            if (map.TryGetValue("remoteKey", out v)) RemoteKey = v;
            for (int i = 0; i < Devices.Length; i++) if (map.TryGetValue("device" + i, out v) && v != "") Devices[i] = v;
            for (int i = 0; i < Keys.Length; i++)
            {
                int k;
                if (map.TryGetValue(KeyName(i), out v) && int.TryParse(v, out k)) Keys[i] = k;
            }
        }

        public void Save()
        {
            var c = CultureInfo.InvariantCulture;
            var lines = new List<string> {
                "program=" + Program, "targets=" + Targets, "micId=" + MicId, "music=" + MusicVolume.ToString(c), "clips=" + ClipVolume.ToString(c), "clipWho=" + ClipWho,
                "onlyFriends=" + OnlyFriends, "duck=" + Duck, "cue=" + Cue, "english=" + English,
                "autoBroadcast=" + AutoBroadcast, "hideOnClose=" + HideOnClose, "tipShown=" + TipShown, "startMenu=" + InStartMenu, "keepDevices=" + KeepDevices, "autoConnect=" + AutoConnect, "known=" + Known, "remote=" + Remote, "remoteKey=" + RemoteKey };
            if (X != int.MinValue) { lines.Add("x=" + X); lines.Add("y=" + Y); lines.Add("wide=" + Wide); lines.Add("high=" + High); lines.Add("full=" + Full); }
            lines.Add("theme=" + Theme);
            for (int i = 0; i < Devices.Length; i++) lines.Add("device" + i + "=" + Devices[i]);
            for (int i = 0; i < Keys.Length; i++) lines.Add(KeyName(i) + "=" + Keys[i]);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file, lines.ToArray());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Older versions used key4 for something else.
        static string KeyName(int i) { return i < 4 ? "key" + i : "clipKey" + (i - 4); }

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
            switch ((int)k)
            {
                case 4: name = "Mouse 3"; break;
                case 5: name = "Mouse 4"; break;
                case 6: name = "Mouse 5"; break;
                case 8: name = "Backspace"; break;
                case 13: name = "Enter"; break;
                case 20: name = "Caps Lock"; break;
                case 106: name = "Num *"; break;
                case 107: name = "Num +"; break;
                case 109: name = "Num -"; break;
                case 110: name = "Num ."; break;
                case 111: name = "Num /"; break;
                case 186: name = ";"; break;
                case 187: name = "="; break;
                case 188: name = ","; break;
                case 189: name = "-"; break;
                case 190: name = "."; break;
                case 191: name = "/"; break;
                case 192: name = "`"; break;
                case 219: name = "["; break;
                case 220: name = "\\"; break;
                case 221: name = "]"; break;
                case 222: name = "'"; break;
            }
            if (k >= System.Windows.Forms.Keys.NumPad0 && k <= System.Windows.Forms.Keys.NumPad9) name = "Num " + ((int)k - 96);
            return s + name;
        }
    }
}
