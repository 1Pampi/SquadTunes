<div dir="rtl">

# SquadTunes ללינוקס

החברים בדיסקורד, ב־CS2 ובכל שיחה שומעים את המוזיקה שלך, ליד הקול שלך. על המיקרופון והאוזניות שכבר יש לך, בלי התקן חדש ובלי לשנות הגדרות.

**זו גרסת ניסיון.** היא נבדקת אוטומטית על מערכת שמע אמיתית באובונטו, דביאן ופדורה, עם תוכנות שיחה מדומות. אם ניסית אותה עם דיסקורד או משחק, ספר לנו איך היה.

<img src="../docs/linux.png" width="640" alt="החלון של SquadTunes בלינוקס: שידור, עוצמה, תוכנות ולוח צלילים">

## מה צריך
- אובונטו 23.04, דביאן 12 או פדורה 38 ומעלה, או כל לינוקס עם PipeWire 0.3.65 ומעלה.
- Python 3.9 ומעלה (כבר מותקן כמעט תמיד) ודפדפן.

## התקנה
הורד את [`SquadTunes-linux.tar.gz`](https://github.com/1Pampi/SquadTunes/releases/download/linux-trial-3/SquadTunes-linux.tar.gz), חלץ אותו, פתח מסוף בתיקייה שנוצרה והרץ:

```
python3 squadtunes.py --install
```

SquadTunes תופיע בתפריט התוכנות. לא צריך סיסמה. להסרה: `squadtunes --uninstall`.

## שימוש
1. נגן משהו, ובחר אותו תחת "מה החברים ישמעו?".
2. היכנס לשיחה. דיסקורד והמשחק מופיעים לבד תחת "איפה ישמעו?". דפדפנים ותוכנות הקלטה כבויים שם עד שתדליק.
3. לחץ "התחל שידור".

המוזיקה נחלשת לבד כשאתה מדבר (אפשר לכבות בהגדרות). יש גם "רק החברים", עוצמה נפרדת לך ולהם, לוח צלילים עם תמונות, שמירת 30 השניות האחרונות ושלט מהטלפון.

"איך משתמשים?" מראה בזמן אמת איזה שלב חסר. "מה החברים שומעים?" מקליט חמש שניות ומשמיע לך בדיוק את מה שעובר אליהם. ההקלטה לא נשמרת.

<img src="../docs/linux-help.png" width="480" alt="איך משתמשים: חמישה שלבים, וליד כל אחד אם הוא מוכן">

סגירת החלון לא עוצרת את השידור. ליציאה: הגדרות, ואז "לצאת". בהגדרות אפשר גם לפתוח את SquadTunes יחד עם המחשב, ולהתחיל לשדר לבד.

**מסך מפוצל ומראה (מגרסת ניסיון 4):** החלון מתאים את עצמו לכל גודל, גם בחצי מסך ליד המשחק. הוא כהה או בהיר לפי המחשב, ומתחלף יחד איתו. בהגדרות אפשר לבחור תמיד כהה או תמיד בהיר.

**עדכון:** הגדרות, ואז "בדיקת עדכון". האפליקציה מורידה את הגרסה מכאן, בודקת שהקובץ זהה למה שפורסם, ונפתחת מחדש באותו חלון. היא מתחברת לאינטרנט רק כשלוחצים על הכפתור.

<img src="../docs/linux-options.png" width="480" alt="ההגדרות: מתגים, שפה, בדיקת עדכון ושיתוף">

## מקשי קיצור
בהגדרות המקלדת של המחשב הוסף קיצור מותאם אישית עם אחת הפקודות:

| פקודה | מה היא עושה |
|---|---|
| `squadtunes --toggle` | מתחילה או עוצרת שידור |
| `squadtunes --who` | מחליפה בין "כולם שומעים" ל"רק החברים" |
| `squadtunes --louder` או `--quieter` | מוזיקה חזקה או חלשה יותר אצל החברים |
| `squadtunes --clip 1` | מנגנת או עוצרת קטע, לפי מספר או שם |
| `squadtunes --stop` | עוצרת את כל הקטעים |
| `squadtunes --keep` | שומרת את 30 השניות האחרונות |

## מה עוד אין
- סמל ליד השעון. הנקודה בכותרת החלון אומרת שהחברים שומעים.
- בחירת קיצורים מתוך האפליקציה: בלינוקס עושים את זה בהגדרות המקלדת.
- טלפון שמנגן דרך המחשב בבלוטות' אמור להופיע ברשימת התוכנות, אבל זה עוד לא נוסה עם טלפון אמיתי.

</div>

---

# SquadTunes for Linux

Friends in Discord, CS2 and any other call hear your music next to your voice, on the microphone and headphones you already have. No new device, no changed settings.

**This is a trial version.** It is tested automatically on a real sound server on Ubuntu, Debian and Fedora, with pretend voice programs. If you tried it with Discord or a game, tell us how it went. The pictures above show the window; English is in its settings.

**Needs:** PipeWire 0.3.65 or newer (Ubuntu 23.04, Debian 12, Fedora 38 and later), Python 3.9 or newer, and a browser.

**Install:** download [`SquadTunes-linux.tar.gz`](https://github.com/1Pampi/SquadTunes/releases/download/linux-trial-3/SquadTunes-linux.tar.gz), unpack it, open a terminal in its folder and run `python3 squadtunes.py --install`. No password is needed. To remove it: `squadtunes --uninstall`.

**Use:** play something and choose it under "What will friends hear?", join a call, and press "Start sharing". Discord and games appear by themselves; browsers and recorders are off until you turn them on. Closing the window does not stop sharing: quit from the settings.

**Shortcut keys:** add a custom shortcut in your system's keyboard settings with `squadtunes --toggle`, `--who`, `--louder`, `--quieter`, `--clip 1`, `--stop` or `--keep`.

**Check and help:** "What do friends hear?" records five seconds and plays you exactly what they get; it is not kept. "How to use?" shows which step is missing. Settings can also open SquadTunes with the computer and start sharing by itself.

**Split screen and look (from trial 4):** the window fits any size, also half a screen beside a game. It is light or dark like the system, and changes together with it; the settings can keep it always light or always dark.

**Update:** Settings, "Check for an update". It downloads the new version from here, checks that the file is the published one, and opens again in the same window. The internet is used only when you press the button.

**Not here:** an icon beside the clock (a point in the window's title means that friends hear you), and choosing shortcuts inside the app. A phone that plays through this computer over Bluetooth should appear in the list of programs, but that was not tried with a real phone.

## How it works
`pw-link` joins the program's sound to the recording streams of the voice programs, where PipeWire mixes it with the microphone. Small `pw-loopback` helpers give friends and you separate volumes. The kernel stops them if the app dies, and a guard process gives you back the direct sound. The app sleeps until PipeWire reports a change. The window is a local page that answers only this computer; the phone remote is off until you turn it on and needs the secret code.

Tests: `python3 linux/tests/test_plan.py`, `python3 linux/tests/test_app.py`, `python3 linux/tests/test_update.py`, `bash linux/tests/install.sh`, `bash linux/tests/real.sh` (uses its own sound server).
