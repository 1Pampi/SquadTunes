using System;
using System.Drawing;
using System.Windows.Forms;

namespace SquadTunes
{
    // "How to use": five steps that show, live, what is done and what is still missing.
    sealed partial class MainForm
    {
        const int Steps = 5;
        Panel help;
        readonly Label2[] stepMarks = new Label2[Steps], stepStates = new Label2[Steps];

        void BuildHelp()
        {
            Put(help, new Label2 { Text = T("איך משתמשים", "How to use") }, M, 18, 300, 36, 22, true);
            Put(help, new FlatButton { Text = T("חזרה", "Back") }, W - M - 104, 20, 104, 36, 14, false).Click += delegate { Page(main); };
            string[] names = {
                T("הפעל שיר בדפדפן או בנגן", "Play a song in a browser or player"),
                T("סמן אותו ברשימה \"מה החברים ישמעו?\"", "Turn it on under \"What will friends hear?\""),
                T("הדלק את המשחק או את Discord ברשימה \"איפה הם ישמעו אותך?\"", "Turn on the game or Discord under \"Where will they hear you?\""),
                T("לחץ על הכפתור הכתום \"התחל שידור\"", "Press the orange \"Start sharing\" button"),
                T("בדוק עם \"מה החברים שומעים?\"", "Check with \"Hear what friends hear\"") };
            var card = Put(help, new Card(), M, 78, W - 2 * M, 330, 14, false);
            for (int i = 0; i < Steps; i++)
            {
                stepMarks[i] = Put(card, new Label2 { Center = true }, 14, 14 + i * 62, 36, 46, 20, true);
                Put(card, new Label2 { Text = names[i] }, 60, 12 + i * 62, W - 2 * M - 80, 26, 15, true);
                stepStates[i] = Put(card, new Label2(), 60, 38 + i * 62, W - 2 * M - 80, 24, 13, false);
            }
            SpotOf(card).Spread = true; Slim(card, 528);
            var more = fixCard = Put(help, new Card(), M, 420, W - 2 * M, 140, 14, false);
            fixTitle = Put(more, new Label2(), 16, 10, W - 2 * M - 32, 26, 15, true);
            fixText = Put(more, new Label2 { Wrap = true, ForeColor = Look.Dim }, 16, 40, W - 2 * M - 32, 94, 13, false);
            var plan = plans[help] = new Plan();
            plan.Rows.AddRange(new[] { new Control[] { card }, new Control[] { more } });
            ShowFix(fixFor);
            RefreshHelp();
        }

        Label2 fixTitle, fixText;
        Card fixCard;
        string fixFor; // the program whose "?" was pressed, or null for general help

        void ShowFix(string exe)
        {
            fixFor = exe;
            fixTitle.Text = exe == null ? T("הכול ירוק ועדיין לא שומעים?", "All green and they still can't hear?") : T("איך לגרום לזה לעבוד ב־", "How to make it work in ") + Programs.NiceName(exe);
            fixText.Text = engine.InMic ? exe == "discord.exe" ? T(
                "1. ב־Discord: הגדרות משתמש, ואז Voice & Video.\n2. בשורה Input Device בחר את המיקרופון הרגיל שלך.\n3. כבה את Noise Suppression (או Krisp), את Echo Cancellation ואת הרגישות האוטומטית.\n4. בדוק שהמיקרופון לא מושתק ושאתה בתוך שיחה.",
                "1. In Discord: User Settings, then Voice & Video.\n2. Set Input Device to your usual microphone.\n3. Turn off Noise Suppression (or Krisp), Echo Cancellation and automatic sensitivity.\n4. Check that you are in a call and not muted.")
                : T("1. בחר בתוכנה את המיקרופון הרגיל שלך. לא צריך שום מיקרופון אחר.\n2. כבה בה סינון רעשים, אם יש.\n3. בדוק שהמיקרופון פתוח. אם מדברים עם כפתור, החזק אותו.\n4. עדיין לא? באפשרויות לחץ להסיר, ואז להתקין שוב. עדכון של Windows יכול לנתק את הרכיב.",
                "1. Choose your usual microphone in the program. No other one is needed.\n2. Turn off its noise suppression, if there is any.\n3. Check that the microphone is open. With push to talk, hold the key.\n4. Still not? In Options press Remove, then Set up again. A Windows update can disconnect the component.")
                : exe == "discord.exe" ? T(
                "1. ב־Discord: הגדרות משתמש, ואז Voice & Video.\n2. בשורה Input Device בחר Default.\n3. כבה את Noise Suppression (או Krisp), את Echo Cancellation ואת הרגישות האוטומטית.\n4. בדוק שהמיקרופון לא מושתק ושאתה בתוך שיחה.",
                "1. In Discord: User Settings, then Voice & Video.\n2. Set Input Device to Default.\n3. Turn off Noise Suppression (or Krisp), Echo Cancellation and automatic sensitivity.\n4. Check that you are in a call and not muted.")
                : exe == "robloxplayerbeta.exe" ? T(
                "1. ברובלוקס לחץ Esc, ואז Settings.\n2. בשורה Input Device עבור עם החץ אל CABLE Output. את Output Device לא משנים.\n3. בדוק ש־Voice Chat מחובר ושסמל המיקרופון למעלה פתוח.\n4. שומעים אותך רק שחקנים שקרובים אליך.",
                "1. In Roblox press Esc, then Settings.\n2. Set Input Device to CABLE Output. Leave Output Device as it is.\n3. Check that Voice Chat is connected and the microphone icon is open.\n4. Only players near you can hear you.")
                : exe == "cs2.exe" ? T(
                "1. ב־CS2 פתח את ההגדרות, ואז Audio.\n2. בבחירת המיקרופון בחר Default.\n3. החזק את כפתור הדיבור בזמן שהמוזיקה מנגנת.\n4. כבה את סינון הרעשים של המשחק, אם הוא דלוק.",
                "1. In CS2 open Settings, then Audio.\n2. Choose Default as the microphone.\n3. Hold the talk key while the music plays.\n4. Turn off the game's noise suppression if it is on.")
                : exe != null ? T(
                "1. פתח את הגדרות הקול של התוכנה, ובחר Default בתור מיקרופון. אם אין Default, בחר CABLE Output.\n2. כבה סינון רעשים, אם יש.\n3. בדוק שהמיקרופון פתוח. אם מדברים עם כפתור, החזק אותו.",
                "1. Open the program's voice settings and choose Default as the microphone. If there is no Default, choose CABLE Output.\n2. Turn off noise suppression, if there is any.\n3. Check that the microphone is open. With push to talk, hold the key.")
                : T(
                "• ליד כל משחק יש סימן ?. לחץ עליו כדי לראות מה להגדיר בו.\n• המיקרופון במשחק צריך להיות פתוח. אם מדברים עם כפתור, צריך להחזיק אותו.\n• בנגן עצמו השאר עוצמה מלאה. כדי לשמוע חלש יותר השתמש ב\"עוצמה אצלי\".",
                "• Every game has a ? next to it. Press it to see what to set there.\n• Your microphone must be open in the game. With push to talk, hold the key.\n• Keep the player's own volume full. To hear it quieter, use \"Volume for me\".");
            if (help.Visible && !building) Arrange(help); // another text, another height
        }

