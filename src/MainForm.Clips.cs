using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SquadTunes
{
    // The sound board: a page of clips and a page that cuts one.
    sealed partial class MainForm
    {
        const int PictureW = 320, PictureH = 180;

        // What the editor is working on. It outlives a rebuilt window.
        sealed class Draft
        {
            public Clip Old;            // null for a new one
            public string File;         // either a file on the computer
            public short[] Sound;       // or a sound in memory
            public string Name = "";
            public int Key;
            public double From, To, Length;
            public float[] Peaks = new float[0];
            public bool Video, Reading, Saving, PictureChanged, Closed;
            public Bitmap Picture;
            public float Moment;        // the picture's place in the chosen part
            public double Wanted = -1;  // the next moment of the video to show
            public bool Framing;
            public string Problem;
        }

        readonly ClipStore clips = new ClipStore(Path.Combine(Settings.Folder, "clips"));
        readonly Dictionary<string, Image> pictures = new Dictionary<string, Image>();
        Panel board, editor, shelf;
        Label2 boardHelp, cutTime, cutHelp;
        FlatButton stopClips, keepLast, hearCut, saveCut;
        ClipTile[] tiles = new ClipTile[0];
        WaveView wave;
        PictureView face;
        Clip playing;
        Draft draft;
        bool hearing;
        string boardNote;
        DateTime boardNoteUntil;

        bool ClipSounds { get { return engine.ClipFriends.Playing || engine.ClipMine.Playing; } }

        void LoadClips() { clips.Load(); SetClipGain(); }
        void SetClipGain() { engine.ClipFriends.Gain = engine.ClipMine.Gain = settings.ClipVolume * settings.ClipVolume * 2; }

        // ---- the board ----------------------------------------------------

        void BuildBoard()
        {
            Put(board, new Label2 { Text = T("לוח צלילים", "Sound board") }, M, 18, 300, 36, 22, true);
            Put(board, new FlatButton { Text = T("חזרה", "Back") }, W - M - 104, 20, 104, 36, 14, false).Click += delegate { Page(main); };

            var add = Put(board, new FlatButton { Text = T("+ מקובץ", "+ From a file"), Fill = Look.Live, Ink = Look.Ink }, M, 68, 150, 40, 14, true);
            add.Click += delegate { PickFile(); };
            keepLast = Put(board, new FlatButton { Text = T("לשמור את 30 השניות האחרונות", "Keep the last 30 seconds") }, M + 160, 68, 260, 40, 14, false);
            keepLast.Click += delegate { KeepLast(false); };
            stopClips = Put(board, new FlatButton { Text = T("עצור הכול", "Stop all") }, W - M - 150, 68, 150, 40, 14, false);
            stopClips.Click += delegate { StopClips(); };

            shelf = Put(board, new Panel { AutoScroll = true, BackColor = Look.Back }, M, 122, W - 2 * M, 288, 14, false);
            ThemeBars(shelf);
            board.AllowDrop = true;
            board.DragEnter += delegate(object s, DragEventArgs e) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            board.DragDrop += delegate(object s, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) BeginInvoke((MethodInvoker)delegate { OpenFile(files[0]); }); // Explorer waits until this returns
            };
            boardHelp = Put(board, new Label2 { Center = true, ForeColor = Look.Dim }, M, 414, W - 2 * M, 24, 13, false);

            var who = Put(board, new Card(), M, 446, Col, 114, 14, false);
            Put(who, new Label2 { Text = T("מי שומע את הקטעים?", "Who hears the clips?") }, 16, 8, Col - 32, 24, 14, true);
            string[] names = { T("כולם", "Everyone"), T("רק החברים", "Only friends"), T("רק אני", "Only me") };
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var c = Put(who, new Choice { Text = names[i], Checked = settings.ClipWho == i }, 6 + i * 113, 34, 110, 32, 13, true); Share(c, i / 3f, (i + 1) / 3f);
                c.CheckedChanged += delegate { if (!building && c.Checked) { settings.ClipWho = n; settings.Save(); } };
            }
            string volume = T("עוצמה", "Volume");
            Put(who, new Label2 { Text = volume }, 16, 76, 60, 26, 14, false);
            var slider = Put(who, new Slider { Min = 0.05f, Value = settings.ClipVolume, AccessibleName = volume }, 80, 75, Col - 92, 28, 14, false);
            slider.Changed += delegate { settings.ClipVolume = slider.Value; SetClipGain(); saveTimer.Stop(); saveTimer.Start(); };

            var keys = Put(board, new Card(), Second, 446, Col, 114, 14, false);
            AddKey(keys, SaveKey, T("לשמור 30 שניות", "Keep 30 seconds"), 16);
            AddKey(keys, StopKey, T("עצור הכול", "Stop all"), 62);
            var plan = plans[board] = new Plan { Grows = shelf, Squeeze = new[] { new[] { 130f, 240, 140 } } };
            Slim(shelf, 264); Lines(Slim(boardHelp, 38));
            plan.Rows.AddRange(new[] { new Control[] { add, stopClips }, new Control[] { keepLast }, new Control[] { shelf }, new Control[] { boardHelp }, new Control[] { who }, new Control[] { keys } });
            FillShelf();
        }

        void FillShelf()
        {
            if (shelf == null) return;
            int top = -shelf.AutoScrollPosition.Y;
            shelf.SuspendLayout();
            shelf.AutoScrollPosition = Point.Empty;
            var old = new List<Control>(); foreach (Control c in shelf.Controls) old.Add(c);
            shelf.Controls.Clear(); foreach (var c in old) c.Dispose();
            tiles = new ClipTile[clips.Items.Count];
            for (int i = 0; i < tiles.Length; i++)
            {
                var c = clips.Items[i];
                var t = tiles[i] = Put(shelf, new ClipTile { Text = c.Name, Picture = PictureOf(c), AccessibleName = c.Name }, 0, 0, 132, 124, 14, true);
                t.Click += delegate { PlayClip(c); };
                t.Edit += delegate { EditClip(c); };
            }
            if (tiles.Length == 0)
                Put(shelf, new Label2 { Wrap = true, Center = true, ForeColor = Look.Dim, Text = T(
                    "אין עדיין קטעים.\n\nגרור לכאן שיר או סרטון מהמחשב,\nאו לחץ בזמן שידור על ״לשמור את 30 השניות האחרונות״.",
                    "No clips yet.\n\nDrag a song or a video here,\nor press \"Keep the last 30 seconds\" while sharing.") }, 60, 90, W - 2 * M - 120, 110, 15, false);
            PlaceTiles();
            shelf.ResumeLayout();
            shelf.AutoScrollPosition = new Point(0, top);
            ShowKeys();
        }

        // As many in a row as fit, and the rest of the width is shared between them.
        void PlaceTiles()
        {
            const float gap = 8;
            float w = shelf.Width / Look.Scale;
            int top = shelf.AutoScrollPosition.Y;
            if (tiles.Length == 0)
            {
                foreach (Control c in shelf.Controls) c.SetBounds(Look.S(10), Math.Max(0, (shelf.Height - Look.S(130)) / 2), shelf.Width - Look.S(20), Look.S(130));
                return;
            }
            int across = 1; float each = 0, high = 0, wide = w;
            for (int pass = 0; pass < 2; pass++) // the second time with room for the scroll bar
            {
                across = Math.Max(2, (int)((wide + gap + 0.5f) / (132 + gap)));
                each = (wide - gap * (across - 1)) / across; high = each * 9 / 16 + 50;
                if (((tiles.Length + across - 1) / across) * (high + gap) - gap <= shelf.Height / Look.Scale + 0.5f) break;
                wide = w - SystemInformation.VerticalScrollBarWidth / Look.Scale;
            }
            for (int i = 0; i < tiles.Length; i++)
            {
                float x = i % across * (each + gap);
                int left = Look.S(Look.Rtl ? wide - x - each : x), right = Look.S(Look.Rtl ? wide - x : x + each); // never one point too wide
                tiles[i].SetBounds(left, Look.S(i / across * (high + gap)) + top, right - left, Look.S(high));
            }
        }

        // Reads a picture once and leaves the file free.
        Image PictureOf(Clip c)
        {
            Image p; string key = c.Id + "." + c.Picture;
            if (c.Picture == 0 || pictures.TryGetValue(key, out p)) return c.Picture == 0 ? null : pictures[key];
            try { using (var s = new MemoryStream(File.ReadAllBytes(clips.PicturePath(c)))) using (var i = Image.FromStream(s)) p = Cover(i); }
            catch (IOException) { p = null; } catch (UnauthorizedAccessException) { p = null; } catch (ArgumentException) { p = null; }
            return pictures[key] = p;
        }

        // Fills the frame without changing the proportions.
        static Bitmap Cover(Image i)
        {
            var b = new Bitmap(PictureW, PictureH, PixelFormat.Format24bppRgb);
            float k = Math.Max((float)PictureW / i.Width, (float)PictureH / i.Height), w = i.Width * k, h = i.Height * k;
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Look.Raised); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(i, (PictureW - w) / 2, (PictureH - h) / 2, w, h);
            }
            return b;
        }

        // The same press again stops it.
        void PlayClip(Clip c)
        {
            if (playing == c && ClipSounds) { StopClips(); return; }
            var sound = clips.Sound(c);
            if (sound == null) { Note(T("הקובץ של הקטע חסר.", "The file of this clip is missing.")); return; }
            playing = c; hearing = false;
            Play(sound, settings.ClipWho != 2, settings.ClipWho != 1);
        }

        void Play(short[] sound, bool friends, bool me)
        {
            if (friends) engine.ClipFriends.Start(sound); else engine.ClipFriends.Stop();
            if (me) engine.ClipMine.Start(sound); else engine.ClipMine.Stop();
            engine.Wake(); RefreshClips();
        }

        void StopClips() { engine.ClipFriends.Stop(); engine.ClipMine.Stop(); playing = null; hearing = false; RefreshClips(); }

        void Note(string text) { boardNote = text; boardNoteUntil = DateTime.Now.AddSeconds(6); RefreshClips(); }

        // What was just shared becomes a clip. No window opens, because the user is in a game.
        void KeepLast(bool fromKey)
        {
            string name = T("קטע ", "Clip ") + (clips.Items.Count + 1);
            ThreadPool.QueueUserWorkItem(delegate
            {
                var sound = engine.Recent.Take();
                if (sound != null) ClipSound.Finish(sound);
                Later(delegate
                {
                    string problem = sound == null ? T("אין עדיין מה לשמור. זה עובד בזמן שידור.", "Nothing to keep yet. It works while you share.") : null;
                    if (problem == null)
                        try { clips.Put(new Clip { Name = name }, sound); }
                        catch (IOException) { problem = ClipProblem(); }
                        catch (UnauthorizedAccessException) { problem = ClipProblem(); }
                    if (fromKey && settings.Cue) Cue.Play(problem == null);
                    if (problem == null) FillShelf();
                    Note(problem ?? T("נשמר: ", "Saved: ") + name);
                });
            });
        }

        string ClipProblem()
        {
            return clips.Items.Count >= ClipStore.MaxClips ? T("הלוח מלא. מחק קטע כדי להוסיף חדש.", "The board is full. Delete a clip to add another.") : T("השמירה לא הצליחה. בדוק שיש מקום בדיסק.", "Saving failed. Check that the disk has room.");
        }

        void RefreshClips()
        {
            bool sounds = ClipSounds;
            if (!sounds) { playing = null; hearing = false; }
            if (!Visible) return;
            float at = engine.ClipFriends.Playing ? engine.ClipFriends.Progress : engine.ClipMine.Progress;
            if (board != null && board.Visible)
            {
                for (int i = 0; i < tiles.Length && i < clips.Items.Count; i++) tiles[i].ShowProgress(clips.Items[i] == playing ? at : -1);
                string s = DateTime.Now < boardNoteUntil ? boardNote
                    : engine.Checked && !engine.CableFound && settings.ClipWho != 2 ? T("החברים עוד לא שומעים. נשארה ההתקנה במיקרופון, בעמוד הראשי.", "Friends can't hear yet. Finish the microphone setup on the main page.")
                    : clips.Items.Count == 0 ? "" : T("לחיצה מנגנת, ולחיצה נוספת עוצרת. שלוש הנקודות: עריכה, תמונה ומקש.", "Click to play, click again to stop. The three dots: edit, picture and key.");
                if (boardHelp.Text != s) boardHelp.Text = s;
            }
            if (editor != null && editor.Visible && draft != null)
            {
                wave.ShowCursor(hearing ? engine.ClipMine.Progress : -1);
                string s = hearing ? T("■  עצור", "■  Stop") : T("▶  לשמוע", "▶  Listen");
                if (hearCut.Text != s) hearCut.Text = s;
            }
        }

        // ---- the editor ---------------------------------------------------

        void PickFile()
        {
            using (var d = new OpenFileDialog { Title = T("בחר שיר או סרטון", "Choose a song or a video"),
                Filter = T("שמע ווידאו", "Sound and video") + "|*.mp3;*.m4a;*.wav;*.wma;*.flac;*.aac;*.ogg;*.opus;*.mp4;*.mov;*.m4v;*.mkv;*.webm;*.avi;*.wmv|" + T("כל הקבצים", "All files") + "|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK) OpenFile(d.FileName);
        }

        void OpenFile(string file)
        {
            var d = new Draft { File = file, Name = ClipStore.CleanName(Path.GetFileNameWithoutExtension(file)), Reading = true };
            StartDraft(d);
            ThreadPool.QueueUserWorkItem(delegate
            {
                // The file may be anything, and its decoder may come from another company.
                try
                {
                    using (var m = new MediaFile(file))
                    {
                        double length = m.Duration; bool video = m.HasVideo;
                        Later(delegate { d.Length = length; d.Video = video; d.To = Math.Min(length, 15); ShowDraft(d); if (video) WantFrame(d); });
                        int shown = Environment.TickCount;
                        var peaks = m.Peaks(3 * 3600, delegate(List<float> soFar)
                        {
                            if (Environment.TickCount - shown > 700) { shown = Environment.TickCount; var part = soFar.ToArray(); Later(delegate { if (d.Reading) { d.Peaks = part; ShowDraft(d); } }); }
                            return !d.Closed;
                        });
                        Later(delegate
                        {
                            d.Peaks = peaks; d.Reading = false; d.Length = (double)peaks.Length / MediaFile.PeakRate;
                            if (d.Length < WaveView.MinLength) d.Problem = T("אין בקובץ הזה קול.", "This file has no sound.");
                            if (d.To <= d.From || d.To > d.Length) { d.From = Math.Min(d.From, Math.Max(0, d.Length - 15)); d.To = Math.Min(d.Length, d.From + 15); }
                            ShowDraft(d);
                        });
                    }
                }
                catch (Exception) { Later(delegate { d.Reading = false; d.Problem = T("לא הצלחתי לקרוא את הקובץ הזה, או שאין בו קול. נסה קובץ מסוג אחר, למשל MP4 או MP3.", "This file could not be read, or it has no sound. Try another kind, such as MP4 or MP3."); ShowDraft(d); }); }
            });
        }

        void EditClip(Clip c)
        {
            var sound = clips.Sound(c);
            if (sound == null) { Note(T("הקובץ של הקטע חסר.", "The file of this clip is missing.")); return; }
            var d = new Draft { Old = c, Sound = sound, Name = c.Name, Key = c.Key, Length = sound.Length / 2.0 / ClipStore.Rate, Peaks = PeaksOf(sound) };
            d.To = d.Length;
            var p = PictureOf(c); if (p != null) d.Picture = new Bitmap(p);
            StartDraft(d);
        }

        static float[] PeaksOf(short[] sound)
        {
            const int step = ClipStore.Rate / MediaFile.PeakRate * 2;
            var peaks = new float[(sound.Length + step - 1) / step];
            for (int i = 0; i < sound.Length; i++) { float v = Math.Abs((int)sound[i]) / 32768f; if (v > peaks[i / step]) peaks[i / step] = v; }
            return peaks;
        }

        void StartDraft(Draft d)
        {
            CloseDraft(); StopClips();
            draft = d; RebuildEditor(); Page(editor);
        }

        void CloseDraft() { if (draft != null) { draft.Closed = true; if (hearing) StopClips(); draft = null; } }

        void RebuildEditor()
        {
            var old = new List<Control>(); foreach (Control c in editor.Controls) old.Add(c);
            editor.Controls.Clear(); foreach (var c in old) c.Dispose();
            BuildEditor();
        }

        void BuildEditor()
        {
            keyButtons[DraftKey] = null;
            var d = draft;
            if (d == null) return;
            Put(editor, new Label2 { Text = d.Old == null ? T("קטע חדש", "New clip") : T("עריכת קטע", "Edit clip") }, M, 18, 300, 36, 22, true);
            Put(editor, new FlatButton { Text = T("ביטול", "Cancel") }, W - M - 104, 20, 104, 36, 14, false).Click += delegate { CloseDraft(); Page(board); };

            var cut = Put(editor, new Card(), M, 70, W - 2 * M, 230, 14, false);
            cutTime = Slim(Put(cut, new Label2(), 16, 10, 440, 28, 15, true), 16, 10, 0, 28); Slim(cut, 292);
            hearCut = Put(cut, new FlatButton { Text = T("▶  לשמוע", "▶  Listen") }, W - 2 * M - 16 - 130, 8, 130, 32, 14, false);
            Slim(hearCut, 16, 242, 0, 36);
            hearCut.Click += delegate { HearCut(); };
            wave = Put(cut, new WaveView { AccessibleName = T("התחלה וסוף", "Start and end") }, 16, 50, W - 2 * M - 32, 144, 14, false);
            Slim(wave, 16, 50, 0, 144);
            wave.Changed += delegate { d.From = wave.From; d.To = wave.To; ShowCut(d); if (d.Video) WantFrame(d); };
            cutHelp = Lines(Slim(Put(cut, new Label2 { Center = true }, 16, 200, W - 2 * M - 32, 22, 13, false), 16, 199, 0, 38));

            var look = Put(editor, new Card(), M, 312, Col, 152, 14, false);
            face = Put(look, new PictureView { AccessibleName = T("תמונה", "Picture") }, 14, 14, 160, 90, 14, false);
            Put(look, new FlatButton { Text = T("תמונה מהמחשב", "Picture from a file") }, 186, 14, 150, 34, 13, false).Click += delegate { PickPicture(d); };
            Put(look, new FlatButton { Text = T("בלי תמונה", "No picture") }, 186, 54, 150, 34, 13, false).Click += delegate { SetPicture(d, null); };
            if (d.Video)
            {
                string moment = T("רגע מהסרטון", "Moment in the video");
                Put(look, new Label2 { Text = moment, ForeColor = Look.Dim }, 14, 114, 104, 26, 13, false);
                var slider = Put(look, new Slider { Value = d.Moment, AccessibleName = moment }, 118, 113, Col - 128, 28, 14, false);
                slider.Changed += delegate { d.Moment = slider.Value; WantFrame(d); };
            }

            var info = Put(editor, new Card(), Second, 312, Col, 152, 14, false);
            Put(info, new Label2 { Text = T("שם", "Name") }, 16, 20, 60, 30, 14, false);
            var box = Put(info, new Panel { BackColor = Look.Raised }, 84, 18, Col - 100, 34, 14, false);
            var name = new TextBox { BorderStyle = BorderStyle.None, BackColor = Look.Raised, ForeColor = Look.Text, MaxLength = 40, Text = d.Name, AccessibleName = T("שם", "Name"), Font = Look.Font(15, false) };
            box.Controls.Add(name); name.SetBounds(Look.S(10), (box.Height - name.Height) / 2, box.Width - Look.S(20), name.Height); name.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            name.TextChanged += delegate { d.Name = name.Text; face.Text = name.Text; };
            AddKey(info, DraftKey, T("מקש", "Key"), 66);
            Put(info, new Label2 { ForeColor = Look.Dim, Text = T("אפשר גם צירוף מקשים או כפתור צדדי בעכבר.", "A combination or a side mouse button also works.") }, 16, 110, Col - 32, 24, 13, false);

            saveCut = Put(editor, new FlatButton { Corner = 14, Fill = Look.Live, Ink = Look.Ink }, M, 476, d.Old == null ? W - 2 * M : W - 2 * M - 192, 62, 19, true);
            saveCut.Click += delegate { SaveDraft(d); };
            FlatButton remove = null;
            if (d.Old != null) { remove = Put(editor, new FlatButton { Corner = 14, Text = T("מחיקה", "Delete") }, W - M - 180, 476, 180, 62, 14, false); remove.Click += delegate { DeleteClip(d.Old); }; }
            var plan = plans[editor] = new Plan();
            plan.Rows.AddRange(new[] { new Control[] { cut }, new Control[] { look }, new Control[] { info }, remove == null ? new Control[] { saveCut } : new Control[] { saveCut, remove } });
            if (!building && editor.Visible) Arrange(editor);
            ShowDraft(d); ShowKeys();
        }

        void ShowDraft(Draft d)
        {
            if (d != draft) return;
            if (d.Video && !HasMoment()) { RebuildEditor(); return; } // the file turned out to be a video
            wave.Show(d.Peaks, d.Length); if (d.To > d.From) wave.Select(d.From, d.To);
            wave.Enabled = d.Problem == null && d.Length > 0;
            face.Picture = d.Picture; face.Text = d.Name; face.Invalidate();
            ShowCut(d);
        }

        bool HasMoment() { foreach (Control c in face.Parent.Controls) if (c is Slider) return true; return false; }

        static string Moment(double t) { return (int)t / 60 + ":" + (t % 60).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture); }

        void ShowCut(Draft d)
        {
            cutTime.Text = d.Length <= 0 ? "" : (d.To - d.From).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + T(" שניות   ·   מ־\u200E", " seconds   ·   ") + Moment(d.From) + T(" עד \u200E", " to ") + Moment(d.To);
            cutHelp.ForeColor = d.Problem != null ? Look.Live : Look.Dim;
            cutHelp.Text = d.Problem ?? (d.Reading ? T("קורא את הקובץ...", "Reading the file...")
                : d.Length > 90 ? T("גרור את שני הקווים הלבנים. הפס למטה מזיז בתוך הקובץ. עד דקה.", "Drag the two white lines. The strip below moves through the file. Up to a minute.")
                : T("גרור את שני הקווים הלבנים כדי לבחור התחלה וסוף. עד דקה.", "Drag the two white lines to choose the start and the end. Up to a minute."));
            bool ready = !d.Saving && d.To - d.From >= WaveView.MinLength - 0.001 && (d.Problem == null || d.Peaks.Length > 0);
            // A long file can be used while the rest of it is still being drawn.
            saveCut.Enabled = ready; hearCut.Enabled = !d.Saving && d.To > d.From;
            string s = d.Saving ? T("שומר...", "Saving...") : T("שמירה", "Save");
            if (saveCut.Text != s) saveCut.Text = s; else saveCut.Invalidate();
            saveCut.Fill = ready ? Look.Live : Look.Raised;
        }

        // The chosen part, evened out. Runs on a worker thread; null when the file cannot be read any more.
        static short[] Cut(Draft d, double from, double to)
        {
            short[] cut;
            if (d.Sound != null)
            {
                int a = (int)(from * ClipStore.Rate) * 2, n = Math.Min(d.Sound.Length - a, (int)((to - from) * ClipStore.Rate + 0.5) * 2);
                if (n <= 0) return null;
                cut = new short[n]; Array.Copy(d.Sound, a, cut, 0, n);
            }
            else
            {
                try { using (var m = new MediaFile(d.File)) cut = m.Read(from, to - from); }
                catch (Exception) { return null; } // the file or its decoder
                if (cut.Length == 0) return null;
            }
            ClipSound.Finish(cut);
            return cut;
        }

        void HearCut()
        {
            var d = draft;
            if (hearing) { StopClips(); return; }
            double from = d.From, to = d.To;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var sound = Cut(d, from, to);
                Later(delegate { if (d.Closed || sound == null) return; playing = null; hearing = true; Play(sound, false, true); });
            });
        }

        void SaveDraft(Draft d)
        {
            if (d.Saving || !saveCut.Enabled) return;
            StopCapture(); StopClips();
            d.Saving = true; d.Problem = null; ShowCut(d);
            double from = d.From, to = d.To;
            bool same = d.Old != null && from <= 0 && to >= d.Length - 0.001;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var sound = same ? null : Cut(d, from, to);
                Later(delegate
                {
                    d.Saving = false;
                    if (d.Closed) return;
                    if (sound == null && !same) { d.Problem = T("הקובץ כבר לא נקרא. בדוק שהוא עדיין במקום.", "The file can no longer be read. Check that it is still there."); ShowCut(d); return; }
                    if (StoreDraft(d, sound)) { CloseDraft(); FillShelf(); Page(board); } else { d.Problem = ClipProblem(); ShowCut(d); }
                });
            });
        }

        bool StoreDraft(Draft d, short[] sound)
        {
            var c = d.Old ?? new Clip();
            UnregisterKeys();
            try
            {
                c.Name = ClipStore.CleanName(d.Name); if (c.Name == "") c.Name = T("קטע", "Clip");
                clips.Put(c, sound);
                d.Old = c; // trying again after a problem must not add another one
                if (d.Key != 0) FreeKey(d.Key);
                c.Key = d.Key;
                if (d.PictureChanged)
                {
                    if (d.Picture == null) c.Picture = 0;
                    else { d.Picture.Save(clips.PicturePath(c), ImageFormat.Jpeg); c.Picture = Environment.TickCount & 0x7FFFFFFF | 1; }
                }
                clips.Save(); settings.Save();
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Runtime.InteropServices.ExternalException) { return false; } // how GDI+ reports a refused file
            finally { RegisterKeys(); }
        }

        void DeleteClip(Clip c)
        {
            var rtl = Look.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
            if (MessageBox.Show(this, T("למחוק את הקטע ״", "Delete the clip \"") + c.Name + T("״? אי אפשר להחזיר אותו.", "\"? It cannot be brought back."), "SquadTunes", MessageBoxButtons.OKCancel, MessageBoxIcon.None, MessageBoxDefaultButton.Button2, rtl) != DialogResult.OK) return;
            CloseDraft(); StopClips(); UnregisterKeys();
            try { clips.Remove(c); } catch (IOException) { Note(ClipProblem()); } catch (UnauthorizedAccessException) { Note(ClipProblem()); }
            RegisterKeys(); FillShelf(); Page(board);
        }

        // ---- pictures -----------------------------------------------------

        void PickPicture(Draft d)
        {
            using (var f = new OpenFileDialog { Title = T("בחר תמונה", "Choose a picture"), Filter = T("תמונות", "Pictures") + "|*.jpg;*.jpeg;*.png;*.gif;*.bmp" })
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                try { using (var i = Image.FromFile(f.FileName)) SetPicture(d, Cover(i)); return; }
                catch (OutOfMemoryException) { } catch (ArgumentException) { } catch (IOException) { } // GDI+ calls every bad file "out of memory"
                cutHelp.ForeColor = Look.Live; cutHelp.Text = T("זו לא תמונה שאפשר לפתוח.", "This picture cannot be opened.");
            }
        }

        void SetPicture(Draft d, Bitmap b)
        {
            d.Picture = b; d.PictureChanged = true; d.Wanted = -1;
            if (d == draft) { face.Picture = b; face.Invalidate(); }
        }

        // Only the newest moment is read; moments passed while dragging are skipped.
        void WantFrame(Draft d)
        {
            d.Wanted = d.From + (d.To - d.From) * Math.Min(d.Moment, 0.98);
            if (d.Framing) return;
            d.Framing = true;
            double at = d.Wanted; string file = d.File;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap b = null;
                try { using (var m = new MediaFile(file)) using (var f = m.Frame(at)) if (f != null) b = Cover(f); }
                catch (Exception) { } // no picture then; the sound still works
                Later(delegate
                {
                    d.Framing = false;
                    if (d.Closed || d.Wanted < 0) return; // another picture was chosen meanwhile
                    double wanted = d.Wanted;
                    if (b != null) SetPicture(d, b);
                    if (wanted != at) WantFrame(d);
                });
            });
        }

        // ---- the phone ----------------------------------------------------

        string PictureForPhone(string id)
        {
            var c = clips.Items.Find(delegate(Clip x) { return x.Id == id; });
            if (c == null || c.Picture == 0) return "{}";
            try { return "{\"picture\":\"data:image/jpeg;base64," + Convert.ToBase64String(File.ReadAllBytes(clips.PicturePath(c))) + "\"}"; }
            catch (IOException) { return "{}"; } catch (UnauthorizedAccessException) { return "{}"; }
        }

        void ClipsForPhone(StringBuilder b)
        {
            bool sounds = ClipSounds;
            b.Append(",\"clips\":[");
            for (int i = 0; i < clips.Items.Count; i++)
            {
                var c = clips.Items[i];
                b.Append(i == 0 ? "" : ",").Append("{\"id\":\"").Append(c.Id).Append("\",\"name\":").Append(RemoteServer.Quote(c.Name)).Append(",\"picture\":").Append(c.Picture)
                    .Append(",\"playing\":").Append(sounds && c == playing ? "true" : "false").Append('}');
            }
            b.Append(']');
        }
    }
}
