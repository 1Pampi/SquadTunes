<div dir="rtl">

<img src="docs/logo.png" width="96" alt="SquadTunes">

בוחרים תוכנה אחת במחשב, והחברים שומעים אותה בשיחה הקולית ב־Discord, ב־CS2 או בכל משחק אחר. חינמי ובקוד פתוח, ל־Windows 11.

## התקנה

1. מורידים את `VB-CABLE` מ־[vb-cable.com](https://vb-audio.com/Cable/), מחלצים, מריצים את `VBCABLE_Setup_x64.exe` כמנהל ומפעילים מחדש את המחשב.
2. בודקים בהגדרות השמע של Windows שהרמקול והמיקרופון הראשיים הם עדיין שלכם ולא `CABLE`. ההתקנה נוטה לשנות אותם. SquadTunes מחזירה אותם לבד, ואפשר לכבות את זה באפשרויות. **לא מחליפים אוזניות או רמקול בשום מקום.**
3. מורידים את `SquadTunes.exe` מעמוד [ההורדות](../../releases/latest) ופותחים. ייתכן ש־Windows יזהיר מפני מפרסם לא מוכר, כי הקובץ לא חתום. הוא נבנה מהקוד שכאן על ידי GitHub, וקוד האימות שלו מופיע בעמוד ההורדה.
4. ב־Discord או במשחק בוחרים את המיקרופון `CABLE Output`.
5. ב־Discord מכבים את סינון הרעשים (`Krisp`), את ביטול ההד ואת כיוון הרגישות האוטומטי, כי הם עלולים לחתוך מוזיקה.

## שימוש

| פעולה | קיצור |
|---|---|
| הפעלה וכיבוי | `Ctrl + Alt + Home` |
| כולם שומעים / רק החברים | `Ctrl + Alt + End` |
| מוזיקה חזקה או חלשה יותר | `Ctrl + Alt + PageUp / PageDown` |
| השתקת המיקרופון | `Ctrl + Alt + Insert` |

את כל הקיצורים אפשר להחליף באפשרויות.

## טוב לדעת

- האפליקציה חייבת להישאר פתוחה, גם ליד השעון. אם יוצאים ממנה, החברים לא ישמעו אתכם עד שתחזירו את המיקרופון הרגיל.
- במשחקים עם "לחץ כדי לדבר", המוזיקה עוברת רק כשהמקש לחוץ.
- מדפדפן משודרות כל הלשוניות יחד.
- במצב "רק החברים" התוכנה מונמכת אצלכם. העוצמה חוזרת כשמפסיקים, ואחרי קריסה היא חוזרת בפתיחה הבאה של SquadTunes.
- בפתיחה הראשונה האפליקציה מוסיפה את עצמה לתפריט התחל. אפשר לכבות את זה באפשרויות. לאינטרנט, ולא נוגעת בקבצים או בזיכרון של משחקים.
- שדרו רק למי שרוצה לשמוע, ולפי כללי המשחק והשרת.

</div>

## English

Share the sound of one program with your friends through any voice chat. Install [VB-CABLE](https://vb-audio.com/Cable/), run `SquadTunes.exe` from the [latest release](../../releases/latest), and select `CABLE Output` as the microphone in Discord or your game. English is available under Options.

**Build:** run `build.cmd`. It uses the compiler included with Windows; nothing to install. **Test:** `run-tests.cmd`.

| File | Role |
|---|---|
| `src/Interop.cs` | Windows audio declarations |
| `src/Dsp.cs` | Clock-drift buffer, mixer, ducking, limiter |
| `src/Programs.cs` | Program list and "only friends" volume handling |
| `src/Engine.cs` | Streams and automatic recovery |
| `src/MainForm.cs`, `src/Controls.cs` | Window, shortcuts, tray |

MIT license. The virtual microphone is VB-CABLE by VB-Audio (www.vb-cable.com). It is donationware, all participations are welcome. It is not included here.
