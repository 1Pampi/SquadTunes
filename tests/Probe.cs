// Real-device probe: plays a nearly inaudible tone in a child process and captures only that process.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using SquadTunes;

static class Probe
{
    const float Amp = 0.002f;
    [MTAThread]
    static int Main(string[] a)
    {
        if (a.Length > 0) { Tone(int.Parse(a[0])); return 0; }
        using (var p = Process.Start(new ProcessStartInfo(typeof(Probe).Assembly.Location, "14") { UseShellExecute = false }))
        {
            Thread.Sleep(1000);
            Console.WriteLine("full volume : " + Level(p.Id));
            Set(p.Id, 1f, true);      Console.WriteLine("muted       : " + Level(p.Id));
            Set(p.Id, 0.001f, false); double q = Level(p.Id);
            Console.WriteLine("volume 0.001: " + q + "  x1000 = " + q * 1000);
            Set(p.Id, 1f, false);     Console.WriteLine("restored    : " + Level(p.Id));
            p.WaitForExit();
        }
        return 0;
    }
    static void Set(int pid, float v, bool mute)
    {
        IMMDevice d; Wasapi.CreateEnumerator().GetDefaultAudioEndpoint(0, 0, out d);
        Guid iid = typeof(IAudioSessionManager2).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o);
        IAudioSessionEnumerator e; ((IAudioSessionManager2)o).GetSessionEnumerator(out e);
        int n; e.GetCount(out n);
        for (int i = 0; i < n; i++)
        {
            object s; e.GetSession(i, out s); uint id; ((IAudioSessionControl2)s).GetProcessId(out id);
            if (id == pid) { ((ISimpleAudioVolume)s).SetMasterVolume(v, IntPtr.Zero); ((ISimpleAudioVolume)s).SetMute(mute, IntPtr.Zero); }
        }
        Thread.Sleep(200);
    }
    static double Level(int pid)
    {
        var ev = new AutoResetEvent(false);
        var c = Wasapi.OpenProcessLoopback(pid, ev); var cap = Wasapi.Service<IAudioCaptureClient>(c);
        c.Start(); double sum = 0; long count = 0; var buf = new float[96000]; var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1200)
        {
            ev.WaitOne(100); uint next; cap.GetNextPacketSize(out next);
            while (next > 0)
            {
                IntPtr p; uint f, fl; cap.GetBuffer(out p, out f, out fl, IntPtr.Zero, IntPtr.Zero);
                Marshal.Copy(p, buf, 0, (int)f * 2); cap.ReleaseBuffer(f);
                if (sw.ElapsedMilliseconds > 300) { for (int i = 0; i < f * 2; i++) sum += buf[i] * (double)buf[i]; count += f * 2; }
                cap.GetNextPacketSize(out next);
            }
        }
        c.Stop(); return count == 0 ? -1 : Math.Sqrt(sum / count);
    }
    static void Tone(int seconds)
    {
        IMMDevice d; Wasapi.CreateEnumerator().GetDefaultAudioEndpoint(0, 0, out d);
        var ev = new AutoResetEvent(false); var c = Wasapi.OpenDevice(d, 2, ev); var r = Wasapi.Service<IAudioRenderClient>(c);
        uint size; c.GetBufferSize(out size); var b = new float[size * 2]; double ph = 0; c.Start(); var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            ev.WaitOne(100); uint pad; c.GetCurrentPadding(out pad); uint n = size - pad; if (n == 0) continue;
            for (int i = 0; i < n; i++) { b[2 * i] = b[2 * i + 1] = Amp * (float)Math.Sin(ph); ph += 2 * Math.PI * 440 / 48000; }
            IntPtr p; r.GetBuffer(n, out p); Marshal.Copy(b, 0, p, (int)n * 2); r.ReleaseBuffer(n, 0);
        }
        c.Stop();
    }
}
