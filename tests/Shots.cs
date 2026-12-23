// Draws the window off-screen (never takes focus) and measures resource use while sharing.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SquadTunes;

static class Shots
{
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int cmd);
    static void Pump(int ms) { var s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(10); } }
    static void Save(Form f, string name) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(Path.Combine(Dir, name + ".png")); } }
    static string Dir;
    static object Call(object o, string m, params object[] a) { return o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly).Invoke(o, a); }

    // The picture for the README: example programs, not the ones on this computer.
    static object Field(object o, string n) { return o.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }
    static void Demo(MainForm f, Settings set, Engine e)
    {
        string was = set.Program; set.Program = "spotify.exe;chrome.exe";
        var a = new System.Collections.Generic.List<ProgramInfo>(); var b = new System.Collections.Generic.List<ProgramInfo>();
        foreach (string x in new[] { "spotify.exe", "chrome.exe", "opera.exe", "firefox.exe", "steam.exe", "vlc.exe" }) a.Add(new ProgramInfo { Exe = x, Name = Programs.NiceName(x), Pid = 1, Playing = a.Count < 2 });
        foreach (string x in new[] { "cs2.exe", "discord.exe" }) b.Add(new ProgramInfo { Exe = x, Name = Programs.NiceName(x), Pid = 1 });
        Call(f, "Show", Field(f, "programs"), a, set.Program); Call(f, "Show", Field(f, "voices"), b, set.Targets);
        e.Listening = new System.Collections.Generic.Dictionary<string, bool> { { "cs2.exe", true }, { "discord.exe", true } };
        f.GetType().GetField("directTicks", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(f, 0);
        Call(f, "RefreshStatus"); ((FlatButton)Field(f, "power")).ShowLevel(0.3f); ((Slider)Field(f, "musicSlider")).ShowLevel(0.3f);
        var main = (Panel)Field(f, "main"); using (var p = new Bitmap(main.Width, main.Height)) { main.DrawToBitmap(p, new Rectangle(0, 0, p.Width, p.Height)); p.Save(Path.Combine(Dir, "window.png")); }
        set.Program = was;
    }

    [STAThread]
    static void Main(string[] args)
    {
        Dir = args[0]; Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string ini = Path.Combine(Dir, "shots.ini"), restore = Path.Combine(Dir, "shots-restore.txt"); File.Delete(ini);
        var set = new Settings(ini) { Program = "chrome.exe;opera.exe" };
        var e = new Engine(restore) { TestWithoutRoutes = true }; e.Start(); // never touches the programs that are open now
        var f = new MainForm(set, e, false) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        ShowWindow(f.Handle, 8); Pump(3000); Save(f, "1-missing");
        e.TestSink = delegate { }; e.TestWithoutMic = true; e.MicWorking = true; e.Wake(); Pump(2500); Save(f, "2-ready");
        Call(f, "SetLive", true, false); Pump(2500); Console.WriteLine("music level " + e.Mixer.MusicLevel + ", program found " + e.ProgramFound + ", microphones " + e.Listening.Count + ", error " + e.LastError); ((Slider)f.GetType().GetField("musicSlider", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f)).ShowLevel(0.3f); ((FlatButton)f.GetType().GetField("power", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f)).ShowLevel(0.3f); Save(f, "3-live");
        Demo(f, set, e);
        Call(f, "Page", Field(f, "phone")); Pump(2500); Save(f, "7-phone"); ((QrView)Field(f, "qr")).Show("http://192.168.1.10:47800/#" + new string('0', 32)); Save(f, "8-phone-on"); // a pretend address; no port is opened
        Call(f, "Page", Field(f, "options")); Pump(300); Save(f, "4-options");
        Call(f, "InstallUpdate"); Pump(6000); Console.WriteLine("update button: " + ((Control)Field(f, "updateButton")).Text); Save(f, "9-checked");
        f.GetType().GetField("update", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(f, new Updater.Release { Version = new Version(9, 9, 9), Sha256 = "" }); Call(f, "ShowUpdate", new object[] { null }); Pump(300); Save(f, "10-update"); // pretend: not installed
        f.GetType().GetField("update", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(f, null);
        Call(f, "Page", Field(f, "help")); Pump(2500); Save(f, "11-help"); Call(f, "ShowFix", "robloxplayerbeta.exe"); Pump(300); Save(f, "13-fix"); Call(f, "Page", Field(f, "options"));
        set.English = true; Call(f, "Build"); Pump(300); Save(f, "5-options-en"); Call(f, "Page", Field(f, "help")); Pump(1500); Save(f, "12-help-en"); Call(f, "Page", Field(f, "main")); Pump(2500); Save(f, "6-live-en");
        var p = Process.GetCurrentProcess();
        var v = p.TotalProcessorTime; Pump(5000); p.Refresh(); Console.WriteLine("open behind a game: cpu {0:F3}%", (p.TotalProcessorTime - v).TotalSeconds / 5 / Environment.ProcessorCount * 100);
        ShowWindow(f.Handle, 0); Pump(1000);
        var c = p.TotalProcessorTime; int g = GC.CollectionCount(0); Pump(6000); p.Refresh();
        Console.WriteLine("hidden+sharing: cpu {0:F3}% of the whole computer, private {1:F1} MB, working set {2:F1} MB, collections {3}",
            (p.TotalProcessorTime - c).TotalSeconds / 6 / Environment.ProcessorCount * 100, p.PrivateMemorySize64 / 1048576.0, p.WorkingSet64 / 1048576.0, GC.CollectionCount(0) - g);
        e.Dispose(); Environment.Exit(0);
    }
}
