using System;
using SquadTunes;

static class Tests
{
    static int failed;
    static void Check(string name, bool ok, object info) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  [" + info + "]"); if (!ok) failed++; }
    static float Peak(float[] b, int n) { float p = 0; for (int i = 0; i < n; i++) p = Math.Max(p, Math.Abs(b[i])); return p; }

    static int Main()
    {
        Drift(1.0002); Drift(0.9998); Gap(); Overflow();
        Limiter(); Ducking(); MicAlways(); BadSamples(); Comp(); IniRoundTrip(); Hot(); Guarding(); Watching(); Lists();
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }

    // Ten minutes with mismatched clocks: no dropouts, delay stays near the target, clean tone.
    static void Drift(double speed)
    {
        var d = new DriftBuffer(1, 1200); var w = new float[600]; var r = new float[480];
        double ph = 0, owed = 0; int gaps = 0; long maxFill = 0; float jump = 0, last = 0;
        for (int k = 0; k < 60000; k++)
        {
            owed += 480 * speed; int n = (int)owed; owed -= n;
            for (int i = 0; i < n; i++) { w[i] = (float)Math.Sin(ph); ph += 2 * Math.PI * 440 / 48000; }
            d.Write(w, n);
            bool ok = d.Read(r, 480);
            if (k > 10) { if (!ok) gaps++; maxFill = Math.Max(maxFill, d.Fill); for (int i = 0; i < 480; i++) { jump = Math.Max(jump, Math.Abs(r[i] - last)); last = r[i]; } }
            else last = r[479];
        }
        Check("drift " + speed, gaps == 0 && maxFill < 1800 && jump < 0.06, "gaps " + gaps + " fill " + maxFill + " jump " + jump);
    }
    static void Gap()
    {
        var d = new DriftBuffer(2, 960); var b = new float[960]; var r = new float[960];
        r[0] = 9; bool ok = d.Read(r, 480); Check("empty source gives silence", !ok && Peak(r, 960) == 0, ok);
        for (int i = 0; i < 4; i++) d.Write(b, 480);
        Check("recovers after a gap", d.Read(r, 480), d.Fill);
    }
    static void Overflow()
    {
        var d = new DriftBuffer(1, 960); var b = new float[480]; for (int i = 0; i < 500; i++) d.Write(b, 480);
        Check("stalled reader does not build delay", d.Fill <= 960 * 4, d.Fill);
    }
    static Mixer Run(Mixer m, float app, float mic, int blocks, float[] o)
    {
        var a = new float[960]; var v = new float[480];
        for (int k = 0; k < blocks; k++) { for (int i = 0; i < 960; i++) a[i] = app; for (int i = 0; i < 480; i++) v[i] = i % 2 == 0 ? mic : -mic; m.Process(a, v, o, 480); }
        return m;
    }
    static void Limiter()
    {
        var o = new float[960]; var m = new Mixer { MusicOn = true, MusicGain = 1 };
        float worst = 0; for (int k = 0; k < 100; k++) { Run(m, k % 7 == 0 ? 30f : 0.01f, 0, 1, o); worst = Math.Max(worst, Peak(o, 960)); }
        Check("music never exceeds its ceiling", worst <= Mixer.MusicCeiling + 1e-4, worst);
        m.MicGain = 2; Run(m, 30f, 1f, 50, o); Check("total never clips", Peak(o, 960) <= 0.981f, Peak(o, 960));
    }
    static void Ducking()
    {
        var o = new float[960]; var m = new Mixer { MusicOn = true, MusicGain = 1 };
        Run(m, 0.2f, 0.0005f, 200, o); float before = m.MusicLevel; Check("room noise is not speech", !m.Speaking, before);
        Run(m, 0.2f, 0.1f, 50, o); Check("music lowers while speaking", m.MusicLevel < before * 0.4f, m.MusicLevel);
        Run(m, 0.2f, 0.0005f, 300, o); Check("music returns after speaking", m.MusicLevel > before * 0.95f, m.MusicLevel);
    }
    static void MicAlways()
    {
        var o = new float[960]; var m = new Mixer(); Run(m, 0.3f, 0.1f, 100, o);
        Check("microphone passes when music is off", Math.Abs(Peak(o, 960) - 0.1f) < 0.001f, Peak(o, 960));
        m.MicOn = false; Run(m, 0.3f, 0.1f, 100, o); Check("muted microphone is silent", Peak(o, 960) < 1e-4, Peak(o, 960));
    }
    static void BadSamples()
    {
        var o = new float[960]; var m = new Mixer { MusicOn = true }; Run(m, float.NaN, float.NaN, 5, o); Run(m, 0.1f, 0.1f, 100, o);
        Check("survives broken samples", Peak(o, 960) > 0.05f && Peak(o, 960) < 1, Peak(o, 960));
    }
    static void Comp()
    {
        var q = new[] { 0.00005f, -0.0001f }; Whisper.Compensate(q, 2, 10000); Check("quiet copy is raised back", Math.Abs(q[1] + 1) < 1e-3, q[1]);
        var l = new[] { 0.00005f, 0.5f }; Whisper.Compensate(l, 2, 10000); Check("normal audio is never boosted", l[1] == 0.5f, l[1]);
    }
    static void IniRoundTrip()
    {
        string f = System.IO.Path.GetTempFileName();
        var s = new Settings(f) { Program = "chrome.exe", MusicVolume = 0.37f, OnlyFriends = true, English = true, ClipWho = 2, ClipVolume = 0.4f, X = 3, Y = 4, Wide = 900, High = 700, Full = true, Theme = 2 }; s.Keys[0] = 0x70; s.Keys[5] = 0x71; s.Save();
        var t = new Settings(f); t.Load();
        Check("settings round trip", t.Program == "chrome.exe" && Math.Abs(t.MusicVolume - 0.37f) < 1e-5 && t.OnlyFriends && t.English && t.Keys[0] == 0x70 && t.Keys[5] == 0x71 && t.ClipWho == 2 && t.Wide == 900 && t.High == 700 && t.Full && t.Theme == 2 && Math.Abs(t.ClipVolume - 0.4f) < 1e-5, t.Program);
        System.IO.File.WriteAllText(f, "music=banana\nmic=99\nkey0=\n=\n???"); t = new Settings(f); t.Load();
        Check("damaged settings file is safe", t.MusicVolume <= 1, t.MusicVolume);
        System.IO.File.WriteAllText(f, "mic=0\nkey4=458797\nmusic=0.25"); t = new Settings(f); t.Load();
        Check("settings of older versions still load", t.MusicVolume == 0.25f && t.Keys[4] == Settings.DefaultKeys()[4], t.MusicVolume);
        System.IO.File.Delete(f);
    }
    static void Watching()
    {
        var w = new KeyWatcher(2);
        Check("shortcut: key held while choosing does not fire", !w.Step(0, true, true, 0) && !w.Step(0, true, true, 5000), "");
        w.Step(0, false, false, 5030); w.Step(1, false, false, 5030);
        Check("shortcut: fires once per press", w.Step(0, true, false, 5060) && !w.Step(0, true, false, 5090) && !w.Step(0, true, false, 9000), "");
        Check("shortcut: volume repeats while held", w.Step(1, true, true, 5060) && !w.Step(1, true, true, 5300) && w.Step(1, true, true, 5470) && !w.Step(1, true, true, 5500) && w.Step(1, true, true, 5570), "");
        Check("shortcut: single keys and mouse are only watched", KeyWatcher.MustWatch(0x4D) && KeyWatcher.MustWatch(5) && KeyWatcher.MustWatch(0x20005) && !KeyWatcher.MustWatch(0x60024) && !KeyWatcher.MustWatch(0), "");
        Check("games: known by their folder", Games.IsGame(@"D:\SteamLibrary\steamapps\common\Game\cs2.exe") && Games.IsGame(@"C:\Users\me\AppData\Local\Roblox\Versions\v1\RobloxPlayerBeta.exe") && Games.IsGame(@"C:\Riot Games\VALORANT\live\VALORANT.exe"), "");
        Check("games: browsers, calls and launchers are not games", !Games.IsGame(@"C:\Program Files\Google\Chrome\Application\chrome.exe") && !Games.IsGame(@"C:\Users\me\AppData\Roaming\Zoom\bin\Zoom.exe") && !Games.IsGame(@"C:\Program Files (x86)\Steam\steam.exe") && !Games.IsGame(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\EpicGamesLauncher.exe") && !Games.IsGame(null), "");
        Check("shortcut: names", Settings.KeyText(5) == "Mouse 4" && Settings.KeyText(0x61) == "Num 1" && Settings.KeyText(0x4D) == "M" && Settings.KeyText(0x31) == "1" && Settings.KeyText(0x700BB) == "Ctrl + Alt + Shift + =", Settings.KeyText(0x700BB));
    }
    static void Lists()
    {
        string s = Settings.Switch(Settings.Switch("", "a.exe"), "b.exe");
        Check("lists: add and remove programs", s == "a.exe;b.exe" && Settings.Switch(s, "a.exe") == "b.exe" && Settings.Switch("b.exe", "b.exe") == "" && Settings.Has(s, "b.exe") && !Settings.Has(s, "b"), s);
        string f = System.IO.Path.GetTempFileName(); new Settings(f) { Program = s, Targets = "", X = -5, Y = 7 }.Save(); var t = new Settings(f); t.Load(); System.IO.File.Delete(f);
        Check("lists: saved, also when empty", t.Program == s && t.Targets == "" && t.X == -5 && t.Y == 7, "");
    }
    static void Guarding()
    {
        var g = new DeviceGuard(); var real = new System.Collections.Generic.List<string> { "headset", "speakers" };
        Check("guard: unknown choice is left to the user", g.Check(0, "cable", real) == null, "");
        Check("guard: never touches a real device", g.Check(0, "headset", real) == null, "");
        Check("guard: brings the headset back", g.Check(0, "cable", real) == "headset", "");
        g.Check(0, "speakers", real); Check("guard: follows the user's own change", g.Check(0, "cable", real) == "speakers", "");
        real.Remove("speakers"); Check("guard: unplugged device falls back", g.Check(0, "cable", real) == "headset", "");
        real.Clear(); Check("guard: nothing to restore", g.Check(0, "cable", real) == null && g.Check(0, null, real) == null, "");
    }
    static void Hot()
    {
        Check("hotkey text", Settings.KeyText((int)(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.PageUp)) == "Ctrl + Alt + PageUp", Settings.KeyText(0x60000 | 33));
    }
}
