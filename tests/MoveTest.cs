// A program that is already open and already uses the microphone moves to the cable without being reopened. Needs VB-CABLE.
// Nothing is played into the cable, and only a copy of this test is moved.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SquadTunes;

[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface INotice
{
    [PreserveSig] int State(IntPtr id, int s); [PreserveSig] int Added(IntPtr id); [PreserveSig] int Removed(IntPtr id);
    [PreserveSig] int Default(int flow, int role, IntPtr id); [PreserveSig] int Property(IntPtr id, Guid a, int b);
}
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface INotifier { void a(); void b(); void c(); [PreserveSig] int Register(INotice n); }

sealed class Notice : INotice
{
    public readonly AutoResetEvent Changed = new AutoResetEvent(false);
    public int State(IntPtr id, int s) { return 0; } public int Added(IntPtr id) { return 0; } public int Removed(IntPtr id) { return 0; } public int Property(IntPtr id, Guid a, int b) { return 0; }
    public int Default(int flow, int role, IntPtr id) { if (flow == Wasapi.Capture) Changed.Set(); return 0; }
}

static class MoveTest
{
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }

    // Like a game: listens to its default microphone, and changes it when Windows says so. "deaf" misses the first notice.
    static void Child(bool deaf)
    {
        var all = Wasapi.CreateEnumerator(); var notice = new Notice(); ((INotifier)all).Register(notice);
        var ready = new EventWaitHandle(false, EventResetMode.AutoReset); var end = Stopwatch.StartNew();
        while (end.ElapsedMilliseconds < 45000)
        {
            IMMDevice d; all.GetDefaultAudioEndpoint(Wasapi.Capture, 0, out d); var c = Wasapi.OpenDevice(d, 1, ready); c.Start();
            notice.Changed.WaitOne(45000);
            if (deaf) { deaf = false; Thread.Sleep(1000); notice.Changed.Reset(); notice.Changed.WaitOne(45000); }
            Thread.Sleep(300); c.Stop(); Marshal.ReleaseComObject(c);
        }
        GC.KeepAlive(notice);
    }

    static string Seen(Engine e) { string s = ""; foreach (var x in e.Listening) s += x.Key + "=" + x.Value + " "; return s; }

    static double Connects(Engine e, string exe)
    {
        var w = Stopwatch.StartNew(); bool ours;
        while (w.ElapsedMilliseconds < 25000) { if (e.Listening.TryGetValue(exe, out ours) && ours) return w.Elapsed.TotalSeconds; Thread.Sleep(100); }
        return -1;
    }

    [MTAThread]
    static int Main(string[] a)
    {
        if (a.Length > 0) { Child(a[0] == "deaf"); return 0; }
        string folder = AppDomain.CurrentDomain.BaseDirectory, me = typeof(MoveTest).Assembly.Location, state = Path.Combine(folder, "move-test.txt");
        string[] names = { "move-good.exe", "move-deaf.exe" }; var p = new Process[2];
        for (int i = 0; i < 2; i++) { File.Copy(me, Path.Combine(folder, names[i]), true); p[i] = Process.Start(new ProcessStartInfo(Path.Combine(folder, names[i]), i == 0 ? "good" : "deaf") { UseShellExecute = false }); }
        try
        {
            using (var e = new Engine(state) { TestSink = delegate { }, TestWithoutMic = true, KeepDevices = false })
            {
                e.Start(); Thread.Sleep(4500); bool g, d;
                Check("both programs are open on the real microphone", e.Listening.TryGetValue(names[0], out g) && !g && e.Listening.TryGetValue(names[1], out d) && !d, Seen(e));
                e.Targets = string.Join(";", names); e.Wake();
                double t = Connects(e, names[0]); Check("an open program is connected without closing it", t >= 0, t.ToString("F1") + " s" + (t < 0 ? ", " + Seen(e) + e.LastError : ""));
                t = Connects(e, names[1]); Check("a program that missed the notice is told again", t >= 0, t.ToString("F1") + " s");
            }
            foreach (var x in p) Check("it gets its microphone back", AppRoute.Microphone(x.Id) == "", "");
        }
        finally { foreach (var x in p) { x.Kill(); x.WaitForExit(); } }
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }
}
