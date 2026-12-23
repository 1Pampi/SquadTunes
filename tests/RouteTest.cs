// Per-program microphone, tried only on a copy of this test. Needs VB-CABLE. The user's default microphone must never change.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SquadTunes;

static class RouteTest
{
    const string Child = "route-child.exe";
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static string Default() { string s = ""; for (int r = 0; r < 3; r++) { IMMDevice d; Wasapi.CreateEnumerator().GetDefaultAudioEndpoint(Wasapi.Capture, r, out d); s += Wasapi.FriendlyName(d) + "|"; } return s; }
    static Process Open() { return Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Child), "parent") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true }); }
    static string Sees(Process p) { Thread.Sleep(250); p.StandardInput.WriteLine(); p.StandardInput.Flush(); return p.StandardOutput.ReadLine(); }

    [MTAThread]
    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "parent") // like Discord: a silent main process whose helper uses the sound
        {
            Process.Start(new ProcessStartInfo(typeof(RouteTest).Assembly.Location, "child") { UseShellExecute = false }).WaitForExit(); return 0;
        }
        if (a.Length > 0) { while (Console.ReadLine() != null) Console.WriteLine(Default()); return 0; }
        string folder = AppDomain.CurrentDomain.BaseDirectory, file = Path.Combine(folder, "route-test.txt"), before = Default(), cable = null;
        File.Copy(typeof(RouteTest).Assembly.Location, Path.Combine(folder, Child), true); File.Delete(file);
        IMMDeviceCollection list; Wasapi.CreateEnumerator().EnumAudioEndpoints(Wasapi.Capture, Wasapi.Active, out list); uint n; list.GetCount(out n);
        for (uint i = 0; i < n; i++) { IMMDevice d; list.Item(i, out d); if (Engine.IsCable(Wasapi.FriendlyName(d))) d.GetId(out cable); }
        string[] on = { Child }, off = new string[0];
        var p = Open(); Check("starts with the normal microphone", Sees(p) == before, before);
        var r = new Routes(file); r.Apply(new ProcessTree(), on, cable); string now = Sees(p);
        Check("chosen program hears the cable", Engine.IsCable(now), now);
        Check("everyone else keeps the real microphone", Default() == before, "");
        r.Apply(new ProcessTree(), off, cable); Check("switching off returns its microphone", Sees(p) == before && !r.Pending, "");
        r.Apply(new ProcessTree(), on, cable); var next = new Routes(file); next.Apply(new ProcessTree(), off, null);
        Check("returned after a crash", Sees(p) == before && !next.Pending, "");
        r = new Routes(file); r.Apply(new ProcessTree(), on, cable); Sees(p); p.StandardInput.Close(); p.WaitForExit(); p.Dispose();
        r.Close(new ProcessTree()); p = Open(); Check("exit after the program closed: it still gets the real microphone", Sees(p) == before, "");
        r = new Routes(file); r.Open(); now = Sees(p); Check("next start connects it again", Engine.IsCable(now), now);
        r.Close(new ProcessTree()); Check("exit while it is open returns its microphone", Sees(p) == before && !r.Pending && File.ReadAllText(file).Trim() == "", "");
        uint active; Wasapi.CreateEnumerator().EnumAudioEndpoints(Wasapi.Capture, Wasapi.Active, out list); list.GetCount(out active); Check("virtual microphone is on again", active == n, active);
        p.StandardInput.Close(); p.WaitForExit(); File.Delete(file);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }
}
