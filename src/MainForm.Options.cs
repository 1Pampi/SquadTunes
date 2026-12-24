using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SquadTunes
{
    sealed partial class MainForm : IMessageFilter
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

        // Shortcuts: four of the program, two of the sound board, one per clip, and the one of the clip being edited.
        const int Main4 = 4, SaveKey = 4, StopKey = 5, FirstClip = 6, DraftKey = FirstClip + ClipStore.MaxClips, Slots = DraftKey + 1;
        int Count { get { return FirstClip + clips.Items.Count; } }
        readonly bool[] shared = new bool[Slots];  // another program uses the same combination
        readonly bool[] watched = new bool[Slots];
        readonly KeyWatcher watcher = new KeyWatcher(Slots);
        readonly System.Windows.Forms.Timer watchTimer = new System.Windows.Forms.Timer { Interval = 30 };
        FlatButton[] keyButtons = new FlatButton[Slots];
        Label2 keyHelp;
        int capturing = -1;

        void BuildOptions()
        {
            Put(options, new Label2 { Text = T("אפשרויות", "Options") }, M, 18, 300, 36, 22, true);
            Put(options, new FlatButton { Text = T("חזרה", "Back") }, W - M - 104, 20, 104, 36, 14, false).Click += delegate { Page(main); };

            var micCard = Put(options, new Card(), M, 78, Col, 50, 14, false);
            Put(micCard, new Label2 { Text = T("מיקרופון", "Microphone") }, 16, 9, 84, 30, 14, false);
            // The user's own microphone is used as it is, so there is nothing to choose.
            if (engine.InMic) Put(micCard, new Label2 { ForeColor = Look.Dim, Text = MicName() }, 104, 9, 234, 30, 13, false);
            var pick = engine.InMic ? new FlatButton() : Put(micCard, new FlatButton { AccessibleName = T("מיקרופון", "Microphone"), Text = MicName() }, 104, 8, 234, 33, 13, false);
            pick.Click += delegate
            {
                var menu = new ContextMenu { RightToLeft = RightToLeft };
                AddMic(menu, pick, "", T("ברירת המחדל של Windows", "Windows default"));
                try { foreach (var m in Engine.Microphones()) AddMic(menu, pick, m.Id, m.Name); } catch (COMException) { }
                menu.Show(pick, new Point(0, pick.Height));
            };

            var card = Put(options, new Card(), M, 140, Col, 296, 14, false);
            float y = 10;
            AddToggle(card, ref y, T("לפתוח יחד עם המחשב", "Open when the computer starts"), Autostart.Enabled, delegate(bool v) { Autostart.Enabled = v; });
            AddToggle(card, ref y, T("להופיע בתפריט התחל", "Show in the Start menu"), settings.InStartMenu, delegate(bool v) { settings.InStartMenu = v; StartMenu.Apply(v); });
            AddToggle(card, ref y, T("להתחיל לשדר לבד כשנפתח", "Start sharing when opened"), settings.AutoBroadcast, delegate(bool v) { settings.AutoBroadcast = v; });
            AddToggle(card, ref y, T("לחבר משחקים חדשים לבד", "Connect new games by itself"), settings.AutoConnect, delegate(bool v) { settings.AutoConnect = v; });
            AddToggle(card, ref y, T("לשמור על האוזניות והמיקרופון", "Protect my headset and microphone"), settings.KeepDevices, delegate(bool v) { settings.KeepDevices = v; });
            if (!engine.InMic) // needs to hear the microphone, which stays closed then
            AddToggle(card, ref y, T("להנמיך מוזיקה כשאני מדבר", "Lower music while I speak"), settings.Duck, delegate(bool v) { settings.Duck = v; });
            AddToggle(card, ref y, T("צליל קטן בלחיצה על קיצור", "Small sound for shortcuts"), settings.Cue, delegate(bool v) { settings.Cue = v; });
            AddToggle(card, ref y, T("כפתור הסגירה רק מסתיר", "Close button only hides"), settings.HideOnClose, delegate(bool v) { settings.HideOnClose = v; });
            AddToggle(card, ref y, "English", settings.English, delegate(bool v) { settings.English = v; BeginInvoke((MethodInvoker)Build); });

            var help = Put(options, new Card(), M, 448, Col, 90, 14, false);
            Put(help, new Label2 { Text = T("לא שומעים את המוזיקה?", "Friends can't hear the music?") }, 16, 8, Col - 32, 24, 14, true);
            Put(help, new Label2 { Wrap = true, ForeColor = Look.Dim, Text = engine.InMic ? T(
                "בכל תוכנה השאר את המיקרופון הרגיל שלך. בדיסקורד כבה את Krisp. הוא חותך מוזיקה.",
                "Keep your usual microphone in every program. In Discord turn off Krisp. It cuts music.") : T(
                "בדיסקורד, בהגדרות הקול, בחר Default בתור התקן הקלט וכבה את Krisp. הוא חותך מוזיקה.",
                "In Discord's voice settings choose Default as the input device and turn off Krisp. It cuts music.") }, 16, 34, Col - 32, 48, 13, false);

            var plan = plans[options] = new Plan();
            plan.Rows.AddRange(new[] { new Control[] { micCard }, new Control[] { card } });
            BuildKeys(plan);
            plan.Rows.Add(new Control[] { help });

            updateButton = Put(options, new FlatButton(), M, 543, 218, 30, 13, false);
            updateButton.Click += delegate { InstallUpdate(); };
            ShowUpdate(null);
            shareButton = Put(options, new FlatButton { Text = T("שיתוף לחברים", "Share") }, M + 226, 543, Col - 226, 30, 13, false);
            shareButton.Click += delegate { Share(); };
            plan.Rows.AddRange(new[] { new Control[] { updateButton }, new Control[] { shareButton } });
        }

        FlatButton shareButton;

        // Copies a message with a link that downloads the newest version right away.
        void Share()
        {
            string text = T("SquadTunes: חברים שומעים את המוזיקה שלי בזמן משחק. חינם, ל־Windows 11.\nהורדה ישירה: ", "SquadTunes: friends hear my music while we play. Free, for Windows 11.\nDirect download: ") + Updater.Download;
            bool ok = true;
            try { Clipboard.SetDataObject(text, true, 5, 50); } catch (ExternalException) { ok = false; } // another program holds the clipboard
            shareButton.Text = ok ? T("הקישור הועתק", "Link copied") : T("נסה שוב", "Try again");
        }

        // ---- updates --------------------------------------------------------

        FlatButton updateButton;
        Updater.Release? update;
        bool updating;

        void ShowUpdate(string text)
        {
            string version = T("גרסה ", "v") + typeof(MainForm).Assembly.GetName().Version.ToString(3) + "  ·  ";
            updateButton.Text = text ?? (update == null ? version + T("בדיקת עדכון", "Check for an update") : T("לעדכן עכשיו לגרסה ", "Update now to version ") + update.Value.Version);
            updateButton.Fill = update != null && !updating ? Look.Live : Look.Raised; updateButton.Ink = update != null && !updating ? Look.Ink : Look.Text;
            updateButton.Invalidate();
        }

        // First press: looks for a new version. Second press: installs it and opens again.
        void InstallUpdate()
        {
            if (updating) return;
            updating = true;
            var wanted = update;
            ShowUpdate(wanted == null ? T("בודק...", "Checking...") : T("מוריד...", "Downloading..."));
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string text = null;
                bool done = false;
                try
                {
                    if (wanted == null)
                    {
                        var r = Updater.Check();
                        if (Updater.IsNewer(r.Version, typeof(MainForm).Assembly.GetName().Version)) update = r; else text = T("יש לך את הגרסה הכי חדשה", "You have the newest version");
                    }
                    else
                    {
                        int shown = -10;
                        Updater.Install(wanted.Value, Application.ExecutablePath, delegate(int p) { if (p < shown + 10) return; shown = p; Later(delegate { ShowUpdate(T("מוריד... ", "Downloading... ") + p + "%"); }); });
                        done = true;
                    }
                }
                catch (System.Net.WebException) { text = T("אין חיבור לשרת, נסה שוב", "No connection, try again"); }
                catch (System.IO.InvalidDataException) { text = wanted == null ? T("הבדיקה לא הצליחה, נסה שוב", "The check failed, try again") : T("הקובץ לא תקין, לא עדכנתי", "Bad file, nothing changed"); }
                catch (System.IO.IOException) { text = T("העדכון נכשל. נסה שוב.", "The update failed. Try again."); }
                catch (UnauthorizedAccessException) { text = T("אין הרשאה לעדכן בתיקייה", "No permission in this folder"); }
                Later(delegate
                {
                    updating = false;
                    if (!done) { ShowUpdate(text); return; }
                    // The new version asks this one to close, so voice returns within seconds.
                    settings.Save();
                    ShowUpdate(T("נפתח מחדש...", "Opening again..."));
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, engine.Broadcasting ? "--live" : "") { UseShellExecute = false }); }
                    catch (System.ComponentModel.Win32Exception) { ShowUpdate(T("מוכן. סגור ופתח מחדש", "Ready. Close and reopen")); }
                });
            });
        }

        void Later(MethodInvoker work) { try { BeginInvoke(work); } catch (InvalidOperationException) { } } // closing

        void BuildKeys(Plan plan)
        {
            var keys = Put(options, new Card(), Second, 78, Col, 306, 14, false);
            Put(keys, new Label2 { Text = T("קיצורים", "Shortcuts") }, 16, 10, 150, 28, 16, true);
            Put(keys, new FlatButton { Text = T("איפוס", "Reset") }, Col - 12 - 76, 10, 76, 28, 13, false).Click += delegate
            {
                StopCapture(); UnregisterKeys();
                foreach (int k in Settings.DefaultKeys()) FreeKey(k);
                Settings.DefaultKeys().CopyTo(settings.Keys, 0);
                RegisterKeys(); settings.Save();
            };
            string[] names = { T("הפעלה וכיבוי", "Start / stop"), T("מי שומע", "Who hears"), T("מוזיקה חזקה יותר", "Music louder"),
                T("מוזיקה חלשה יותר", "Music quieter") };
            for (int i = 0; i < Main4; i++) AddKey(keys, i, names[i], 50 + i * 42);
            keyHelp = Put(keys, new Label2 { Wrap = true, ForeColor = Look.Dim }, 16, 226, Col - 32, 74, 13, false);
            ShowKeys();

            var look = Put(options, new Card(), Second, 396, Col, 64, 14, false);
            Put(look, new Label2 { Text = T("מראה", "Look") }, 16, 15, 50, 34, 14, false);
            string[] looks = { T("כמו Windows", "Like Windows"), T("כהה", "Dark"), T("בהיר", "Light") };
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var c = Put(look, new Choice { Text = looks[i], Checked = settings.Theme == i }, i == 0 ? 70 : 116 + i * 76, 15, i == 0 ? 116 : 70, 34, 13, true);
                Share(c, i / 3f, (i + 1) / 3f);
                c.CheckedChanged += delegate { if (building || !c.Checked) return; settings.Theme = n; settings.Save(); BeginInvoke((MethodInvoker)FollowLook); };
            }
            plan.Rows.AddRange(new[] { new Control[] { keys }, new Control[] { look } });

            var credit = Put(options, new Card(), Second, 472, Col, 66, 14, false);
            plan.Rows.Add(new Control[] { credit });
            if (engine.InMic || MicSetup.Available)
            {
                Put(credit, new Label2 { Wrap = true, ForeColor = Look.Dim, Text = engine.InMic ? T("עובד על המיקרופון והאוזניות שלך. אין צורך בשום התקן נוסף.", "Works on your own microphone and headphones. No other device is needed.")
                    : T("אפשר להכניס את המוזיקה ישר למיקרופון שלך, בלי התקן נוסף.", "Music can go straight into your own microphone, without another device.") }, 16, 13, 200, 44, 13, false);
                bool install = !engine.InMic;
                Put(credit, new FlatButton { Text = install ? T("להתקין", "Set up") : T("להסיר", "Remove") }, Col - 16 - 104, 15, 104, 36, 14, false).Click += delegate { SetupMic(install); };
            }
            else Put(credit, new Label2 { Wrap = true, ForeColor = Look.Dim, Text = T(
                "המיקרופון הווירטואלי הוא VB-CABLE של VB-Audio. הוא מבוסס על תרומות, וכל תמיכה בהם מתקבלת בברכה.",
                "The virtual microphone is VB-CABLE by VB-Audio. It is donationware, all participations are welcome.") }, 16, 13, Col - 32, 44, 13, false);
            if (engine.InMic) return;
            var link = Put(options, new LinkLabel { Text = "www.vb-cable.com", LinkColor = Look.Text, ActiveLinkColor = Look.Live, TextAlign = ContentAlignment.MiddleCenter, LinkBehavior = LinkBehavior.HoverUnderline }, Second, 546, Col, 24, 13, false);
            plan.Rows.Insert(plan.Rows.Count, new Control[] { link });
            link.LinkClicked += delegate { OpenUrl(CableUrl); };
        }

        volatile bool settingUp;

        // Everything that changes is said before Windows asks for permission.
        void SetupMic(bool install)
        {
            if (settingUp) return;
            string id = null;
            try { id = Engine.RealMicrophone(""); } catch (COMException) { }
            if (install && id == null) return;
            string text = install ? T("המוזיקה תיכנס ישר למיקרופון שלך, וכל תוכנה שמשתמשת בו תשמע אותה.\n\n• Windows תבקש אישור מנהל.\n• כל השמע במחשב ייעצר לכמה שניות.\n• שיפור הקול של Windows (Voice Clarity) יכובה במיקרופון הזה.\n• בסוף נבדק שזה עובד. אם לא, הכול חוזר למה שהיה.\n\nאפשר להסיר בכל רגע. להמשיך?",
                "Music will go straight into your microphone, for every program that uses it.\n\n• Windows will ask for an administrator.\n• All sound stops for a few seconds.\n• The Windows voice enhancement (Voice Clarity) is switched off for this microphone.\n• It is checked at the end. If it does not work, everything is put back.\n\nYou can remove it at any time. Continue?")
                : T("להסיר את הרכיב ולהחזיר את המיקרופון בדיוק למה שהיה? השמע ייעצר לכמה שניות.", "Remove the component and put the microphone back exactly as it was? Sound stops for a few seconds.");
            var rtl = Look.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
            if (MessageBox.Show(this, text, "SquadTunes", MessageBoxButtons.OKCancel, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, rtl) != DialogResult.OK) return;
            settingUp = true; RefreshStatus();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var r = MicSetup.Ask(install, id);
                engine.Wake();
                Later(delegate
                {
                    settingUp = false; RefreshStatus();
                    string end = r == MicSetup.Result.NotAllowed ? null
                        : r == MicSetup.Result.Done ? install ? T("מוכן. השאר בכל המשחקים את המיקרופון הרגיל שלך. אם במשחק פתוח אין קול, פתח אותו מחדש.", "Done. Keep your usual microphone in every game. If an open game has no sound, reopen it.") : T("הוסר. המיקרופון חזר למה שהיה.", "Removed. The microphone is as it was.")
                        : r == MicSetup.Result.Undone ? T("Windows לא הפעילה את הרכיב, אז החזרתי הכול למה שהיה.", "Windows did not run the component, so everything was put back.")
                        : r == MicSetup.Result.Reboot ? T("כדי לסיים צריך להפעיל מחדש את המחשב.", "Restart the computer to finish.")
                        : r == MicSetup.Result.Refused ? T("למיקרופון הזה כבר יש רכיב של היצרן, אז לא נגעתי בו.", "This microphone already has a component of its maker, so nothing was changed.")
                        : T("זה לא הצליח.", "It did not work.");
                    if (end != null) MessageBox.Show(this, end, "SquadTunes", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, rtl);
                    Build();
                });
            });
        }

        string MicName()
        {
            try { string id = engine.InMic ? Engine.RealMicrophone("") : settings.MicId; foreach (var m in Engine.Microphones()) if (m.Id == id) return m.Name; } catch (COMException) { }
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
            var t = Put(parent, new Toggle { Text = text, Checked = on }, 12, y, Col - 24, 31, 14, false);
            t.CheckedChanged += delegate { changed(t.Checked); Push(); };
            y += 31.5f;
        }

        // ---- shortcuts ----------------------------------------------------

        int KeyAt(int slot) { return slot == DraftKey ? draft == null ? 0 : draft.Key : slot < FirstClip ? settings.Keys[slot] : clips.Items[slot - FirstClip].Key; }
        void SetKey(int slot, int key)
        {
            if (slot == DraftKey) draft.Key = key; else if (slot < FirstClip) settings.Keys[slot] = key; else clips.Items[slot - FirstClip].Key = key;
        }
        // One action per shortcut.
        void FreeKey(int key)
        {
            for (int i = 0; i < settings.Keys.Length; i++) if (settings.Keys[i] == key) settings.Keys[i] = 0;
            bool changed = false;
            foreach (var c in clips.Items) if (c.Key == key) { c.Key = 0; changed = true; }
            if (changed) SaveClipList();
        }
        void SaveClipList() { try { clips.Save(); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }

        // A name, a button that asks for a new shortcut, and one that removes it.
        void AddKey(Control parent, int slot, string name, float y)
        {
            bool narrow = slot == DraftKey;
            Put(parent, new Label2 { Text = name }, 16, y, narrow ? 60 : 126, 34, 14, false);
            var b = keyButtons[slot] = Put(parent, new FlatButton { AccessibleName = name }, narrow ? 84 : 146, y, narrow ? 216 : 154, 34, 13, false);
            b.Click += delegate { StopCapture(); UnregisterKeys(); capturing = slot; Application.AddMessageFilter(this); ShowKeys(); };
            b.LostFocus += delegate { if (capturing == slot) StopCapture(); };
            Put(parent, new FlatButton { Text = "×", AccessibleName = T("מחיקת הקיצור: ", "Remove shortcut: ") + name }, 304, y, 34, 34, 16, false).Click += delegate
            {
                StopCapture(); UnregisterKeys(); SetKey(slot, 0); RegisterKeys(); settings.Save();
            };
        }

        void RegisterKeys()
        {
            bool any = false;
            for (int i = 0; i < Count; i++)
            {
                int k = KeyAt(i);
                shared[i] = false;
                watched[i] = KeyWatcher.MustWatch(k);
                if (k != 0 && !watched[i])
                {
                    int mod = i == 2 || i == 3 ? 0 : 0x4000; // volume keys may repeat while held
                    if ((k & (int)Keys.Alt) != 0) mod |= 1;
                    if ((k & (int)Keys.Control) != 0) mod |= 2;
                    if ((k & (int)Keys.Shift) != 0) mod |= 4;
                    shared[i] = watched[i] = !RegisterHotKey(Handle, i + 1, mod, k & (int)Keys.KeyCode);
                }
                any |= watched[i];
            }
            watcher.Reset();
            watchTimer.Enabled = any; // costs nothing unless such a shortcut was chosen
            ShowKeys();
        }

        void UnregisterKeys() { watchTimer.Stop(); for (int i = 1; i <= Slots; i++) UnregisterHotKey(Handle, i); }

        void WatchKeys()
        {
            long now = Environment.TickCount;
            for (int i = 0; i < Count; i++)
                if (watched[i] && watcher.Step(i, KeyWatcher.IsDown(KeyAt(i)), i == 2 || i == 3, now)) Press(i);
        }

        void Press(int shortcut)
        {
            switch (shortcut)
            {
                case 0: SetLive(!engine.Broadcasting, true); break;
                case 1: SwitchWho(true); break;
                case 2: musicSlider.Value += 0.05f; settings.MusicVolume = musicSlider.Value; Push(); break;
                case 3: musicSlider.Value -= 0.05f; settings.MusicVolume = musicSlider.Value; Push(); break;
                case SaveKey: KeepLast(true); break;
                case StopKey: StopClips(); break;
                default: if (shortcut >= FirstClip && shortcut < Count) PlayClip(clips.Items[shortcut - FirstClip]); break;
            }
        }

        void ShowKeys()
        {
            bool single = false, any = false;
            for (int i = 0; i < Count; i++)
            {
                int k = KeyAt(i);
                any |= shared[i];
                single |= KeyWatcher.MustWatch(k) && !KeyWatcher.IsMouse(k);
                if (i >= FirstClip && i - FirstClip < tiles.Length) { var t = tiles[i - FirstClip]; t.Shortcut = k == 0 ? "" : Settings.KeyText(k); t.Clash = shared[i]; t.Invalidate(); }
            }
            for (int i = 0; i < Slots; i++)
            {
                if (keyButtons[i] == null) continue;
                int k = KeyAt(i);
                keyButtons[i].Text = capturing == i ? T("לחץ על מקש או עכבר", "Press a key or button") : k == 0 ? T("בחר קיצור", "Choose") : Settings.KeyText(k);
                keyButtons[i].Ink = capturing == i || shared[i] ? Look.Live : k == 0 ? Look.Dim : Look.Text;
                keyButtons[i].Invalidate();
            }
            keyHelp.Text = capturing >= 0 ? T("לחץ על מה שתרצה: מקש אחד, כמה מקשים יחד, או כפתור אמצעי או צדדי בעכבר. Esc לביטול.", "Press anything: one key, several together, or a middle or side mouse button. Esc cancels.")
                : any ? T("הקיצור הכתום תפוס גם בתוכנה אחרת. הוא יפעיל את שתיהן.", "Another program also uses the orange shortcut. It will trigger both.")
                : single ? T("מקש אחד בלי Ctrl או Alt פועל גם בזמן שאתה כותב בצ'אט. אם זה מפריע, בחר צירוף או כפתור בעכבר.", "A key without Ctrl or Alt also works while you type in chat. If that bothers you, choose a combination or a mouse button.")
                : T("לחץ על קיצור כדי להחליף אותו. אפשר לבחור כל מקש, צירוף מקשים או כפתור צדדי בעכבר.", "Click a shortcut to change it. Any key, combination or side mouse button works.");
        }

        void StopCapture()
        {
            if (capturing < 0) return;
            capturing = -1;
            Application.RemoveMessageFilter(this);
            RegisterKeys();
        }

        void Choose(Keys data)
        {
            if (capturing != DraftKey) FreeKey((int)data); // the draft takes it only when saved
            SetKey(capturing, (int)data);
            StopCapture(); settings.Save(); RefreshStatus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys data)
        {
            if (capturing < 0) return base.ProcessCmdKey(ref msg, data);
            Keys key = data & Keys.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return true;
            if (key == Keys.Escape) StopCapture(); else Choose(data);
            return true;
        }

        // Middle and side mouse buttons, only while a shortcut is being chosen.
        public bool PreFilterMessage(ref Message m)
        {
            if (capturing < 0 || (m.Msg != 0x0207 && m.Msg != 0x020B)) return false;
            Keys button = m.Msg == 0x0207 ? Keys.MButton : ((m.WParam.ToInt64() >> 16) & 0xFFFF) == 1 ? Keys.XButton1 : Keys.XButton2;
            Choose(button | ModifierKeys);
            return true;
        }
    }
}
