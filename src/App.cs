using System;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("SquadTunes")]
[assembly: AssemblyDescription("Share one program's sound with friends in voice chat")]
[assembly: AssemblyProduct("SquadTunes")]
[assembly: AssemblyVersion("1.8.0.0")]

namespace SquadTunes
{
    static class App
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessageW(string name);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, int message, IntPtr w, IntPtr l);
        public static readonly int ShowMessage = RegisterWindowMessageW("SquadTunes.Show");

        public static int Number { get { var v = typeof(App).Assembly.GetName().Version; return v.Major * 10000 + v.Minor * 100 + v.Build; } }

        internal static bool live;

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == MicSetup.InstallWord || args[0] == MicSetup.RemoveWord)) return MicSetup.Run(args);
            bool first;
            using (var once = new Mutex(true, "Local\\SquadTunes.Single", out first))
            {
                if (!first)
                {
                    // An older copy closes and makes room; the same version only shows its window.
                    PostMessageW(new IntPtr(0xFFFF), ShowMessage, new IntPtr(Number), IntPtr.Zero);
                    try { if (!once.WaitOne(10000)) return 0; } catch (AbandonedMutexException) { }
                }
                System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var settings = new Settings(Path.Combine(Settings.Folder, "settings.ini"));
                settings.Load();
                if (settings.InStartMenu) StartMenu.Apply(true);
                Autostart.Repair();
                ThreadPool.QueueUserWorkItem(delegate { Updater.Clean(Application.ExecutablePath); });
                if (Array.IndexOf(args, "--live") >= 0) live = true; // an update continues sharing
                using (var engine = new Engine(Path.Combine(Settings.Folder, "restore.txt")))
                {
                    Array.Copy(settings.Devices, engine.Guard.Last, 6);
                    engine.KeepDevices = settings.KeepDevices;
                    engine.Start();
                    Application.Run(new MainForm(settings, engine, Array.IndexOf(args, "--hidden") >= 0));
                }
            }
            return 0;
        }
    }

    static class Autostart
    {
        const string Path = "Software\\Microsoft\\Windows\\CurrentVersion\\Run", Name = "SquadTunes";
        public static void Repair() { if (Enabled) Enabled = true; } // the app may have been moved
        public static bool Enabled
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Path)) return k != null && k.GetValue(Name) != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Path))
                {
                    if (value) k.SetValue(Name, "\"" + Application.ExecutablePath + "\" --hidden");
                    else k.DeleteValue(Name, false);
                }
            }
        }
    }

    // Short quiet rising or falling tone, heard only by the user.
    static class Cue
    {
        static readonly SoundPlayer Up = Make(520, 780), Down = Make(780, 520);
        public static void Play(bool up) { try { (up ? Up : Down).Play(); } catch (InvalidOperationException) { } }
        static SoundPlayer Make(double a, double b)
        {
            const int rate = 22050, n = rate / 6;
            var data = new short[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                phase += 2 * Math.PI * (i < n / 2 ? a : b) / rate;
                data[i] = (short)(Math.Sin(phase) * 2600 * Math.Sin(Math.PI * i / n));
            }
            return Wave(data, rate, 1);
        }

        public static void Tape(float[] sound)
        {
            var data = new short[sound.Length];
            for (int i = 0; i < data.Length; i++) data[i] = (short)(Math.Max(-1f, Math.Min(1f, sound[i])) * 32767);
            try { Wave(data, 48000, 2).Play(); } catch (InvalidOperationException) { }
        }

        static SoundPlayer Wave(short[] data, int rate, int channels)
        {
            var s = new MemoryStream(44 + data.Length * 2);
            var w = new BinaryWriter(s);
            w.Write(0x46464952); w.Write(36 + data.Length * 2); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16);
            w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(0x61746164); w.Write(data.Length * 2);
            foreach (short v in data) w.Write(v);
            s.Position = 0;
            return new SoundPlayer(s);
        }
    }
}
