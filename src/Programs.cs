using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SquadTunes
{
    sealed class ProgramInfo
    {
        public string Exe, Name;
        public int Pid;
        public bool Playing;
        public float Volume = -1; // what the user hears, -1 when it has no sound yet
        public IntPtr Window;
    }

    // One moment's view of running processes. Reads only names and parents; never opens a game's process.
    sealed class ProcessTree
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public int Size, Usage, Pid;
            public IntPtr HeapId;
            public int Module, Threads, Parent, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        readonly Dictionary<int, int> parents = new Dictionary<int, int>();
        readonly Dictionary<int, string> names = new Dictionary<int, string>();

        public ProcessTree()
        {
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) return;
            var e = new Entry { Size = Marshal.SizeOf(typeof(Entry)) };
            for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
            {
                parents[e.Pid] = e.Parent;
                names[e.Pid] = e.Exe.ToLowerInvariant();
            }
            CloseHandle(snap);
        }

        public string Name(int pid) { string n; return names.TryGetValue(pid, out n) ? n : null; }

        // Browsers play sound from a helper process, so climb to the program the user knows.
        public int Root(int pid)
        {
            for (int depth = 0; depth < 32; depth++)
            {
                string name = Name(pid);
                int parent;
                if (name == null || !parents.TryGetValue(pid, out parent)) return pid;
                string parentName = Name(parent);
                if (parentName == null || parent == pid) return pid;
                if (parentName != name && ((name != "msedgewebview2.exe" && name != "steamwebhelper.exe") || parentName == "explorer.exe" || parentName == "svchost.exe")) return pid;
                pid = parent;
            }
            return pid;
        }

        public bool IsInside(int pid, int root)
        {
            for (int depth = 0; depth < 32; depth++)
            {
                if (pid == root) return true;
                int parent;
                if (!parents.TryGetValue(pid, out parent) || parent == pid || parent == 0) return false;
                pid = parent;
            }
            return false;
        }

        public IEnumerable<int> Pids { get { return names.Keys; } }
    }

    static class Programs
    {
        delegate bool EnumProc(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr state);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr window);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr window, int index);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, int command);

        // Discord is hidden because sending friends their own voices creates an echo.
        static readonly HashSet<string> Hidden = new HashSet<string> {
            "discord.exe", "discordptb.exe", "discordcanary.exe", "explorer.exe", "applicationframehost.exe", "textinputhost.exe",
            "systemsettings.exe", "shellexperiencehost.exe", "searchhost.exe", "startmenuexperiencehost.exe", "taskmgr.exe", "lockapp.exe",
            "svchost.exe", "audiodg.exe", "rundll32.exe", "nvidia overlay.exe", "nvcontainer.exe", "squadtunes.exe" };

        static readonly Dictionary<string, string> Nice = new Dictionary<string, string> {
            { "chrome.exe", "Google Chrome" }, { "msedge.exe", "Microsoft Edge" }, { "firefox.exe", "Firefox" }, { "opera.exe", "Opera" },
            { "brave.exe", "Brave" }, { "vivaldi.exe", "Vivaldi" }, { "cs2.exe", "Counter-Strike 2" }, { "spotify.exe", "Spotify" },
            { "vlc.exe", "VLC" }, { "steam.exe", "Steam" }, { "steamwebhelper.exe", "Steam" }, { "obs64.exe", "OBS Studio" },
            { "discord.exe", "Discord" }, { "discordptb.exe", "Discord PTB" }, { "discordcanary.exe", "Discord Canary" }, { "ts3client_win64.exe", "TeamSpeak 3" },
            { "valorant-win64-shipping.exe", "Valorant" }, { "fortniteclient-win64-shipping.exe", "Fortnite" }, { "r5apex_dx12.exe", "Apex Legends" },
            { "robloxplayerbeta.exe", "Roblox" }, { "gta5.exe", "GTA V" }, { "gta5_enhanced.exe", "GTA V" }, { "rocketleague.exe", "Rocket League" },
            { "ms-teams.exe", "Teams" }, { "microsoft.media.player.exe", "Media Player" }, { "wmplayer.exe", "Windows Media Player" } };

        public static string NiceName(string exe)
        {
            string nice;
            if (string.IsNullOrEmpty(exe)) return "";
            if (Nice.TryGetValue(exe, out nice)) return nice;
            string s = Path.GetFileNameWithoutExtension(exe);
            return s.Length == 0 ? exe : char.ToUpper(s[0]) + s.Substring(1);
        }

        // Programs where friends can hear the user, shown even before they open a microphone.
        static readonly HashSet<string> Voice = new HashSet<string> {
            "discord.exe", "discordptb.exe", "discordcanary.exe", "cs2.exe", "ts3client_win64.exe", "teamspeak.exe", "mumble.exe", "valorant-win64-shipping.exe",
            "fortniteclient-win64-shipping.exe", "r5apex_dx12.exe", "robloxplayerbeta.exe", "gta5.exe", "gta5_enhanced.exe", "rocketleague.exe", "ms-teams.exe" };

        // Fills "voice" with the programs friends can be reached in, and returns the programs that can be shared.
        public static List<ProgramInfo> List(ICollection<string> usingMicrophone, List<ProgramInfo> voice)
        {
            var tree = new ProcessTree();
            var found = new Dictionary<string, ProgramInfo>();
            EnumWindows(delegate(IntPtr w, IntPtr state)
            {
                const int toolWindow = 0x80;
                if (!IsWindowVisible(w) || GetWindowTextLengthW(w) == 0 || GetWindow(w, 4) != IntPtr.Zero
                    || (GetWindowLongW(w, -20) & toolWindow) != 0) return true;
                int pid;
                GetWindowThreadProcessId(w, out pid);
                var p = Add(found, tree, pid);
                if (p != null && p.Window == IntPtr.Zero) p.Window = w;
                return true;
            }, IntPtr.Zero);
            var sounds = AudioSessions.All();
            foreach (var s in sounds)
            {
                var p = Add(found, tree, s.Pid);
                if (p != null && s.Active) { p.Playing = true; p.Pid = tree.Root(s.Pid); }
            }
            var list = new List<ProgramInfo>();
            foreach (var p in found.Values)
            {
                p.Volume = AudioSessions.Volume(sounds, tree, p.Pid);
                if (!Hidden.Contains(p.Exe)) list.Add(p);
                if (Voice.Contains(p.Exe) || usingMicrophone.Contains(p.Exe)) voice.Add(p);
            }
            voice.Sort(delegate(ProgramInfo a, ProgramInfo b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            list.Sort(delegate(ProgramInfo a, ProgramInfo b)
            {
                return a.Playing != b.Playing ? (a.Playing ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        static ProgramInfo Add(Dictionary<string, ProgramInfo> found, ProcessTree tree, int pid)
        {
            int root = tree.Root(pid);
            string exe = tree.Name(root);
            if (exe == null || root == 0 || exe == "squadtunes.exe") return null;
            ProgramInfo p;
            if (!found.TryGetValue(exe, out p)) found[exe] = p = new ProgramInfo { Exe = exe, Name = NiceName(exe), Pid = root };
            return p;
        }

        // Finds a program again after it was closed and reopened. Prefers the copy that owns sound.
        public static int FindPid(string exe, ProcessTree tree, int current)
        {
            if (string.IsNullOrEmpty(exe)) return 0;
            if (current != 0 && tree.Name(current) == exe) return current;
            foreach (var s in AudioSessions.All())
            {
                int root = tree.Root(s.Pid);
                if (tree.Name(root) == exe) return root;
            }
            foreach (int pid in tree.Pids) if (tree.Name(pid) == exe) return tree.Root(pid);
            return 0;
        }
    }

    sealed class SessionInfo
    {
        public int Pid;
        public bool Active, OnCable;
        public string Id, Device;
        public ISimpleAudioVolume Volume;
    }

    static class AudioSessions
    {
        public static List<SessionInfo> All() { return All(Wasapi.Render); }

        // The Windows volume of a program, preferring sounds that play now. -1 when it has none.
        public static float Volume(List<SessionInfo> all, ProcessTree tree, int root)
        {
            float playing = -1, any = -1;
            foreach (var s in all)
            {
                if (!tree.IsInside(s.Pid, root)) continue;
                float v;
                s.Volume.GetMasterVolume(out v);
                any = Math.Max(any, v);
                if (s.Active) playing = Math.Max(playing, v);
            }
            return playing >= 0 ? playing : any;
        }

        public static List<SessionInfo> All(int flow)
        {
            var result = new List<SessionInfo>();
            IMMDeviceCollection devices;
            Wasapi.CreateEnumerator().EnumAudioEndpoints(flow, Wasapi.Active, out devices);
            uint count;
            devices.GetCount(out count);
            Guid iid = typeof(IAudioSessionManager2).GUID;
            for (uint d = 0; d < count; d++)
            {
                try
                {
                    IMMDevice device;
                    devices.Item(d, out device);
                    object manager;
                    device.Activate(ref iid, 23, IntPtr.Zero, out manager);
                    string id;
                    device.GetId(out id);
                    bool cable = flow == Wasapi.Capture && Engine.IsCable(Wasapi.FriendlyName(device));
                    IAudioSessionEnumerator sessions;
                    ((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions);
                    int n;
                    sessions.GetCount(out n);
                    for (int i = 0; i < n; i++)
                    {
                        object o;
                        sessions.GetSession(i, out o);
                        var c = (IAudioSessionControl2)o;
                        uint pid;
                        if (c.IsSystemSoundsSession() == 0 || c.GetProcessId(out pid) < 0 || pid == 0) continue;
                        var info = new SessionInfo { Pid = (int)pid, OnCable = cable, Device = id, Volume = (ISimpleAudioVolume)o };
                        int state;
                        c.GetState(out state);
                        info.Active = state == 1;
                        c.GetSessionIdentifier(out info.Id);
                        result.Add(info);
                    }
                }
                catch (COMException) { } // device or program disappeared while listing
            }
            return result;
        }
    }

    // Lowers a program only for the user, and guarantees that the original volume comes back.
    // The original is written to disk first, so it also comes back after a crash or power cut.
    sealed class QuietSessions
    {
        readonly string file;
        readonly Dictionary<string, float> originals = new Dictionary<string, float>();

        public QuietSessions(string file)
        {
            this.file = file;
            try
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int tab = line.IndexOf('\t');
                    float v;
                    if (tab > 0 && float.TryParse(line.Substring(0, tab), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 1) originals[line.Substring(tab + 1)] = v;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public bool Pending { get { return originals.Count > 0; } }

        // Returns how much the captured copy has to be raised.
        public float Apply(ProcessTree tree, int root)
        {
            foreach (var s in AudioSessions.All())
            {
                if (!tree.IsInside(s.Pid, root)) continue;
                float now;
                s.Volume.GetMasterVolume(out now);
                if (now > Whisper.Quiet * 1.5f)
                {
                    originals[s.Id] = now;
                    if (!Save()) return 1f; // never lower a volume that could not be recorded
                    s.Volume.SetMasterVolume(Whisper.Quiet, IntPtr.Zero);
                }
            }
            return 1f / Whisper.Quiet;
        }

        // The user chose a new volume. While a program is silenced, it is kept for when its sound returns.
        public void Change(ProcessTree tree, List<int> roots, float volume)
        {
            bool saved = false;
            foreach (var s in AudioSessions.All())
            {
                if (!roots.Exists(delegate(int root) { return tree.IsInside(s.Pid, root); })) continue;
                if (s.Id != null && originals.ContainsKey(s.Id)) { originals[s.Id] = volume; saved = true; }
                else s.Volume.SetMasterVolume(volume, IntPtr.Zero);
            }
            if (saved) Save();
        }

        // Programs below one of the kept processes stay lowered.
        public void Restore(ProcessTree tree, List<int> keep)
        {
            if (!Pending) return;
            var done = new List<string>();
            foreach (var s in AudioSessions.All())
            {
                if (keep != null && keep.Exists(delegate(int root) { return tree.IsInside(s.Pid, root); })) continue;
                float saved, now;
                if (s.Id == null || !originals.TryGetValue(s.Id, out saved)) continue;
                s.Volume.GetMasterVolume(out now);
                if (now <= Whisper.Quiet * 1.5f) s.Volume.SetMasterVolume(saved, IntPtr.Zero);
                done.Add(s.Id);
            }
            if (done.Count == 0) return;
            foreach (string id in done) originals.Remove(id);
            Save();
        }

        bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var lines = new List<string>();
                foreach (var p in originals) lines.Add(p.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + p.Key);
                File.WriteAllLines(file, lines.ToArray(), Encoding.UTF8);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
