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

    [MTAThread]
    static int Main(string[] args)
    {
        bool levels = args[0] == "levels"; Exe = "tone-" + args[0] + ".exe";
        string file = Path.Combine(Path.GetTempPath(), "squadtunes-test-" + args[0] + ".txt"); File.Delete(file);
        var p = Tone(); Thread.Sleep(800);
        foreach (var s in AudioSessions.All()) if (s.Pid == p.Id) s.Volume.SetMasterVolume(0.8f, IntPtr.Zero);
        var e = new Engine(file) { Program = Exe, TestWithoutMic = true };
        e.Mixer.MusicGain = 1f;
        e.TestSink = delegate(float[] b, int n) { lock (gate) for (int i = 0; i < n * 2; i++) { sum += b[i] * (double)b[i]; count++; peak = Math.Max(peak, Math.Abs(b[i])); } };
        double expected = 0.002 / Math.Sqrt(2) * 0.8;
        e.Start();
        if (levels) {
        Check("silent before broadcasting", Measure(700, 500) < 1e-7, "");
        e.Broadcasting = true; e.Wake(); double all = Measure(1500, 1500);
        Check("friends hear the program", Math.Abs(all / expected - 1) < 0.05, all / expected);
        e.OnlyFriends = true; e.Wake(); double only = Measure(1500, 1500);
        Check("only friends: same level for them", Math.Abs(only / expected - 1) < 0.05, only / expected);
        Check("only friends: silent for me", Volume(p.Id) < 0.00015f, Volume(p.Id));
        e.OnlyFriends = false; e.Wake(); double back = Measure(1500, 1000);
        Check("back to everyone", Math.Abs(back / expected - 1) < 0.05 && peak < 0.01f, back / expected + " peak " + peak);
        Check("my volume returned", Math.Abs(Volume(p.Id) - 0.8f) < 0.001f, Volume(p.Id));
        e.Dispose();
        } else {
        e.Broadcasting = true; e.OnlyFriends = true; e.Wake(); Thread.Sleep(1200);
        p.Kill(); p.WaitForExit(); Thread.Sleep(1500); Check("notices that the program closed", !e.ProgramFound, "");
        p = Tone(); double again = Measure(3500, 1000);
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
