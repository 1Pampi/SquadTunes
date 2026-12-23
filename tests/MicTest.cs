// Sharing into the user's own microphone, up to the shared file: nothing is installed, and no microphone or output is opened.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using SquadTunes;

static class MicTest
{
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static object Field(object o, string n) { return o.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }
    static byte[] Read(string file) { using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var b = new byte[s.Length]; for (int n = 0; n < b.Length; ) n += s.Read(b, n, b.Length - n); return b; } }
    static double Level(byte[] b) { double sum = 0; int n = (b.Length - 4096) / 4; for (int i = 0; i < n; i++) { float v = BitConverter.ToSingle(b, 4096 + i * 4); sum += v * (double)v; } return Math.Sqrt(sum / n); }

    [MTAThread]
    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "squadtunes-mic-" + Process.GetCurrentProcess().Id), file = Path.Combine(root, "SquadTunes\\ring-v1.bin");
        Environment.SetEnvironmentVariable("ProgramData", root);
        Check("without the component there is no link", MicLink.Open() == null, "");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllBytes(file, new byte[100]);
        Check("a blocked microphone is recognized", Engine.IsGraphError(unchecked((int)0x887C003A)) && !Engine.IsGraphError(unchecked((int)0x8889000A)) && !Engine.IsGraphError(unchecked((int)0x80070005)), "");
        Check("a damaged file is refused", MicLink.Open() == null, "");
        var empty = new byte[4096 + 32768 * 8];
        int[] header = { 0x4E555453, 1, 4096, 48000, 2, 32768 };
        for (int i = 0; i < header.Length; i++) BitConverter.GetBytes(header[i]).CopyTo(empty, i * 4);
        File.WriteAllBytes(file, empty);

        using (var tone = Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tone-mic.exe"), "40") { UseShellExecute = false }))
        {
            Thread.Sleep(800);
            var e = new Engine(Path.Combine(root, "restore.txt")) { Program = "tone-mic.exe", OnlyFriends = true, KeepDevices = false, TestWithoutRoutes = true, TestWithoutMic = true, Broadcasting = true };
            e.Mixer.MusicGain = 1f;
            e.Start(); Thread.Sleep(3000);
            Check("the engine uses the microphone component", e.InMic && e.CableFound && e.OutputWorking && e.MicWorking, e.LastError);
            Check("no output and no microphone is opened", Field(e, "output") == null && Field(e, "mic") == null, "");
            var a = Read(file); Thread.Sleep(1000); var b = Read(file);
            long sent = BitConverter.ToInt64(b, 64) - BitConverter.ToInt64(a, 64);
            Check("one second of sound per second", Math.Abs(sent - 48000) < 3000, sent);
            Check("the music arrives at full level", Math.Abs(Level(b) / (0.002 / Math.Sqrt(2)) - 1) < 0.05, Level(b));
            Check("sending is announced", BitConverter.ToInt32(b, 80) == 1 && BitConverter.ToSingle(b, 92) == 1f, "");
            e.Broadcasting = false; e.Wake(); Thread.Sleep(2500);
            a = Read(file); Thread.Sleep(300); b = Read(file);
            Check("stopping really stops", BitConverter.ToInt32(b, 80) == 0 && BitConverter.ToInt64(a, 64) == BitConverter.ToInt64(b, 64), "");
            e.Dispose(); tone.Kill();
        }
        Directory.Delete(root, true);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
