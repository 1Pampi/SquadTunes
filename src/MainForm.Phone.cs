using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace SquadTunes
{
    // The phone page: a remote control over the home network, and music from the phone over Bluetooth.
    sealed partial class MainForm
    {
        readonly BluetoothPhone bluetooth = new BluetoothPhone();
        RemoteServer remote;
        string remoteProblem;
        DateTime remoteUsed, addressChecked;
        Panel phone;
        QrView qr;
        Label2 remoteHelp, phoneHelp;
        FlatButton newKey;
        ProgramList phones;

        bool RemoteActive { get { return (DateTime.Now - remoteUsed).TotalSeconds < 6; } }

        void BuildPhone()
        {
            Put(phone, new Label2 { Text = T("טלפון", "Phone") }, M, 18, 300, 36, 22, true);
            Put(phone, new FlatButton { Text = T("חזרה", "Back") }, W - M - 104, 20, 104, 36, 14, false).Click += delegate { Page(main); };

            var card = Put(phone, new Card(), M, 78, Col, 466, 14, false);
            Put(card, new Label2 { Text = T("שלט מהטלפון", "Phone remote") }, 16, 10, Col - 32, 28, 16, true);
            var allow = Put(card, new Toggle { Text = T("לאפשר שליטה מהטלפון", "Allow control from a phone"), Checked = settings.Remote }, 12, 44, Col - 24, 32, 14, false);
            allow.CheckedChanged += delegate { settings.Remote = allow.Checked; settings.Save(); KeepRemote(true); };
            qr = Put(card, new QrView { AccessibleName = T("קוד לסריקה בטלפון", "Code to scan with the phone") }, (Col - 210) / 2, 88, 210, 210, 14, false); Share(qr, 0.5f, 0.5f);
            remoteHelp = Put(card, new Label2 { Wrap = true, ForeColor = Look.Dim }, 16, 310, Col - 32, 96, 13, false);
            newKey = Put(card, new FlatButton { Text = T("קוד חדש, וניתוק כל הטלפונים", "New code, disconnect all phones") }, 16, 416, Col - 32, 34, 13, false);
            newKey.Click += delegate { settings.RemoteKey = ""; KeepRemote(true); };

            var music = Put(phone, new Card(), Second, 78, Col, 466, 14, false);
            Put(music, new Label2 { Text = T("שירים מהטלפון", "Music from the phone") }, 16, 10, Col - 32, 28, 16, true);
            phones = AddList(music, 156, T("טלפונים", "Phones"));
            phones.EmptyText = T("עוד לא חובר טלפון בבלוטות׳", "No phone is paired yet");
            phones.IsOn = delegate(ProgramInfo p) { return bluetooth.Wanted == p.Exe; };
            phones.Note = delegate(ProgramInfo p) { return bluetooth.Wanted != p.Exe ? "" : bluetooth.Connected ? T("מחובר", "Connected") : T("מתחבר...", "Connecting..."); };
            phones.NoteInk = delegate { return bluetooth.Connected ? Look.Good : Look.Dim; };
            phones.Switched = delegate(ProgramInfo p) { if (bluetooth.Wanted == p.Exe) bluetooth.Disconnect(); else bluetooth.Connect(p.Exe); RefreshPhone(); };
            phoneHelp = Put(music, new Label2 { Wrap = true, ForeColor = Look.Dim }, 16, 212, Col - 32, 192, 13, false);
            Put(music, new FlatButton { Text = T("הגדרות הבלוטות׳ של Windows", "Windows Bluetooth settings") }, 16, 416, Col - 32, 34, 13, false).Click += delegate { OpenUrl("ms-settings:bluetooth"); };
            var plan = plans[phone] = new Plan();
            plan.Rows.AddRange(new[] { new Control[] { card }, new Control[] { music } });
            RefreshPhone();
        }

        // Starts, stops or moves the remote when the setting or the network address changes.
        void KeepRemote(bool now)
        {
            if (!now && (!settings.Remote || (DateTime.Now - addressChecked).TotalSeconds < 15)) return;
            addressChecked = DateTime.Now;
            IPAddress address = settings.Remote ? RemoteServer.HomeAddress() : null;
            if (now || remote == null || !remote.Address.Equals(address))
            {
                if (remote != null) remote.Dispose();
                remote = null; remoteProblem = null;
                if (settings.Remote && address == null) remoteProblem = T("המחשב לא מחובר לרשת ביתית.", "This computer is not in a home network.");
                if (address != null)
                {
                    if (settings.RemoteKey.Length != 32) { settings.RemoteKey = RemoteServer.NewKey(); settings.Save(); }
                    try { remote = new RemoteServer(address, RemoteServer.Port, settings.RemoteKey, RemotePage(), FromPhone); }
                    catch (SocketException e) { remoteProblem = T("השלט לא נפתח: ", "The remote did not start: ") + e.Message; }
                }
            }
            RefreshPhone();
        }

        static string RemotePage()
        {
            using (var s = typeof(MainForm).Assembly.GetManifestResourceStream("remote.html")) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        void RefreshPhone()
        {
            if (phone == null || !phone.Visible || phoneHelp == null) return;
            qr.Show(remote == null ? null : remote.Link);
            newKey.Visible = remote != null;
            string s = remoteProblem ?? (remote == null
                ? T("הדלק, סרוק את הקוד, ותוכל להפעיל, לעצור ולשנות עוצמה מהטלפון.", "Turn on and scan the code to start, stop and change volume from your phone.")
                : T("סרוק עם מצלמת הטלפון. הטלפון צריך להיות באותו אינטרנט ביתי. אם Windows שואלת, אשר את הגישה.\n\nהקוד סודי: מי שסרק אותו יכול לשלוט ב־SquadTunes.", "Scan with the phone's camera. The phone must be on the same home network. If Windows asks, allow access.\n\nThe code is secret: whoever scans it can control SquadTunes."));
            if (remoteHelp.Text != s) remoteHelp.Text = s;

            var found = bluetooth.Phones;
            bool same = found.Length == phones.Items.Count;
            for (int i = 0; same && i < found.Length; i++) same = ((ProgramInfo)phones.Items[i]).Exe == found[i].Id;
            if (same) phones.Invalidate();
            else { phones.Items.Clear(); foreach (var p in found) phones.Items.Add(new ProgramInfo { Exe = p.Id, Name = p.Name == "" ? T("טלפון", "Phone") : p.Name }); }
            s = !bluetooth.Supported ? T("ל־Windows הזאת אין תמיכה בזה. צריך Windows 10 בגרסה 2004 ומעלה.", "This Windows version does not support it. Windows 10 version 2004 or newer is needed.")
                : !bluetooth.RadioOn ? T("הבלוטות׳ במחשב כבוי. הדלק אותו בהגדרות.", "Bluetooth is off on this computer. Turn it on in the settings.")
                : bluetooth.Error != null ? T("הטלפון לא ענה. הדלק בו בלוטות׳, קרב אותו למחשב ונסה שוב.", "The phone did not answer. Turn on its Bluetooth, bring it closer and try again.")
                : bluetooth.Connected ? T("הטלפון מחובר. נגן בו שיר, והוא יישמע במחשב.", "The phone is connected. Play a song on it, and it is heard on the computer.")
                : T("1. חבר את הטלפון פעם אחת בהגדרות הבלוטות׳ של Windows.\n2. הדלק כאן את המתג שלו.\n3. נגן שיר בטלפון.", "1. Pair the phone once in the Windows Bluetooth settings.\n2. Turn on its switch here.\n3. Play a song on the phone.");
            if (phoneHelp.Text != s) phoneHelp.Text = s;
        }

        // Runs on a network thread; the window does the work.
        string FromPhone(string action, string value)
        {
            try
            {
                var wait = BeginInvoke(new Func<string, string, string>(Command), action, value);
                return wait.AsyncWaitHandle.WaitOne(3000) ? (string)EndInvoke(wait) : null;
            }
            catch (InvalidOperationException) { return null; } // closing
        }

        string Command(string action, string value)
        {
            remoteUsed = DateTime.Now;
            float v;
            bool number = float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 100;
            switch (action)
            {
                case "state": break;
                case "live": if (settings.Program != "") SetLive(value == "1", false); break;
                case "who": (value == "friends" ? friends : everyone).Checked = true; break;
                case "mine": if (!number) return null; hearSlider.Value = v / 100; SetHear(); break;
                case "theirs": if (!number) return null; musicSlider.Value = v / 100; settings.MusicVolume = musicSlider.Value; Push(); break;
                case "program":
                    foreach (ProgramInfo p in programs.Items) if (p.Exe == value) { programs.Switched(p); programs.Invalidate(); break; }
                    break;
                case "clip": { var c = clips.Items.Find(delegate(Clip x) { return x.Id == value; }); if (c != null) PlayClip(c); break; }
                case "clipstop": StopClips(); break;
                case "clipsave": KeepLast(false); break;
                case "picture": return PictureForPhone(value);
                default: return null;
            }
            if ((DateTime.Now - listed).TotalSeconds > 4) RefreshPrograms();
            RefreshStatus();
            var b = new StringBuilder("{\"english\":").Append(settings.English ? "true" : "false")
                .Append(",\"live\":").Append(engine.Broadcasting ? "true" : "false").Append(",\"sending\":").Append(status.ForeColor == Look.Good ? "true" : "false")
                .Append(",\"onlyFriends\":").Append(settings.OnlyFriends ? "true" : "false").Append(",\"status\":").Append(RemoteServer.Quote(status.Text))
                .Append(",\"mine\":").Append(Math.Round(hearSlider.Value * 100)).Append(",\"theirs\":").Append(Math.Round(settings.MusicVolume * 100)).Append(",\"programs\":[");
            for (int i = 0; i < programs.Items.Count; i++)
            {
                var p = (ProgramInfo)programs.Items[i];
                b.Append(i == 0 ? "" : ",").Append("{\"exe\":").Append(RemoteServer.Quote(p.Exe)).Append(",\"name\":").Append(RemoteServer.Quote(p.Name))
                    .Append(",\"playing\":").Append(p.Playing ? "true" : "false").Append(",\"on\":").Append(Settings.Has(settings.Program, p.Exe) ? "true" : "false").Append('}');
            }
            b.Append(']'); ClipsForPhone(b);
            return b.Append('}').ToString();
        }
    }

    // Shows the link as a QR code on white, or an empty frame.
    sealed class QrView : Control
    {
        bool[,] code; string shown;
        public QrView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); TabStop = false; AccessibleRole = AccessibleRole.Graphic; }
        public void Show(string link)
        {
            if (link == shown) return;
            shown = link; code = link == null ? null : Qr.Make(link); Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(12), code == null ? Look.Line : Color.White);
            if (code == null) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            int dot = Width / (Qr.Size + 8), left = (Width - dot * Qr.Size) / 2;
            for (int y = 0; y < Qr.Size; y++) for (int x = 0; x < Qr.Size; x++) if (code[x, y]) e.Graphics.FillRectangle(Brushes.Black, left + x * dot, left + y * dot, dot, dot);
        }
    }
}
