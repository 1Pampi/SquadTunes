// Needs VB-CABLE. Sends a near-silent tone through the real virtual microphone and listens the way Discord would.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SquadTunes;

static class CableTest
{
    [MTAThread]
    static int Main()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory, file = Path.Combine(Path.GetTempPath(), "squadtunes-cable.txt");
        var p = Process.Start(new ProcessStartInfo(Path.Combine(dir, "tone-cable.exe"), "40") { UseShellExecute = false });
        var e = new Engine(file) { Program = "tone-cable.exe" };
        e.Mixer.MusicGain = 1; e.Mixer.Duck = false; e.Mixer.MicOn = false;
        e.Start(); Thread.Sleep(1500);
        double off = Listen(1500);
        e.Broadcasting = true; e.Wake(); Thread.Sleep(2500); double on = Listen(2000);
        e.OnlyFriends = true; e.Wake(); Thread.Sleep(1500); double only = Listen(2000);
        double expected = 0.002 / Math.Sqrt(2);
        bool a = off < 1e-5, b = Math.Abs(on / expected - 1) < 0.1, c = Math.Abs(only / expected - 1) < 0.1;
        Console.WriteLine((a ? "PASS" : "FAIL") + " silent when off [" + off + "]");
        Console.WriteLine((b ? "PASS" : "FAIL") + " program arrives at the virtual microphone [" + on / expected + "]");
        Console.WriteLine((c ? "PASS" : "FAIL") + " same in only-friends mode [" + only / expected + "]");
        Console.WriteLine("real microphone opened: " + e.MicWorking + ", speaker is cable: " + e.SpeakerIsCable);
        var me = Process.GetCurrentProcess();
        var t = me.TotalProcessorTime; Thread.Sleep(10000); me.Refresh();
        Console.WriteLine("engine with microphone + cable: cpu {0:F3}%", (me.TotalProcessorTime - t).TotalSeconds / 10 / Environment.ProcessorCount * 100);
        e.Dispose(); p.Kill(); File.Delete(file);
        return a && b && c ? 0 : 1;
    }

    static double Listen(int ms)
    {
        IMMDeviceCollection list; Wasapi.CreateEnumerator().EnumAudioEndpoints(1, 1, out list);
        uint n; list.GetCount(out n); IMMDevice cable = null;
        for (uint i = 0; i < n; i++) { IMMDevice d; list.Item(i, out d); if (Engine.IsCable(Wasapi.FriendlyName(d))) cable = d; }
        var ev = new AutoResetEvent(false); var c = Wasapi.OpenDevice(cable, 2, ev); var cap = Wasapi.Service<IAudioCaptureClient>(c);
        var b = new float[96000]; double sum = 0; long count = 0; c.Start(); var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            ev.WaitOne(100); uint next; cap.GetNextPacketSize(out next);
            while (next > 0)
            {
                IntPtr q; uint f, fl; cap.GetBuffer(out q, out f, out fl, IntPtr.Zero, IntPtr.Zero);
                Marshal.Copy(q, b, 0, (int)f * 2); cap.ReleaseBuffer(f);
                if (sw.ElapsedMilliseconds > 300) { for (int i = 0; i < f * 2; i++) sum += b[i] * (double)b[i]; count += f * 2; }
                cap.GetNextPacketSize(out next);
            }
        }
        c.Stop(); return Math.Sqrt(sum / Math.Max(1, count));
    }
}
