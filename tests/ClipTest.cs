// The sound board without a sound card: the store, loudness, playing, the last seconds, and reading files.
using System;
using System.Drawing;
using System.IO;
using System.Text;
using SquadTunes;

static class ClipTest
{
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static short[] Sine(double hz, double level, double seconds)
    {
        var d = new short[(int)(48000 * seconds) * 2];
        for (int i = 0; i < d.Length; i++) d[i] = (short)(Math.Sin(2 * Math.PI * hz * (i / 2) / 48000) * level * 32767);
        return d;
    }
    static double Rms(short[] d, int from, int to) { double s = 0; for (int i = from; i < to; i++) s += (double)d[i] * d[i]; return Math.Sqrt(s / Math.Max(1, to - from)) / 32768; }
    static double Hz(short[] d) { int n = 0; for (int i = 2; i < d.Length; i += 2) if (d[i - 2] < 0 && d[i] >= 0) n++; return n / (d.Length / 2.0 / 48000); }
    static bool Refused(string file) { try { new MediaFile(file).Dispose(); return false; } catch (IOException) { return true; } }

    static void WriteWave(string file, int rate, int channels, double hz, double seconds)
    {
        using (var w = new BinaryWriter(File.Create(file)))
        {
            int n = (int)(rate * seconds), size = n * channels * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + size); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)channels);
            w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(size);
            for (int i = 0; i < n; i++) for (int c = 0; c < channels; c++) w.Write((short)(Math.Sin(2 * Math.PI * hz * i / rate) * 10000));
        }
    }

    [MTAThread]
    static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "squadtunes-clips-" + Guid.NewGuid().ToString("N"));
        var s = new ClipStore(root); s.Load();
        Check("clips: an empty board opens", s.Items.Count == 0, "");
        var one = new Clip { Name = "וואו\tשורה\n", Key = 65, Picture = 7 }; s.Put(one, Sine(440, 0.3, 1)); s.Put(new Clip { Name = "b" }, Sine(440, 0.3, 0.5));
        var again = new ClipStore(root); again.Load();
        Check("clips: they are there after a restart", again.Items.Count == 2 && again.Items[0].Name == "וואו שורה" && again.Items[0].Key == 65 && again.Items[0].Picture == 7 && again.Sound(again.Items[0]).Length == 96000, again.Items.Count);
        File.AppendAllText(Path.Combine(root, "clips.txt"), "..\\..\\evil\t0\t0\tx\r\nhalf a line\r\n"); again.Load();
        Check("clips: a damaged list is skipped", again.Items.Count == 2, again.Items.Count);
        File.WriteAllBytes(again.SoundPath(again.Items[1]), new byte[60]);
        Check("clips: a damaged sound is refused", again.Sound(again.Items[1]) == null, "");
        again.Remove(again.Items[1]); s.Load();
        Check("clips: deleting removes only that one", s.Items.Count == 1 && Directory.GetFiles(root, "*.wav").Length == 1, "");

        short[] quiet = Sine(440, 0.02, 1), loud = Sine(440, 0.99, 1); ClipSound.Finish(quiet); ClipSound.Finish(loud);
        double q = Rms(quiet, 9600, 80000), l = Rms(loud, 9600, 80000);
        Check("clips: quiet and loud become the same", Math.Abs(q / l - 1) < 0.05 && Math.Abs(l - 0.1) < 0.01, q.ToString("0.000") + " " + l.ToString("0.000"));
        Check("clips: both ends are soft", loud[0] == 0 && Math.Abs((int)loud[loud.Length - 1]) < 60, "");
        var silent = new short[96000]; ClipSound.Finish(silent); Check("clips: silence stays silence", Rms(silent, 0, 96000) == 0, "");

        var v = new ClipVoice(); var o = new float[960];
        Check("clips: silent voice adds nothing", !v.Read(o, 480) && !v.Playing, "");
        var flat = new short[4800]; for (int i = 0; i < flat.Length; i++) flat[i] = 16384;
        v.Start(flat); int blocks = 0; while (v.Read(o, 480)) blocks++;
        Check("clips: plays to the end and stops", blocks >= 5 && blocks <= 6 && !v.Playing, blocks);
        v.Start(Sine(440, 0.3, 5)); v.Read(o, 480); v.Stop(); float jump = 0, last = o[958]; v.Read(o, 480);
        for (int i = 0; i < 480; i++) { jump = Math.Max(jump, Math.Abs(o[2 * i] - last)); last = o[2 * i]; }
        Check("clips: stopping fades without a click", jump < 0.03 && Math.Abs(o[958]) < 0.01 && !v.Read(o, 480), jump);
        v.Start(flat); v.Read(o, 480); v.Start(Sine(440, 0.3, 1)); v.Read(o, 480); v.Read(o, 480); v.Read(o, 480);
        Check("clips: a second one replaces the first", v.Playing && Math.Abs(o[0]) <= 0.31, "");

        var r = new Recent(); Check("last seconds: nothing yet", r.Take() == null, "");
        var block = new float[960]; for (int b = 0; b < 100 * 40; b++) { for (int i = 0; i < 960; i++) block[i] = b < 1000 ? 0.9f : 0.5f; r.Write(block, 480); }
        var kept = r.Take();
        Check("last seconds: exactly the last 30", kept.Length == 30 * 96000 && Math.Abs(kept[0] / 32767f - 0.5f) < 0.001 && Math.Abs(kept[kept.Length - 1] / 32767f - 0.5f) < 0.001, kept.Length / 96000.0);
        Array.Clear(block, 0, 960); for (int b = 0; b < 1000; b++) r.Write(block, 480);
        Check("last seconds: silence at the end is cut", Math.Abs(r.Take().Length / 96000.0 - 20) < 0.1, r.Take().Length / 96000.0);
        r.Forget(); Check("last seconds: forgotten", r.Take() == null, "");

        var m = new Mixer { MusicOn = true, MusicGain = 0.5f, MicOn = false }; float[] music = new float[960], voice = new float[480], clip = new float[960], mixed = new float[960];
        for (int i = 0; i < 960; i++) music[i] = 0.4f;
        for (int i = 0; i < 100; i++) m.Process(music, voice, mixed, 480); float before = mixed[958];
        for (int i = 0; i < 100; i++) m.Process(music, voice, mixed, 480, clip); float under = mixed[958];
        for (int i = 0; i < 200; i++) m.Process(music, voice, mixed, 480); float after = mixed[958];
        Check("the music steps back for a clip and returns", Math.Abs(before - 0.2) < 0.01 && Math.Abs(under - 0.07) < 0.01 && Math.Abs(after - 0.2) < 0.01, before + " " + under + " " + after);
        for (int i = 0; i < 960; i++) clip[i] = 0.9f; m.MusicOn = false; for (int i = 0; i < 100; i++) m.Process(music, voice, mixed, 480, clip);
        Check("a clip never bursts, also with the music off", mixed[958] > 0.3f && mixed[958] <= 0.501f, mixed[958]);

        string wave = Path.Combine(root, "in.wav"); WriteWave(wave, 44100, 1, 1000, 4);
        using (var f = new MediaFile(wave))
        {
            var d = f.Read(1, 2);
            Check("file: length and rate", Math.Abs(f.Duration - 4) < 0.05 && !f.HasVideo && d.Length == 2 * 96000, f.Duration + " " + d.Length);
            Check("file: the tone is unchanged", Math.Abs(Hz(d) - 1000) < 2 && Math.Abs(Rms(d, 0, d.Length) - 10000 / 32768.0 / Math.Sqrt(2)) < 0.005 && d[1000] == d[1001], Hz(d) + " Hz");
            Check("file: the drawing", Math.Abs(f.Peaks(100, null).Length - 400) <= 2 && f.Peaks(1, null).Length == 100, f.Peaks(100, null).Length);
            Check("file: past the end is short, not wrong", f.Read(3.5, 5).Length <= 96000 * 0.51, "");
        }
        string junk = Path.Combine(root, "junk.mp3"); File.WriteAllBytes(junk, new byte[5000]);
        Check("file: junk and missing files are refused", Refused(junk) && Refused(Path.Combine(root, "none.mp4")), "");
        using (var f = new MediaFile(args[0])) // two seconds red with 500 Hz, then two seconds blue with 1000 Hz
        {
            short[] a = f.Read(0.5, 1), b = f.Read(2.5, 1);
            Check("video: the sound of the chosen part", f.HasVideo && Math.Abs(Hz(a) - 500) < 8 && Math.Abs(Hz(b) - 1000) < 8, Hz(a) + " " + Hz(b));
            using (var x = f.Frame(1.85)) using (var y = f.Frame(2.0)) { Color c = x.GetPixel(x.Width / 2, 5), e = y.GetPixel(y.Width / 2, y.Height - 5); Check("video: the picture of the chosen moment", x.Width == 160 && x.Height == 90 && c.R > 180 && c.B < 80 && e.B > 180 && e.R < 80, c + " " + e); }
            Check("video: the sound still reads after a picture", Math.Abs(Hz(f.Read(2.5, 1)) - 1000) < 8, "");
        }
        Directory.Delete(root, true);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
