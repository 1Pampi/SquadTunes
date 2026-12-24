using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SquadTunes
{
    // The window, its status and the tray icon. The options page and the shortcuts are in MainForm.Options.cs.
    sealed partial class MainForm : Form
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr w, int msg, IntPtr wp, IntPtr lp, int flags, int ms, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr w, int index);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr w, string app, string ids);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);

        const string CableUrl = "https://vb-audio.com/Cable/";
        const int W = 760, H = 580, M = 20, Col = 350, Second = W - M - Col, TapeSeconds = 5;

        readonly Settings settings;
        readonly Engine engine;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer meterTimer = new System.Windows.Forms.Timer { Interval = 66 };
        readonly System.Windows.Forms.Timer listTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer { Interval = 800 };
        readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
        readonly Icon iconIdle = LoadIcon("app.ico", SystemInformation.SmallIconSize), iconLive = LoadIcon("live.ico", SystemInformation.SmallIconSize);

        Panel main, options;
        Label2 status, musicValue, hearValue, hint;
        ProgramList programs, voices;
        Choice everyone, friends;
        Slider musicSlider, hearSlider;
        FlatButton power, test;
        Control[] titleButtons;
        MenuItem trayPower, trayFriends;
        DateTime liveSince, tapeUntil, hearSet, listed;
        int directTicks;
        bool taping, listing, quitting, startHidden, building;

        string T(string he, string en) { return settings.English ? en : he; }

        public MainForm(Settings settings, Engine engine, bool hidden)
        {
            this.settings = settings; this.engine = engine; startHidden = hidden;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Look.Scale = g.DpiX / 96f;
            Text = "SquadTunes"; UseLook();
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Look.S(W), Look.S(H)); StartPosition = FormStartPosition.CenterScreen; KeyPreview = true; Icon = LoadIcon("app.ico", SystemInformation.IconSize);
            RememberPlace();
            LoadClips();
            Build();
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowUp(); };
            meterTimer.Tick += delegate { RefreshStatus(); };
            listTimer.Tick += delegate { if (builtInMic != engine.InMic && capturing < 0 && !settingUp) Build(); RefreshPrograms(); if (phone.Visible || bluetooth.Wanted != null) bluetooth.Refresh(); };
            saveTimer.Tick += delegate { saveTimer.Stop(); settings.Save(); };
            watchTimer.Tick += delegate { WatchKeys(); };
            IntPtr force = Handle; // hotkeys must work even when starting hidden
            RegisterKeys();
            if (settings.Remote) KeepRemote(true);
            if ((settings.AutoBroadcast || App.live) && settings.Program != "") SetLive(true, false);
            RefreshStatus();
        }

        // ---- layout -------------------------------------------------------

        T1 Put<T1>(Control parent, T1 c, float x, float y, float w, float h, float font, bool bold) where T1 : Control
        {
            int px = Look.Rtl ? parent.Width - Look.S(x + w) : Look.S(x);
            c.SetBounds(px, Look.S(y), Look.S(w), Look.S(h));
            c.Font = Look.Font(font, bold);
            spots.Add(c, new Spot { Place = new RectangleF(x, y, w, h) });
            parent.Controls.Add(c);
            return c;
        }

        bool builtInMic; // the options page differs when the music goes into the user's own microphone

        void Build()
        {
            building = true;
            builtInMic = engine.InMic;
            Look.Rtl = !settings.English;
            RightToLeft = Look.Rtl ? RightToLeft.Yes : RightToLeft.No;
            int page = options != null && options.Visible ? 1 : phone != null && phone.Visible ? 2 : help != null && help.Visible ? 3 : board != null && board.Visible ? 4 : editor != null && editor.Visible ? 5 : 0;
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            var whole = new Rectangle(0, 0, Look.S(W), Look.S(H)); // built as in the drawing, and then fitted to the window
            plans.Clear();
            main = new Panel { Bounds = whole, BackColor = Look.Back };
            options = new Panel { Bounds = whole, BackColor = Look.Back, Visible = page == 1 };
            phone = new Panel { Bounds = whole, BackColor = Look.Back, Visible = page == 2 };
            help = new Panel { Bounds = whole, BackColor = Look.Back, Visible = page == 3 };
            board = new Panel { Bounds = whole, BackColor = Look.Back, Visible = page == 4 };
            editor = new Panel { Bounds = whole, BackColor = Look.Back, Visible = page == 5 };
            keyButtons = new FlatButton[Slots];
            main.Visible = page == 0;
            Controls.Add(main); Controls.Add(options); Controls.Add(phone); Controls.Add(help); Controls.Add(board); Controls.Add(editor);
            BuildMain(); BuildOptions(); BuildPhone(); BuildHelp(); BuildBoard(); BuildEditor(); BuildTray();
            foreach (var p in new[] { main, options, phone, help, board, editor }) { ThemeBars(p); p.Bounds = new Rectangle(Point.Empty, area); }
            building = false;
            ArrangeShown();
            Push();
            RefreshStatus();
            RefreshPrograms();
        }

        ProgramList AddList(Card card, float height, string name)
        {
            var list = Put(card, new ProgramList { ItemHeight = Look.S(38), IconOf = IconOf, AccessibleName = name }, 6, 44, Col - 12, height, 14, false);
            ThemeBars(list);
            return list;
        }

        void BuildMain()
        {
            Put(main, new PictureBox { SizeMode = PictureBoxSizeMode.StretchImage, Image = Logo(), AccessibleName = "SquadTunes" }, M, 17, 42, 42, 14, false);
            Put(main, new Label2 { Text = "SquadTunes" }, M + 54, 13, 300, 28, 21, true);
            status = Put(main, new Label2 { ForeColor = Look.Dim }, M + 54, 41, 336, 22, 14, false);
            titleButtons = new Control[] { null, null, null };
            (titleButtons[2] = Put(main, new FlatButton { Text = T("אפשרויות", "Options") }, W - M - 104, 20, 104, 36, 14, false)).Click += delegate { Page(options); };
            (titleButtons[1] = Put(main, new FlatButton { Text = T("טלפון", "Phone") }, W - M - 104 - 92, 20, 84, 36, 14, false)).Click += delegate { Page(phone); };
            (titleButtons[0] = Put(main, new FlatButton { Text = T("איך משתמשים?", "How to use") }, W - M - 104 - 92 - 122, 20, 114, 36, 14, false)).Click += delegate { ShowFix(null); Page(help); };

            string what = T("מה החברים ישמעו?", "What will friends hear?"), where = T("איפה הם ישמעו אותך?", "Where will they hear you?");
            var card = Put(main, new Card(), M, 78, Col, 384, 14, false);
            Put(card, new Label2 { Text = what }, 16, 10, Col - 32, 28, 16, true);
            programs = AddList(card, 332, what);
            programs.EmptyText = T("פתח דפדפן או נגן, והוא יופיע כאן", "Open a browser or player to see it here");
            programs.IsOn = delegate(ProgramInfo p) { return Settings.Has(settings.Program, p.Exe); };
            programs.Note = delegate(ProgramInfo p) { return p.Playing ? T("מנגן", "Playing") : ""; };
            programs.NoteInk = delegate { return Look.Good; };
            programs.Switched = delegate(ProgramInfo p) { settings.Program = Settings.Switch(settings.Program, p.Exe); Push(); RefreshStatus(); };

            var there = Put(main, new Card(), Second, 78, Col, 168, 14, false);
            Put(there, new Label2 { Text = where }, 16, 10, Col - 32, 28, 16, true);
            voices = AddList(there, 118, where);
            voices.IsOn = delegate(ProgramInfo p) { return Settings.Has(settings.Targets, p.Exe); };
            voices.Note = VoiceNote;
            voices.HasHelp = voices.IsOn;
            voices.Help = delegate(ProgramInfo p) { ShowFix(p.Exe); Page(help); };
            voices.NoteInk = delegate(ProgramInfo p) { bool ours; return engine.Listening.TryGetValue(p.Exe, out ours) ? ours ? Look.Good : Look.Live : Look.Dim; };
            voices.Switched = delegate(ProgramInfo p) { settings.Targets = Settings.Switch(settings.Targets, p.Exe); Know(p.Exe); directTicks = 0; Push(); };

            var who = Put(main, new Card(), Second, 258, Col, 46, 14, false);
            everyone = Put(who, new Choice { Text = T("כולם שומעים", "Everyone hears"), Checked = !settings.OnlyFriends }, 6, 6, 168, 34, 14, true); Share(everyone, 0, 0.5f);
            friends = Put(who, new Choice { Text = T("רק החברים", "Only friends"), Checked = settings.OnlyFriends }, 176, 6, 168, 34, 14, true); Share(friends, 0.5f, 1);
            friends.CheckedChanged += delegate { if (building || settings.OnlyFriends == friends.Checked) return; settings.OnlyFriends = friends.Checked; hearValue.Text = friends.Checked ? T("שקט", "Silent") : Percent(hearSlider.Value); Push(); };

            var vol = Put(main, new Card(), Second, 316, Col, 146, 14, false);
            string mine = T("עוצמה אצלי", "Volume for me"), theirs = T("עוצמה אצל החברים", "Volume for friends");
            Put(vol, new Label2 { Text = mine }, 16, 10, 220, 24, 14, false);
            hearValue = Put(vol, new Label2 { ForeColor = Look.Dim, Center = true }, 282, 10, 56, 24, 14, false);
            hearSlider = Put(vol, new Slider { Min = 0.05f, Value = 1f, AccessibleName = mine }, 6, 34, 338, 28, 14, false);
            hearSlider.Changed += delegate { SetHear(); };
            Put(vol, new Label2 { Text = theirs }, 16, 76, 220, 24, 14, false);
            musicValue = Put(vol, new Label2 { ForeColor = Look.Dim, Center = true }, 282, 76, 56, 24, 14, false);
            musicSlider = Put(vol, new Slider { Max = 1f, Value = settings.MusicVolume, AccessibleName = theirs }, 6, 104, 338, 28, 14, false);
            musicSlider.Changed += delegate { settings.MusicVolume = musicSlider.Value; Push(); };

            power = Put(main, new FlatButton { Corner = 14 }, M, 476, W - 2 * M - 192 - 162, 62, 19, true);
            var toBoard = Put(main, new FlatButton { Corner = 14, Text = T("לוח צלילים", "Sound board") }, W - M - 192 - 150, 476, 150, 62, 15, true);
            toBoard.Click += delegate { Page(board); };
            power.Click += delegate
            {
                if (engine.InMicBlocked) SetupMic(false); else if (engine.InMicMoved && MicSetup.Available) SetupMic(true); else if (engine.Checked && !engine.CableFound) { if (MicSetup.Available) SetupMic(true); else OpenUrl(CableUrl); } else if (engine.SpeakerIsCable) FixSpeaker(); else SetLive(!engine.Broadcasting, false);
            };
            test = Put(main, new FlatButton { Corner = 14 }, W - M - 180, 476, 180, 62, 14, false);
            test.Click += delegate { if (taping || DateTime.Now < tapeUntil) return; taping = true; engine.StartTape(TapeSeconds); RefreshStatus(); };
            hint = Put(main, new Label2 { Center = true, ForeColor = Look.Dim }, M, 546, W - 2 * M, 26, 13, false);

            var plan = plans[main] = new Plan { Grows = card, Squeeze = new[] { new[] { 59f, 78, 15 }, new[] { 90f, 240, 44 }, new[] { 246f, 258, 4 }, new[] { 304f, 316, 4 }, new[] { 462f, 476, 6 }, new[] { 476f, 538, 18 }, new[] { 538f, 580, 12 } } };
            Slim(card, 208); Slim(toBoard, 48); Slim(test, 48); Lines(Slim(hint, 38)); // about four programs before the list scrolls
            plan.Rows.AddRange(new[] { new Control[] { power }, new Control[] { who }, new Control[] { card }, new Control[] { there }, new Control[] { vol }, new Control[] { toBoard, test }, new Control[] { hint } });
        }

        void SetHear()
        {
            hearSet = DateTime.Now; hearValue.Text = Percent(hearSlider.Value);
            if (settings.OnlyFriends) everyone.Checked = true; // the user wants to hear it again
            engine.Hear(hearSlider.Value * hearSlider.Value);
        }

        static string Percent(float v) { return Math.Round(v * 100) + "%"; }

        // Shows the real Windows volume of the chosen programs, also when it was changed elsewhere.
        void ShowHear(List<ProgramInfo> found)
        {
            if (settings.OnlyFriends) { hearValue.Text = T("שקט", "Silent"); return; }
            if ((DateTime.Now - hearSet).TotalSeconds < 4) return;
            float v = -1;
            foreach (var p in found) if (Settings.Has(settings.Program, p.Exe) && p.Volume > Whisper.Quiet * 1.5f) v = Math.Max(v, p.Volume);
            if (v >= 0) hearSlider.Value = (float)Math.Sqrt(v);
            hearValue.Text = Percent(hearSlider.Value);
        }

        string VoiceNote(ProgramInfo p)
        {
            bool ours;
            if (engine.Listening.TryGetValue(p.Exe, out ours)) return ours ? T("מחובר", "Connected") : T("לא מחובר", "Not connected");
            return p.Pid == 0 ? T("סגור", "Closed") : Settings.Has(settings.Targets, p.Exe) ? T("מוכן", "Ready") : "";
        }

        static Image Logo() { using (var i = LoadIcon("app.ico", new Size(256, 256))) return new Bitmap(i.ToBitmap(), Look.S(42), Look.S(42)); }

        void BuildTray()
        {
            var menu = new ContextMenu { RightToLeft = RightToLeft };
            menu.MenuItems.Add(T("פתיחה", "Open"), delegate { ShowUp(); });
            menu.MenuItems.Add("-");
            trayPower = menu.MenuItems.Add(T("שידור לחברים", "Share with friends"), delegate { SetLive(!engine.Broadcasting, false); });
            trayFriends = menu.MenuItems.Add(T("רק החברים שומעים", "Only friends hear"), delegate { SwitchWho(false); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add(T("יציאה", "Quit"), delegate { quitting = true; Close(); });
            menu.Popup += delegate { trayPower.Checked = engine.Broadcasting; trayFriends.Checked = settings.OnlyFriends; };
            tray.ContextMenu = menu;
        }

        // ---- behaviour ----------------------------------------------------

        void Page(Panel p)
        {
            StopCapture();
            Arrange(p);
            options.Visible = p == options; phone.Visible = p == phone; help.Visible = p == help; board.Visible = p == board; editor.Visible = p == editor; main.Visible = p == main;
            if (p == phone) { bluetooth.Refresh(); RefreshPhone(); }
            RefreshPrograms();
        }

        // Copies the settings to the audio engine.
        void Push()
        {
            engine.KeepDevices = settings.KeepDevices; engine.Program = settings.Program; engine.Targets = settings.Targets;
            engine.MicId = settings.MicId; engine.OnlyFriends = settings.OnlyFriends;
            engine.Mixer.MusicGain = settings.MusicVolume * settings.MusicVolume;
            engine.Mixer.Duck = settings.Duck;
            musicValue.Text = Percent(settings.MusicVolume);
            engine.Wake();
            saveTimer.Stop(); saveTimer.Start();
        }

        void SetLive(bool on, bool fromKey)
        {
            if (on && settings.Program == "") { ShowUp(); return; }
            if (on && !engine.Broadcasting) { liveSince = DateTime.Now; engine.Recent.Forget(); }
            engine.Broadcasting = on; engine.Wake();
            if (fromKey && settings.Cue) Cue.Play(on);
            RefreshStatus();
        }

        void SwitchWho(bool fromKey)
        {
            (settings.OnlyFriends ? everyone : friends).Checked = true;
            if (fromKey && settings.Cue) Cue.Play(!settings.OnlyFriends);
        }

        void FixSpeaker()
        {
            bool ok = false;
            try { ok = Engine.FixSpeaker(); } catch (COMException) { } catch (InvalidCastException) { }
            if (!ok) OpenUrl("ms-settings:sound");
            engine.SpeakerIsCable = !ok;
            engine.Wake(); RefreshStatus();
        }

        string Names(string list)
        {
            string[] all = Settings.Split(list);
            if (all.Length == 0) return "";
            string s = Programs.NiceName(all[0]);
            if (all.Length == 2) return s + T(" ו־", " and ") + Programs.NiceName(all[1]);
            return all.Length == 1 ? s : s + T(" ועוד ", " and ") + (all.Length - 1) + (settings.English ? " more" : "");
        }

        void Know(string exe) { if (!Settings.Has(settings.Known, exe)) settings.Known = Settings.Switch(settings.Known, exe); }

        // A game that starts using the microphone is connected by itself, once. After that the user's own choice counts.
        void ConnectGames()
        {
            if (!settings.AutoConnect) return;
            bool added = false;
            foreach (string exe in engine.GamesListening)
            {
                if (Settings.Has(settings.Known, exe)) continue;
                Know(exe);
                if (!Settings.Has(settings.Targets, exe)) settings.Targets = Settings.Switch(settings.Targets, exe);
                added = true;
            }
            if (added) { directTicks = 0; Push(); }
        }

        // A program on both sides: friends there would hear their own voices back.
        string Echo()
        {
            if (!engine.Broadcasting) return null;
            foreach (string exe in Settings.Split(settings.Program)) if (Settings.Has(settings.Targets, exe) && engine.Listening.ContainsKey(exe)) return exe;
            return null;
        }

        // A chosen program that still uses the real microphone, so friends there hear no music.
        string Direct()
        {
            var now = engine.Listening;
            bool ours;
            foreach (string exe in Settings.Split(settings.Targets)) if (now.TryGetValue(exe, out ours) && !ours) return exe;
            return null;
        }

        void RefreshStatus()
        {
            for (int i = 0; i < 6; i++)
                if (engine.Guard.Last[i] != settings.Devices[i] && engine.Guard.Last[i] != null) { settings.Devices[i] = engine.Guard.Last[i]; saveTimer.Stop(); saveTimer.Start(); }
            bool missing = engine.Checked && !engine.CableFound, live = engine.Broadcasting && !missing, sending = live && engine.ProgramFound;
            if (engine.Broadcasting && settings.Program == "") { engine.Broadcasting = false; engine.Wake(); live = sending = false; }
            string s, time = "";
            if (settingUp) s = T("מתקין במיקרופון שלך. השמע ייעצר לכמה שניות.", "Setting up your microphone. Sound stops for a few seconds.");
            else if (missing && MicSetup.Available) s = T("נשארה התקנה חד פעמית במיקרופון שלך.", "One setup in your own microphone is left.");
            else if (engine.InMicBlocked) s = T("הרכיב חוסם את המיקרופון שלך", "The component blocks your microphone");
            else if (engine.InMicMoved && MicSetup.Available) s = T("החלפת מיקרופון. צריך להתאים גם אותו.", "You changed your microphone. Set it up too.");
            else if (engine.InMicSilent) s = T("Windows לא מפעילה את הרכיב במיקרופון", "Windows does not run the component");
            else if (missing) s = T("חסר מיקרופון וירטואלי. התקנה חד פעמית וחינמית.", "Virtual microphone missing. One free install.");
            else if (engine.SpeakerIsCable) s = T("הרמקול הראשי הוא הכבל, לכן אתה לא שומע.", "Your main speaker is the cable, so you hear nothing.");
            else if (engine.Checked && !engine.OutputWorking) s = T("מתחבר מחדש למיקרופון הווירטואלי...", "Reconnecting to the virtual microphone...");
            else if (engine.Checked && !engine.MicWorking) s = T("לא נמצא מיקרופון. בדוק חיבור והרשאה.", "No microphone. Check cable and permission.");
            else if (live && !sending) s = T("מחכה שייפתח: ", "Waiting for: ") + Names(settings.Program);
            else if (live) { s = T("בשידור: ", "Sharing: ") + Names(settings.Program); time = Clock(DateTime.Now - liveSince); }
            else if (settings.Program == "") s = T("בחר מה לשדר, ולחץ על הכפתור", "Choose what to share, then press the button");
            else s = T("השידור כבוי. החברים שומעים רק אותך.", "Sharing is off. Friends hear only you.");
            string tip = "SquadTunes – " + s;
            if (tip.Length > 60) tip = "SquadTunes";
            if (tray.Text != tip) tray.Text = tip;
            if (status.Text != s + time) status.Text = s + time;
            var ink = sending ? Look.Good : Look.Dim;
            if (status.ForeColor != ink) status.ForeColor = ink;

            string p = engine.InMicBlocked ? T("להחזיר את המיקרופון", "Bring my microphone back") : engine.InMicMoved && MicSetup.Available ? T("להתאים למיקרופון החדש", "Set up the new microphone") : missing && MicSetup.Available ? T("להתקין במיקרופון שלי", "Set up my microphone") : missing ? T("להתקנת המיקרופון הווירטואלי", "Get the virtual microphone") : engine.SpeakerIsCable ? T("החזר את הרמקול שלי", "Bring my speaker back") : live ? T("עצור שידור", "Stop sharing") : T("התחל שידור", "Start sharing");
            if (power.Text != p)
            {
                power.Text = p; power.Fill = live ? Look.Raised : Look.Live; power.Ink = live ? Look.Text : Look.Ink; power.Invalidate();
                tray.Icon = live ? iconLive : iconIdle;
            }
            ConnectGames();
            RefreshTest();
            RefreshClips();
            RefreshHint();
            KeepRemote(false);
            if (Visible) { RefreshPhone(); RefreshHelp(); }
            if (!main.Visible || !Visible) return;
            power.ShowLevel(live ? engine.Mixer.MusicLevel : -1);
            musicSlider.ShowLevel(engine.Mixer.MusicLevel);
        }

        static string Clock(TimeSpan t) { return (Look.Rtl ? "\u200F" : "") + "  ·  " + (Look.Rtl ? "\u200F" : "") + (t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") : t.Minutes.ToString()) + ":" + t.Seconds.ToString("00"); }

        void RefreshTest()
        {
            if (taping)
            {
                var sound = engine.TakeTape();
                if (sound != null) { taping = false; tapeUntil = DateTime.Now.AddSeconds(TapeSeconds); Cue.Tape(sound); }
            }
            string s = taping ? T("מקליט, דבר ונגן...", "Recording, make sound...") : DateTime.Now < tapeUntil ? T("ככה החברים שומעים", "This is what friends hear") : T("מה החברים שומעים?", "Hear what friends hear");
            if (test.Text != s) test.Text = s;
        }

        void RefreshHint()
        {
            // Connecting takes a moment, so only a lasting problem is shown.
            string direct = engine.Checked && engine.CableFound ? Direct() : null, echo = Echo();
            directTicks = direct == null ? 0 : directTicks + meterTimer.Interval;
            string s = echo != null ? Programs.NiceName(echo) + T(" דלוק בשני הצדדים, אז החברים שם ישמעו את עצמם. כבה אותו מימין.", " is on in both lists, so friends there hear themselves. Turn it off on the left.")
                : directTicks > 20000 && engine.InMic ? Programs.NiceName(direct) + T(" משתמש במיקרופון אחר. בחר בו את המיקרופון הרגיל שלך.", " uses another microphone. Choose your usual one in it.")
                : directTicks > 20000
                ? direct == "cs2.exe" ? T("ב־CS2, בהגדרות השמע של המשחק, בחר Default בתור מיקרופון.", "In CS2, open the game's audio settings and choose Default as the microphone.")
                : direct == "robloxplayerbeta.exe" ? T("ברובלוקס: Settings, ובשורה Input Device עבור עם החץ אל CABLE Output. הקול שלך ימשיך לעבור.", "In Roblox: Settings, then set Input Device to CABLE Output. Your voice still goes through.")
                : Programs.NiceName(direct) + T(" עדיין לא מחובר. בחר בהגדרות שלו Default בתור מיקרופון.", " is not connected yet. Choose Default as the microphone in its settings.")
                : settings.Keys[0] == 0 ? "" : T("קיצור מהמשחק: ", "In-game shortcut: ") + Settings.KeyText(settings.Keys[0]);
            var ink = echo != null || directTicks > 20000 ? Look.Live : Look.Dim;
            if (hint.Text != s) hint.Text = s;
            if (hint.ForeColor != ink) hint.ForeColor = ink;
        }

        void RefreshPrograms()
        {
            if (listing || (!RemoteActive && (!Visible || !(main.Visible || help.Visible)))) return;
            listing = true; listed = DateTime.Now;
            var microphones = new List<string>(engine.Listening.Keys);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<ProgramInfo> found = null, voice = new List<ProgramInfo>();
                try { found = Programs.List(microphones, voice); } catch (COMException) { }
                try { BeginInvoke((MethodInvoker)delegate { listing = false; if (found != null) { ShowHear(found); Show(programs, found, settings.Program); Show(voices, voice, settings.Targets); } }); }
                catch (InvalidOperationException) { } // window closed meanwhile
            });
        }

        // Chosen programs stay in the list even while they are closed.
        void Show(ProgramList list, List<ProgramInfo> found, string chosen)
        {
            foreach (string exe in Settings.Split(chosen))
                if (!found.Exists(delegate(ProgramInfo p) { return p.Exe == exe; })) found.Add(new ProgramInfo { Exe = exe, Name = Programs.NiceName(exe) });
            bool same = found.Count == list.Items.Count, loaded = false;
            foreach (var p in found) loaded |= LoadIcon(p);
            for (int i = 0; same && i < found.Count; i++)
            {
                var a = (ProgramInfo)list.Items[i];
                same = a.Exe == found[i].Exe && a.Playing == found[i].Playing && (a.Pid == 0) == (found[i].Pid == 0);
            }
            if (same) { if (loaded || list == voices) list.Invalidate(); return; }
            var selected = list.SelectedItem as ProgramInfo;
            int top = list.TopIndex;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var p in found) { int i = list.Items.Add(p); if (selected != null && p.Exe == selected.Exe) list.SelectedIndex = i; }
            if (top > 0 && top < list.Items.Count) list.TopIndex = top;
            list.EndUpdate();
        }

        Image IconOf(ProgramInfo p) { Image i; return icons.TryGetValue(p.Exe, out i) ? i : null; }

        // Asks the window for its icon, so no program has to be opened or read.
        bool LoadIcon(ProgramInfo p)
        {
            if (p.Window == IntPtr.Zero || icons.ContainsKey(p.Exe)) return false;
            IntPtr h;
            SendMessageTimeoutW(p.Window, 0x7F, new IntPtr(1), IntPtr.Zero, 2, 30, out h);
            if (h == IntPtr.Zero) h = GetClassLongPtr(p.Window, -14);
            if (h == IntPtr.Zero) return false;
            try { using (var i = Icon.FromHandle(h)) icons[p.Exe] = new Bitmap(i.ToBitmap(), Look.S(22), Look.S(22)); return true; }
            catch (ArgumentException) { return false; }
            catch (ExternalException) { return false; }
        }

        public void ShowUp()
        {
            startHidden = false;
            Show(); if (WindowState == FormWindowState.Minimized) ShowWindow(Handle, 9); /* back to what it was, also the whole screen */ Activate();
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
            meterTimer.Interval = used ? 66 : 1000;
            engine.Relaxed = !used;
            meterTimer.Start();
            listTimer.Interval = used ? 2500 : 15000;
            listTimer.Enabled = shown;
        }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); SavePower(); RefreshPrograms(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); StopCapture(); BeginInvoke((MethodInvoker)SavePower); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            PaintFrame();
            meterTimer.Interval = 1000;
            meterTimer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            KeepPlace();
            if (!quitting && settings.HideOnClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; StopCapture(); Hide();
                if (!settings.TipShown) tray.ShowBalloonTip(4000, "SquadTunes", T("אני ממשיך לעבוד ליד השעון. ליציאה מלאה: לחצן ימני.", "Still running near the clock. Right-click to quit."), ToolTipIcon.None);
                settings.TipShown = true; settings.Save();
                return;
            }
            UnregisterKeys(); settings.Save(); tray.Visible = false;
            if (remote != null) remote.Dispose();
            bluetooth.Dispose();
            engine.Dispose(); // returns the original volume and microphones
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) Press(m.WParam.ToInt32() - 1);
            else if (m.Msg == App.ShowMessage)
            {
                if (m.WParam.ToInt64() > App.Number) { quitting = true; BeginInvoke((MethodInvoker)Close); } else ShowUp();
            }
            else if (m.Msg == 0x001A && settings.Theme == 0 && IsHandleCreated) Later(FollowLook); // a setting of Windows changed, maybe the look
            base.WndProc(ref m);
        }

        static void OpenUrl(string url) { try { Process.Start(url); } catch (System.ComponentModel.Win32Exception) { } }

        static Icon LoadIcon(string name, Size size)
        {
            using (var s = typeof(MainForm).Assembly.GetManifestResourceStream(name)) return new Icon(s, size);
        }
    }
}
