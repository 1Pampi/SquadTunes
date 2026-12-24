// fit.exe folder dark|light scale [pictures]. Opens the window off the screen (never takes focus) in many sizes, both languages and both looks: nothing may overlap, leave its page or be cut.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SquadTunes;

static class FitTest
{
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int what);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Pump(int ms) { var s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } }
    static object Field(object o, string n) { return o.GetType().GetField(n, Any).GetValue(o); }
    static object Call(object o, string m, params object[] a) { return o.GetType().GetMethod(m, Any | BindingFlags.DeclaredOnly).Invoke(o, a); }
    static int bad, seen;
    static void Bad(string s) { bad++; Console.WriteLine("FAIL " + s); }

    static void Look(Control parent, string where)
    {
        var all = new List<Control>(); foreach (Control c in parent.Controls) if (c.Visible) all.Add(c);
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i]; seen++;
            if (a.Width < 8 || a.Height < 8) Bad(where + ": too small " + a.GetType().Name + " " + a.Text + " " + a.Bounds);
            if (a.Left < 0 || a.Right > parent.ClientSize.Width + 1) Bad(where + ": outside " + a.GetType().Name + " " + a.Text + " " + a.Bounds + " in " + parent.ClientSize);
            if (!(parent is ScrollableControl && ((ScrollableControl)parent).AutoScroll) && a.Bottom > parent.ClientSize.Height + 1) Bad(where + ": below " + a.GetType().Name + " " + a.Text + " " + a.Bounds + " in " + parent.ClientSize);
            for (int j = i + 1; j < all.Count; j++) { var r = Rectangle.Intersect(a.Bounds, all[j].Bounds); if (r.Width > 1 && r.Height > 1) Bad(where + ": overlap " + a.GetType().Name + " " + a.Text + a.Bounds + " / " + all[j].GetType().Name + " " + all[j].Text + all[j].Bounds); }
            var button = a as FlatButton;
            if (button != null && TextRenderer.MeasureText(a.Text, a.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width > a.Width) Bad(where + ": text cut " + a.Text);
            if (a.Controls.Count > 0) Look(a, where);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        string dir = args[0]; Directory.CreateDirectory(dir);
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string ini = Path.Combine(dir, "fit.ini"), clips = Path.Combine(dir, "clips"); File.Delete(ini);
        var set = new Settings(ini) { Program = "spotify.exe;chrome.exe", Theme = 1 };
        using (var e = new Engine(Path.Combine(dir, "fit-restore.txt")) { TestWithoutRoutes = true })
        {
            var f = new MainForm(set, e, false) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, -4000), ShowInTaskbar = false, MaximumSize = new Size(9000, 9000) };
            SquadTunes.Look.Scale = float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture); // the scale of the screen
            // Clips that exist only in this test, and never the user's own.
            var store = (ClipStore)Field(f, "clips"); store.Items.Clear();
            foreach (string n in new[] { "ניצחון!", "צחוק", "בום", "Airhorn", "כל הכבוד", "Drum roll", "GG", "עוד פעם", "Sad violin", "לא נכון", "Applause", "סוף" }) store.Items.Add(new Clip { Id = "x" + store.Items.Count, Name = n });
            ShowWindow(f.Handle, 8);
            ((System.Windows.Forms.Timer)Field(f, "listTimer")).Interval = 1000000;
            var a = new List<ProgramInfo>(); var b = new List<ProgramInfo>();
            foreach (string x in new[] { "spotify.exe", "chrome.exe", "opera.exe", "firefox.exe", "steam.exe", "vlc.exe" }) a.Add(new ProgramInfo { Exe = x, Name = Programs.NiceName(x), Pid = 1, Playing = a.Count < 2 });
            foreach (string x in new[] { "cs2.exe", "discord.exe" }) b.Add(new ProgramInfo { Exe = x, Name = Programs.NiceName(x), Pid = 1 });
            int[][] sizes = { new[] { 760, 580 }, new[] { 944, 1001 }, new[] { 944, 477 }, new[] { 624, 1001 }, new[] { 464, 1001 }, new[] { 410, 700 }, new[] { 410, 360 }, new[] { 720, 487 }, new[] { 719, 900 }, new[] { 1904, 1001 }, new[] { 3424, 1361 } };
            foreach (int look in args[1] == "dark" ? new[] { 1 } : new[] { 2 })
                foreach (bool english in new[] { false, true })
                {
                    set.Theme = look; set.English = english; Call(f, "UseLook"); Call(f, "Build"); Pump(50);
                    foreach (int[] s in sizes)
                    {
                        f.ClientSize = new Size(SquadTunes.Look.S(s[0]), SquadTunes.Look.S(s[1])); Pump(20);
                        if (f.ClientSize.Width != SquadTunes.Look.S(s[0])) Console.WriteLine("note: the window became " + f.ClientSize);
                        foreach (string p in new[] { "main", "options", "phone", "help", "board", "editor" })
                        {
                            if (p == "editor") { var d = Activator.CreateInstance(typeof(MainForm).GetNestedType("Draft", BindingFlags.NonPublic)); d.GetType().GetField("Name").SetValue(d, "Clip"); d.GetType().GetField("Old").SetValue(d, store.Items[0]); d.GetType().GetField("Video").SetValue(d, true); d.GetType().GetField("Length").SetValue(d, 20.0); d.GetType().GetField("To").SetValue(d, 15.0); d.GetType().GetField("Peaks").SetValue(d, new float[4000]); Call(f, "StartDraft", d); }
                            var page = (Panel)Field(f, p); Call(f, "Page", page);
                            Call(f, "Show", Field(f, "programs"), new List<ProgramInfo>(a), set.Program); Call(f, "Show", Field(f, "voices"), new List<ProgramInfo>(b), set.Targets);
                            Pump(15);
                            string name = p + "-" + s[0] + "x" + s[1] + (english ? "-en" : "-he") + (look == 1 ? "-dark" : "-light");
                            if (page.HorizontalScroll.Visible || page.AutoScrollPosition.X != 0) Bad(name + ": scrolls sideways");
                            Look(page, name);
                            if (args.Length > 3) using (var pic = new Bitmap(page.Width, page.Height)) { page.DrawToBitmap(pic, new Rectangle(0, 0, page.Width, page.Height)); pic.Save(Path.Combine(dir, name + ".png")); }
                        }
                    }
                }
            // The size and the place come back the next time.
            f.ClientSize = new Size(900, 700); Call(f, "KeepPlace"); set.Save();
            var again = new Settings(ini); again.Load();
            if (again.Wide != f.Width || again.High != f.Height || again.Theme != set.Theme) Bad("size is not remembered: " + again.Wide + " " + again.High);
            // Windows offers its places beside other windows only to a window with these two.
            if ((GetWindowLong(f.Handle, -16) & 0x50000) != 0x50000) Bad("the window can't be placed by Windows");
            // Windows says that a setting changed: the look follows, on the page that is open.
            Call(f, "Page", Field(f, "board"));
            set.Theme = 0;
            bool dark = (bool)typeof(MainForm).GetMethod("SystemIsDark", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            SquadTunes.Look.Use(!dark); SendMessage(f.Handle, 0x1A, IntPtr.Zero, IntPtr.Zero); Pump(300);
            if (SquadTunes.Look.Dark != dark || ((Panel)Field(f, "main")).BackColor != SquadTunes.Look.Back || !((Panel)Field(f, "board")).Visible) Bad("the look does not follow Windows");
            if (Environment.GetEnvironmentVariable("CI") == "true") // seen on the screen, so only on a test machine
            {
                Console.WriteLine("whole screen"); f.WindowState = FormWindowState.Maximized; Pump(200); Console.WriteLine("minimized"); f.WindowState = FormWindowState.Minimized; Pump(200); Console.WriteLine("back"); Call(f, "ShowUp"); Pump(200);
                if (f.WindowState != FormWindowState.Maximized) Bad("a whole-screen window came back as " + f.WindowState);
                Call(f, "KeepPlace"); if (!set.Full || set.Wide != f.RestoreBounds.Width) Bad("the whole screen is not remembered");
                f.WindowState = FormWindowState.Normal; Pump(100);
            }
            var watch = Stopwatch.StartNew(); for (int i = 0; i < 50; i++) f.ClientSize = new Size(800 + i * 4, 700); Console.WriteLine("one step of dragging the edge: " + watch.ElapsedMilliseconds / 50.0 + " ms");
        }
        Console.WriteLine((bad == 0 ? "PASS" : "FAIL") + " the window fits every size: " + seen + " controls looked at, scale " + args[2] + ", " + bad + " problems");
        Environment.Exit(bad == 0 ? 0 : 1); return 0;
    }
}
