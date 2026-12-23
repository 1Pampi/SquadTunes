// Whole chain on real Windows audio: child process -> capture -> mix. The tone is nearly inaudible and no microphone is opened.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SquadTunes;

static class ChainTest
{
    static double sum; static long count; static float peak; static readonly object gate = new object();
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static double Measure(int settle, int ms)
    {
        Thread.Sleep(settle); lock (gate) { sum = 0; count = 0; peak = 0; } Thread.Sleep(ms);
        lock (gate) return Math.Sqrt(sum / Math.Max(1, count));
    }
    static float Volume(int pid) { foreach (var s in AudioSessions.All()) if (s.Pid == pid) { float v; s.Volume.GetMasterVolume(out v); return v; } return -1; }
    static string Exe; static Process Tone() { return Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Exe), "60") { UseShellExecute = false }); }

    // Two programs at once; removing one must not disturb the other.
    static int Pair(string file)
    {
        var a = Tone(); Exe = "tone-pair2.exe"; var b = Tone(); Thread.Sleep(800);
        var e = new Engine(file) { Program = "tone-pair.exe;tone-pair2.exe", TestWithoutMic = true, OnlyFriends = true, Broadcasting = true };
        e.Mixer.MusicGain = 1f;
        e.TestSink = delegate(float[] x, int n) { lock (gate) for (int i = 0; i < n * 2; i++) { sum += x[i] * (double)x[i]; count++; } };
        double one = 0.002 / Math.Sqrt(2);
        e.StartTape(1); e.Start(); Thread.Sleep(2500);
        Check("two programs: both are lowered only for me", Volume(a.Id) < 0.00015f && Volume(b.Id) < 0.00015f, Volume(a.Id) + " " + Volume(b.Id));
        var tape = e.TakeTape(); Check("friends preview is recorded once", tape != null && tape.Length == 96000 && e.TakeTape() == null, "");
        e.Program = "tone-pair.exe"; e.Wake(); double left = Measure(1500, 1000);
        Check("two programs: removing one keeps the other", Math.Abs(left / one - 1) < 0.05 && Volume(a.Id) < 0.00015f, left / one);
        Check("two programs: the removed one is back for me", Volume(b.Id) > 0.99f, Volume(b.Id));
        e.Program = "tone-pair.exe;tone-pair2.exe"; e.Wake(); Thread.Sleep(1500); a.Kill(); a.WaitForExit(); double other = Measure(1800, 1000);
        Check("two programs: closing one keeps the other", Math.Abs(other / one - 1) < 0.05, other / one);
        e.Dispose(); Check("two programs: volume returned on exit", Volume(b.Id) > 0.99f, Volume(b.Id));
        b.Kill(); File.Delete(file);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }

    [MTAThread]
    static int Main(string[] args)
    {
        bool levels = args[0] == "levels"; Exe = "tone-" + args[0] + ".exe";
        string file = Path.Combine(Path.GetTempPath(), "squadtunes-test-" + args[0] + ".txt"); File.Delete(file);
        if (args[0] == "pair") return Pair(file);
        var p = Tone(); Thread.Sleep(800);
        foreach (var s in AudioSessions.All()) if (s.Pid == p.Id) s.Volume.SetMasterVolume(0.8f, IntPtr.Zero);
        var e = new Engine(file) { Program = Exe, TestWithoutMic = true };
        e.Mixer.MusicGain = 1f;
        e.TestSink = delegate(float[] b, int n) { lock (gate) for (int i = 0; i < n * 2; i++) { sum += b[i] * (double)b[i]; count++; peak = Math.Max(peak, Math.Abs(b[i])); } };
        double expected = 0.002 / Math.Sqrt(2); // friends hear the full sound although the user lowered it to 0.8
        e.Start();
        if (levels) {
        Check("silent before broadcasting", Measure(700, 500) < 1e-7, "");
        e.Broadcasting = true; e.Wake(); double all = Measure(1500, 1500);
        Check("friends hear the program", Math.Abs(all / expected - 1) < 0.05, all / expected);
        e.Hear(0.1f); double low = Measure(1500, 1000);
        Check("lower for me: same level for friends", Math.Abs(low / expected - 1) < 0.05, low / expected);
        Check("lower for me: Windows volume changed", Math.Abs(Volume(p.Id) - 0.1f) < 0.001f, Volume(p.Id));
        lock (gate) peak = 0; float worst = 0; foreach (float v in new[] { 0.02f, 0.9f, 0.05f, 0.6f }) { e.Hear(v); Thread.Sleep(400); }
        lock (gate) worst = peak; Check("moving my volume never makes a loud burst", worst < 0.004f, worst);
        double high = Measure(1200, 1000); Check("louder for me: same level for friends", Math.Abs(high / expected - 1) < 0.05 && Math.Abs(Volume(p.Id) - 0.6f) < 0.001f, high / expected);
        e.OnlyFriends = true; e.Wake(); double only = Measure(1500, 1500);
        Check("only friends: same level for them", Math.Abs(only / expected - 1) < 0.05, only / expected);
        Check("only friends: silent for me", Volume(p.Id) < 0.00015f, Volume(p.Id));
        e.Hear(0.8f); Thread.Sleep(500); Check("my volume waits while only friends hear", Volume(p.Id) < 0.00015f, Volume(p.Id));
        e.OnlyFriends = false; e.Wake(); double back = Measure(1500, 1000);
        Check("back to everyone", Math.Abs(back / expected - 1) < 0.05 && peak < 0.01f, back / expected + " peak " + peak);
        Check("my volume returned", Math.Abs(Volume(p.Id) - 0.8f) < 0.001f, Volume(p.Id));
        e.Broadcasting = false; e.Hear(0.5f); Thread.Sleep(1200); Check("my volume also works without sharing", Math.Abs(Volume(p.Id) - 0.5f) < 0.001f, Volume(p.Id));
        e.Dispose();
        } else {
        e.Broadcasting = true; e.OnlyFriends = true; e.Wake(); Thread.Sleep(1200);
        p.Kill(); p.WaitForExit(); Thread.Sleep(1500); Check("notices that the program closed", !e.ProgramFound, "");
        p = Tone(); double again = Measure(3500, 1000); // the window is not in use here, but the engine is still in its busy first seconds
        Check("reconnects when it reopens", e.ProgramFound && again > expected * 0.9, again / expected);
        // Simulated crash: a second engine only sees the restore file.
        string copy = file + ".crash"; File.Copy(file, copy, true);
        e.Dispose(); Check("volume returned on exit", Volume(p.Id) > 0.5f, Volume(p.Id));
        foreach (var s in AudioSessions.All()) if (s.Pid == p.Id) s.Volume.SetMasterVolume(Whisper.Quiet, IntPtr.Zero);
        var next = new Engine(copy) { TestWithoutMic = true, TestSink = delegate { } }; next.Start(); Thread.Sleep(1000);
        Check("volume returned after a crash", Volume(p.Id) > 0.5f, Volume(p.Id)); next.Dispose(); File.Delete(copy);
        }

        p.Kill(); File.Delete(file);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }
}