        void Step(int i, bool done, string text)
        {
            string mark = done ? "✓" : (i + 1).ToString();
            Color ink = done ? Look.Good : Look.Live;
            if (stepMarks[i].Text != mark) stepMarks[i].Text = mark;
            if (stepStates[i].Text != text) stepStates[i].Text = text;
            if (stepMarks[i].ForeColor != ink) stepMarks[i].ForeColor = stepStates[i].ForeColor = ink;
        }

        void RefreshHelp()
        {
            if (help == null || !help.Visible || stepStates[Steps - 1] == null) return;
            string playing = null, off = null;
            foreach (ProgramInfo p in programs.Items)
                if (p.Playing && !Settings.Has(settings.Targets, p.Exe)) { if (Settings.Has(settings.Program, p.Exe)) playing = p.Name; else off = p.Name; }
            Step(0, playing != null || off != null, playing != null || off != null ? T("מנגן עכשיו: ", "Playing now: ") + (playing ?? off) : T("כרגע שום דבר לא מנגן", "Nothing is playing now"));
            bool chosen = settings.Program != "";
            Step(1, chosen && (playing != null || off == null), !chosen ? T("עוד לא סימנת כלום", "Nothing is turned on yet")
                : playing == null && off != null ? T("סימנת את ", "You turned on ") + Names(settings.Program) + T(", אבל מי שמנגן הוא ", ", but the one playing is ") + off : T("מסומן: ", "Turned on: ") + Names(settings.Program));
            string joined = "";
            bool ours;
            foreach (string exe in Settings.Split(settings.Targets)) if (engine.Listening.TryGetValue(exe, out ours) && ours) joined = Settings.Switch(joined, exe);
            string direct = Direct();
            Step(2, joined != "" && direct == null, engine.Checked && !engine.CableFound && MicSetup.Available ? T("נשארה התקנה חד פעמית. לחץ על הכפתור הכתום בעמוד הראשי.", "One setup is left. Press the orange button on the main page.")
                : engine.Checked && !engine.CableFound ? T("חסר המיקרופון הווירטואלי. לחץ על הכפתור הכתום בעמוד הראשי.", "The virtual microphone is missing. Press the orange button on the main page.")
                : direct != null && engine.InMic ? Programs.NiceName(direct) + T(" משתמש במיקרופון אחר. בחר בו את הרגיל שלך.", " uses another microphone. Choose your usual one.")
                : direct == "robloxplayerbeta.exe" ? T("ברובלוקס, ב־Settings, בחר CABLE Output בשורה Input Device", "In Roblox's Settings set Input Device to CABLE Output")
                : direct != null ? Programs.NiceName(direct) + T(" עוד לא מחובר. בחר בו Default בתור מיקרופון.", " is not connected yet. Choose Default as its microphone.")
                : joined != "" ? T("מחובר: ", "Connected: ") + Names(joined) : T("אף משחק או שיחה לא משתמשים עכשיו במיקרופון", "No game or call uses the microphone now"));
            bool live = engine.Broadcasting, sound = live && engine.Mixer.MusicLevel > 0.003f;
            Step(3, live, live ? T("השידור פועל", "Sharing is on") : T("השידור כבוי, אז החברים שומעים רק אותך", "Sharing is off, so friends hear only you"));
            Step(4, sound, sound ? T("מוזיקה יוצאת אל החברים עכשיו", "Music is going out to friends now") : T("עוד לא יוצאת מוזיקה אל החברים", "No music is going out to friends yet"));
        }
    }
}
