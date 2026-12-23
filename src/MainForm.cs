using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SquadTunes
{
    sealed class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr w, int msg, IntPtr wp, IntPtr lp, int flags, int ms, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr w, int index);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr w, string app, string ids);

        const string CableUrl = "https://vb-audio.com/Cable/";
        const int W = 400, H = 640, M = 20;

        readonly Settings settings;
        readonly Engine engine;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer meterTimer = new System.Windows.Forms.Timer { Interval = 66 };
        readonly System.Windows.Forms.Timer listTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer { Interval = 800 };
        readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
        readonly Icon iconIdle = LoadIcon("app.ico", SystemInformation.SmallIconSize), iconLive = LoadIcon("live.ico", SystemInformation.SmallIconSize);
        readonly bool[] keyTaken = new bool[5];

        Panel main, options;
        Label2 status, musicValue, micValue;
        ProgramList programs;
        Choice everyone, friends;
        Slider musicSlider, micSlider;
        Toggle micToggle;
        FlatButton power;
        FlatButton[] keyButtons;
        int capturing = -1;
        bool listing, quitting, startHidden, building;

        string T(string he, string en) { return settings.English ? en : he; }

        public MainForm(Settings settings, Engine engine, bool hidden)
        {
            this.settings = settings; this.engine = engine; startHidden = hidden;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Look.Scale = g.DpiX / 96f;
            Text = "SquadTunes"; BackColor = Look.Back; ForeColor = Look.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Look.S(W), Look.S(H)); StartPosition = FormStartPosition.CenterScreen; KeyPreview = true; Icon = LoadIcon("app.ico", SystemInformation.IconSize);
            Build();
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowUp(); };
            meterTimer.Tick += delegate { RefreshStatus(); };
            listTimer.Tick += delegate { RefreshPrograms(); };
            saveTimer.Tick += delegate { saveTimer.Stop(); settings.Save(); };
            IntPtr force = Handle; // hotkeys must work even when starting hidden
            RegisterKeys();
            if (settings.AutoBroadcast && settings.Program != "") SetLive(true, false);
            RefreshStatus();
        }

        // ---- layout -------------------------------------------------------

        T1 Put<T1>(Control parent, T1 c, float x, float y, float w, float h, float font, bool bold) where T1 : Control
        {
            int px = Look.Rtl ? parent.Width - Look.S(x + w) : Look.S(x);
            c.SetBounds(px, Look.S(y), Look.S(w), Look.S(h));
            c.Font = Look.Font(font, bold);
            parent.Controls.Add(c);
            return c;
        }

        void Build()
        {
            building = true;
            Look.Rtl = !settings.English;
            RightToLeft = Look.Rtl ? RightToLeft.Yes : RightToLeft.No;
            bool showOptions = options != null && options.Visible;
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            main = new Panel { Bounds = ClientRectangle, BackColor = Look.Back };
            options = new Panel { Bounds = ClientRectangle, BackColor = Look.Back, Visible = showOptions };
            main.Visible = !showOptions;
            Controls.Add(main); Controls.Add(options);
            BuildMain(); BuildOptions(); BuildTray();
            building = false;
            Push();
            RefreshStatus();
            RefreshPrograms();
        }

        void BuildMain()
        {
            Put(main, new PictureBox { SizeMode = PictureBoxSizeMode.StretchImage, Image = Logo(), AccessibleName = "SquadTunes" }, M, 14, 32, 32, 14, false);
            Put(main, new Label2 { Text = "SquadTunes" }, M + 42, 14, 180, 32, 21, true);
            var gear = Put(main, new FlatButton { Text = T("אפשרויות", "Options") }, W - M - 100, 14, 100, 32, 13, false);
            gear.Click += delegate { Page(true); };
            status = Put(main, new Label2 { ForeColor = Look.Dim }, M, 50, W - 2 * M, 24, 14, false);

            var card = Put(main, new Card(), M, 84, W - 2 * M, 206, 14, false);
            Put(card, new Label2 { Text = T("איזו תוכנה לשדר?", "Which program to share?"), ForeColor = Look.Dim }, 14, 8, 330, 24, 13, false);
            programs = Put(card, new ProgramList { ItemHeight = Look.S(34), PlayingText = T("מנגן", "Playing"), IconOf = IconOf,
                AccessibleName = T("איזו תוכנה לשדר?", "Which program to share?") }, 6, 34, W - 2 * M - 12, 164, 14, false);
            SetWindowTheme(programs.Handle, "DarkMode_Explorer", null);
            programs.SelectedIndexChanged += delegate
            {
                var p = programs.SelectedItem as ProgramInfo;
                if (building || p == null || p.Exe == settings.Program) return;
                settings.Program = p.Exe; Push();
            };

            var who = Put(main, new Card(), M, 302, W - 2 * M, 44, 14, false);
            everyone = Put(who, new Choice { Text = T("כולם שומעים", "Everyone hears"), Checked = !settings.OnlyFriends }, 5, 5, 174, 34, 14, true);
            friends = Put(who, new Choice { Text = T("רק החברים", "Only friends"), Checked = settings.OnlyFriends }, 181, 5, 174, 34, 14, true);
            friends.CheckedChanged += delegate { if (building || settings.OnlyFriends == friends.Checked) return; settings.OnlyFriends = friends.Checked; Push(); };

            var vol = Put(main, new Card(), M, 358, W - 2 * M, 152, 14, false);
            Put(vol, new Label2 { Text = T("מוזיקה לחברים", "Music to friends") }, 14, 10, 230, 24, 14, false);
            musicValue = Put(vol, new Label2 { ForeColor = Look.Dim, Center = true }, 290, 10, 60, 24, 14, false);
            musicSlider = Put(vol, new Slider { Max = 1f, Value = settings.MusicVolume, AccessibleName = T("מוזיקה לחברים", "Music to friends") }, 6, 36, 348, 28, 14, false);
            musicSlider.Changed += delegate { settings.MusicVolume = musicSlider.Value; Push(); };
            micToggle = Put(vol, new Toggle { Text = T("המיקרופון שלי", "My microphone"), Checked = engine.Mixer.MicOn }, 10, 80, 270, 28, 14, false);
            micToggle.CheckedChanged += delegate { engine.Mixer.MicOn = micToggle.Checked; };
            micValue = Put(vol, new Label2 { ForeColor = Look.Dim, Center = true }, 290, 82, 60, 24, 14, false);
            micSlider = Put(vol, new Slider { Max = 2f, Value = settings.MicVolume, AccessibleName = T("עוצמת המיקרופון", "Microphone volume") }, 6, 112, 348, 28, 14, false);
            micSlider.Changed += delegate { settings.MicVolume = micSlider.Value; Push(); };

            power = Put(main, new FlatButton { Corner = 12 }, M, 526, W - 2 * M, 60, 18, true);
            power.Click += delegate
            {
                if (engine.Checked && !engine.CableFound) OpenUrl(CableUrl); else if (engine.SpeakerIsCable) FixSpeaker(); else SetLive(!engine.Broadcasting, false);
            };
            Put(main, new Label2 { Center = true, ForeColor = Look.Dim, Text = T("קיצור מהמשחק: ", "In-game shortcut: ") + Settings.KeyText(settings.Keys[0]) }, M, 596, W - 2 * M, 28, 13, false);
        }

        static Image Logo() { using (var i = LoadIcon("app.ico", new Size(Look.S(32), Look.S(32)))) return new Bitmap(i.ToBitmap(), Look.S(32), Look.S(32)); }

        void BuildOptions()
        {
            Put(options, new Label2 { Text = T("אפשרויות", "Options") }, M, 14, 200, 32, 21, true);
            Put(options, new FlatButton { Text = T("חזרה", "Back") }, W - M - 100, 14, 100, 32, 13, false).Click += delegate { Page(false); };

            var micCard = Put(options, new Card(), M, 58, W - 2 * M, 44, 14, false);
            Put(micCard, new Label2 { Text = T("מיקרופון", "Microphone") }, 14, 8, 80, 28, 13, false);
            var pick = Put(micCard, new FlatButton { AccessibleName = T("מיקרופון", "Microphone") }, 100, 7, 250, 30, 13, false);
            pick.Text = MicName();
            pick.Click += delegate
            {
                var menu = new ContextMenu { RightToLeft = RightToLeft };
                AddMic(menu, pick, "", T("ברירת המחדל של Windows", "Windows default"));
                try { foreach (var m in Engine.Microphones()) AddMic(menu, pick, m.Id, m.Name); } catch (COMException) { }
                menu.Show(pick, new Point(0, pick.Height));
            };
            var card = Put(options, new Card(), M, 112, W - 2 * M, 236, 14, false);
            float y = 7;
            AddToggle(card, ref y, T("לפתוח יחד עם המחשב", "Open when the computer starts"), Autostart.Enabled, delegate(bool v) { Autostart.Enabled = v; });
            AddToggle(card, ref y, T("להופיע בתפריט התחל", "Show in the Start menu"), settings.InStartMenu, delegate(bool v) { settings.InStartMenu = v; StartMenu.Apply(v); });
            AddToggle(card, ref y, T("להתחיל לשדר לבד כשנפתח", "Start sharing when opened"), settings.AutoBroadcast, delegate(bool v) { settings.AutoBroadcast = v; });
            AddToggle(card, ref y, T("לשמור על האוזניות והמיקרופון", "Protect my headset and microphone"), settings.KeepDevices, delegate(bool v) { settings.KeepDevices = v; });
            AddToggle(card, ref y, T("להנמיך מוזיקה כשאני מדבר", "Lower music while I speak"), settings.Duck, delegate(bool v) { settings.Duck = v; });
            AddToggle(card, ref y, T("צליל קטן בלחיצה על קיצור", "Small sound for shortcuts"), settings.Cue, delegate(bool v) { settings.Cue = v; });
            AddToggle(card, ref y, T("כפתור הסגירה רק מסתיר", "Close button only hides"), settings.HideOnClose, delegate(bool v) { settings.HideOnClose = v; });
            AddToggle(card, ref y, "English", settings.English, delegate(bool v) { settings.English = v; BeginInvoke((MethodInvoker)Build); });

            var keys = Put(options, new Card(), M, 358, W - 2 * M, 212, 14, false);
            string[] names = { T("הפעלה וכיבוי", "Start / stop"), T("מי שומע", "Who hears"), T("מוזיקה חזקה יותר", "Music louder"),
                T("מוזיקה חלשה יותר", "Music quieter"), T("השתקת מיקרופון", "Mute microphone") };
            keyButtons = new FlatButton[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int n = i;
                Put(keys, new Label2 { Text = names[i] }, 14, 9 + i * 40, 160, 32, 14, false);
                keyButtons[i] = Put(keys, new FlatButton { AccessibleName = names[i] }, 180, 9 + i * 40, 168, 32, 13, false);
                keyButtons[i].Click += delegate { StopCapture(); UnregisterKeys(); capturing = n; ShowKeys(); };
                keyButtons[i].LostFocus += delegate { if (capturing == n) StopCapture(); };
            }
            ShowKeys();
            Put(options, new Label2 { Wrap = true, Center = true, ForeColor = Look.Dim, Text = T(
                "המיקרופון הווירטואלי הוא VB-CABLE של VB-Audio. הוא מבוסס על תרומות, וכל תמיכה בהם מתקבלת בברכה.",
                "The virtual microphone is VB-CABLE by VB-Audio. It is donationware, all participations are welcome.") }, M, 580, W - 2 * M, 34, 12, false);
            var link = Put(options, new LinkLabel { Text = "www.vb-cable.com", LinkColor = Look.Text, ActiveLinkColor = Look.Live, TextAlign = ContentAlignment.MiddleCenter }, M, 614, W - 2 * M, 20, 12, false);
            link.LinkClicked += delegate { OpenUrl(CableUrl); };
        }

        string MicName()
        {
            try { foreach (var m in Engine.Microphones()) if (m.Id == settings.MicId) return m.Name; } catch (COMException) { }
            return T("ברירת המחדל של Windows", "Windows default");
        }

        void AddMic(ContextMenu menu, FlatButton pick, string id, string name)
        {
            var item = new MenuItem(name, delegate { settings.MicId = id; pick.Text = name; Push(); });
            item.RadioCheck = true; item.Checked = settings.MicId == id;
            menu.MenuItems.Add(item);
        }

        void AddToggle(Control parent, ref float y, string text, bool on, Action<bool> changed)
        {
            var t = Put(parent, new Toggle { Text = text, Checked = on }, 10, y, W - 2 * M - 20, 27, 14, false);
            t.CheckedChanged += delegate { changed(t.Checked); Push(); };
            y += 28;
        }

        void BuildTray()
        {
            var menu = new ContextMenu();
            menu.RightToLeft = RightToLeft;
            menu.MenuItems.Add(T("פתיחה", "Open"), delegate { ShowUp(); });
            menu.MenuItems.Add(T("הפעלה וכיבוי של השידור", "Start / stop sharing"), delegate { SetLive(!engine.Broadcasting, false); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add(T("יציאה", "Quit"), delegate { quitting = true; Close(); });
            tray.ContextMenu = menu;
        }

        // ---- behaviour ----------------------------------------------------

        void Page(bool showOptions) { StopCapture(); options.Visible = showOptions; main.Visible = !showOptions; }

        // Copies the settings to the audio engine.
        void Push()
        {
            engine.KeepDevices = settings.KeepDevices; engine.Program = settings.Program; engine.MicId = settings.MicId; engine.OnlyFriends = settings.OnlyFriends;
            engine.Mixer.MusicGain = settings.MusicVolume * settings.MusicVolume;
            engine.Mixer.MicGain = settings.MicVolume; engine.Mixer.Duck = settings.Duck;
            musicValue.Text = Math.Round(settings.MusicVolume * 100) + "%";
            micValue.Text = Math.Round(settings.MicVolume * 100) + "%";
            engine.Wake();
            saveTimer.Stop(); saveTimer.Start();
        }

        void SetLive(bool on, bool fromKey)
        {
            if (on && settings.Program == "") { ShowUp(); return; }
            engine.Broadcasting = on; engine.Wake();
            if (fromKey && settings.Cue) Cue.Play(on);
            RefreshStatus();
        }

        void FixSpeaker()
        {
            bool ok = false;
            try { ok = Engine.FixSpeaker(); } catch (COMException) { } catch (InvalidCastException) { }
            if (!ok) OpenUrl("ms-settings:sound");
            engine.SpeakerIsCable = !ok;
            engine.Wake(); RefreshStatus();
        }

        void RefreshStatus()
        {
            for (int i = 0; i < 6; i++)
                if (engine.Guard.Last[i] != settings.Devices[i] && engine.Guard.Last[i] != null) { settings.Devices[i] = engine.Guard.Last[i]; saveTimer.Stop(); saveTimer.Start(); }
            bool missing = engine.Checked && !engine.CableFound, live = engine.Broadcasting && !missing;
            string name = Programs.NiceName(settings.Program), s;
            if (missing) s = T("חסר מיקרופון וירטואלי. התקנה חד פעמית וחינמית.", "Virtual microphone missing. One free install.");
            else if (engine.SpeakerIsCable) s = T("הרמקול הראשי הוא הכבל, לכן אתה לא שומע.", "Your main speaker is the cable, so you hear nothing.");
            else if (engine.Checked && !engine.OutputWorking) s = T("מתחבר מחדש למיקרופון הווירטואלי...", "Reconnecting to the virtual microphone...");
            else if (engine.Checked && !engine.MicWorking && engine.Mixer.MicOn) s = T("לא נמצא מיקרופון. בדוק חיבור והרשאה.", "No microphone. Check cable and permission.");
            else if (live && !engine.ProgramFound) s = T("מחכה שהתוכנה תיפתח: ", "Waiting for: ") + name;
            else if (live) s = T("בשידור: ", "Sharing: ") + name;
            else if (settings.Program == "") s = T("בחר תוכנה מהרשימה", "Choose a program from the list");
            else s = T("השידור כבוי. המיקרופון עובר כרגיל.", "Sharing is off. Your microphone still works.");
            if (status.Text != s) { status.Text = s; tray.Text = s.Length > 50 ? "SquadTunes" : "SquadTunes – " + s; }
            var ink = live && engine.ProgramFound ? Look.Live : Look.Dim;
            if (status.ForeColor != ink) { status.ForeColor = ink; }

            string p = missing ? T("להתקנת המיקרופון הווירטואלי", "Get the virtual microphone") : engine.SpeakerIsCable ? T("החזר את הרמקול שלי", "Bring my speaker back") : live ? T("עצור שידור", "Stop sharing") : T("התחל שידור", "Start sharing");
            if (power.Text != p)
            {
                power.Text = p; power.Fill = live ? Look.Raised : Look.Live; power.Ink = live ? Look.Text : Look.Ink; power.Invalidate();
                var icon = live ? iconLive : iconIdle;
                tray.Icon = icon;
            }
            if (!main.Visible || !Visible) return;
            musicSlider.ShowLevel(engine.Mixer.MusicLevel);
            micSlider.ShowLevel(engine.Mixer.MicLevel);
        }

        void RefreshPrograms()
        {
            if (listing || !Visible || !main.Visible) return;
            listing = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<ProgramInfo> found = null;
                try { found = Programs.List(); } catch (COMException) { }
                try { BeginInvoke((MethodInvoker)delegate { listing = false; if (found != null) ShowPrograms(found); }); }
                catch (InvalidOperationException) { } // window closed meanwhile
            });
        }

        void ShowPrograms(List<ProgramInfo> found)
        {
            if (settings.Program != "" && !found.Exists(delegate(ProgramInfo p) { return p.Exe == settings.Program; }))
                found.Add(new ProgramInfo { Exe = settings.Program, Name = Programs.NiceName(settings.Program) });
            bool same = found.Count == programs.Items.Count;
            for (int i = 0; same && i < found.Count; i++)
            {
                var a = (ProgramInfo)programs.Items[i];
                same = a.Exe == found[i].Exe && a.Playing == found[i].Playing;
            }
            if (same) return;
            foreach (var p in found) LoadIcon(p);
            building = true;
            programs.BeginUpdate();
            int top = programs.TopIndex;
            programs.Items.Clear();
            foreach (var p in found) { int i = programs.Items.Add(p); if (p.Exe == settings.Program) programs.SelectedIndex = i; }
            if (top > 0 && top < programs.Items.Count) programs.TopIndex = top;
            programs.EndUpdate();
            building = false;
        }

        Image IconOf(ProgramInfo p) { Image i; return icons.TryGetValue(p.Exe, out i) ? i : null; }

        // Asks the window for its icon, so no program has to be opened or read.
        void LoadIcon(ProgramInfo p)
        {
            if (p.Window == IntPtr.Zero || icons.ContainsKey(p.Exe)) return;
            IntPtr h;
            SendMessageTimeoutW(p.Window, 0x7F, new IntPtr(1), IntPtr.Zero, 2, 30, out h);
            if (h == IntPtr.Zero) h = GetClassLongPtr(p.Window, -14);
            if (h == IntPtr.Zero) return;
            try { using (var i = Icon.FromHandle(h)) icons[p.Exe] = new Bitmap(i.ToBitmap(), Look.S(20), Look.S(20)); }
            catch (ArgumentException) { }
            catch (ExternalException) { }
        }

        public void ShowUp()
        {
            startHidden = false;
            Show(); WindowState = FormWindowState.Normal; Activate();
            RefreshPrograms();
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(value && !startHidden); }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            SavePower();
            if (Visible) RefreshPrograms();
        }

        // The game comes first: full speed only while this window is in use.
        void SavePower()
        {
            bool shown = Visible && WindowState != FormWindowState.Minimized, used = shown && ActiveForm == this;
            meterTimer.Interval = used ? 66 : shown ? 250 : 1000;
            meterTimer.Start();
            listTimer.Interval = used ? 2500 : 15000;
            listTimer.Enabled = shown;
        }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); SavePower(); RefreshPrograms(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); BeginInvoke((MethodInvoker)SavePower); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated && musicSlider != null) SavePower(); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            meterTimer.Interval = 1000;
            meterTimer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && settings.HideOnClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!settings.TipShown)
                {
                    settings.TipShown = true; settings.Save();
                    tray.ShowBalloonTip(4000, "SquadTunes", T("אני ממשיך לעבוד ליד השעון. ליציאה מלאה: לחצן ימני.", "Still running near the clock. Right-click to quit."), ToolTipIcon.None);
                }
                return;
            }
            UnregisterKeys(); settings.Save(); tray.Visible = false;
            engine.Dispose(); // returns the original volume
            base.OnFormClosing(e);
        }

        // ---- shortcuts ----------------------------------------------------

        void RegisterKeys()
        {
            for (int i = 0; i < settings.Keys.Length; i++)
            {
                int k = settings.Keys[i];
                keyTaken[i] = false;
                if (k == 0) continue;
                int mod = i == 2 || i == 3 ? 0 : 0x4000; // volume keys may repeat while held
                if ((k & (int)Keys.Alt) != 0) mod |= 1;
                if ((k & (int)Keys.Control) != 0) mod |= 2;
                if ((k & (int)Keys.Shift) != 0) mod |= 4;
                keyTaken[i] = !RegisterHotKey(Handle, i + 1, mod, k & (int)Keys.KeyCode);
            }
            ShowKeys();
        }
        void UnregisterKeys() { for (int i = 1; i <= settings.Keys.Length; i++) UnregisterHotKey(Handle, i); }

        void ShowKeys()
        {
            for (int i = 0; i < keyButtons.Length; i++)
            {
                keyButtons[i].Text = capturing == i ? T("לחץ על צירוף מקשים", "Press a shortcut") : Settings.KeyText(settings.Keys[i]) + (keyTaken[i] ? T(" (תפוס)", " (in use)") : "");
                keyButtons[i].Ink = capturing == i || keyTaken[i] ? Look.Live : Look.Text;
                keyButtons[i].Invalidate();
            }
        }

        void StopCapture() { if (capturing < 0) return; capturing = -1; RegisterKeys(); }

        protected override bool ProcessCmdKey(ref Message msg, Keys data)
        {
            if (capturing < 0) return base.ProcessCmdKey(ref msg, data);
            Keys key = data & Keys.KeyCode, mods = data & Keys.Modifiers;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return true;
            if (key == Keys.Escape) { StopCapture(); return true; }
            bool function = key >= Keys.F1 && key <= Keys.F24 && key != Keys.F12;
            if (key == Keys.Delete && mods == Keys.None) data = Keys.None;
            else if ((mods & (Keys.Control | Keys.Alt)) == 0 && !function) return true; // plain letters would break typing
            for (int i = 0; i < settings.Keys.Length; i++) if (settings.Keys[i] == (int)data) settings.Keys[i] = 0;
            settings.Keys[capturing] = (int)data;
            StopCapture(); settings.Save();
            BeginInvoke((MethodInvoker)Build);
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                switch (m.WParam.ToInt32())
                {
                    case 1: SetLive(!engine.Broadcasting, true); break;
                    case 2: (settings.OnlyFriends ? everyone : friends).Checked = true; if (settings.Cue) Cue.Play(!settings.OnlyFriends); break;
                    case 3: musicSlider.Value += 0.05f; settings.MusicVolume = musicSlider.Value; Push(); break;
                    case 4: musicSlider.Value -= 0.05f; settings.MusicVolume = musicSlider.Value; Push(); break;
                    case 5: micToggle.Checked = !micToggle.Checked; if (settings.Cue) Cue.Play(micToggle.Checked); break;
                }
            }
            else if (m.Msg == App.ShowMessage) ShowUp();
            base.WndProc(ref m);
        }

        static void OpenUrl(string url) { try { Process.Start(url); } catch (System.ComponentModel.Win32Exception) { } }

        static Icon LoadIcon(string name, Size size)
        {
            using (var s = typeof(MainForm).Assembly.GetManifestResourceStream(name)) return new Icon(s, size);
        }
    }
}