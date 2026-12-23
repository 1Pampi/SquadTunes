<div dir="rtl">

<img src="docs/logo.png" width="96" alt="">

# SquadTunes

<img src="docs/window.png" width="640" alt="החלון הראשי של SquadTunes">

בוחרים תוכנה אחת או יותר במחשב, והחברים שומעים אותן בשיחה הקולית ב־Discord, ב־CS2 או בכל משחק אחר. חינמי ובקוד פתוח, ל־Windows 11.

**[⬇ הורדה ישירה של SquadTunes](https://github.com/1Pampi/SquadTunes/releases/latest/download/SquadTunes.exe)** (קובץ אחד קטן, בלי התקנה)

## התקנה

1. מורידים את `VB-CABLE` מ־[vb-cable.com](https://vb-audio.com/Cable/), מחלצים, מריצים את `VBCABLE_Setup_x64.exe` כמנהל ומפעילים מחדש את המחשב.
2. בודקים בהגדרות השמע של Windows שהרמקול והמיקרופון הראשיים הם עדיין שלכם ולא `CABLE`. ההתקנה נוטה לשנות אותם. SquadTunes מחזירה אותם לבד, ואפשר לכבות את זה באפשרויות. **לא מחליפים אוזניות או רמקול בשום מקום.**
3. מורידים את [`SquadTunes.exe`](https://github.com/1Pampi/SquadTunes/releases/latest/download/SquadTunes.exe) ופותחים. ייתכן ש־Windows יזהיר מפני מפרסם לא מוכר, כי הקובץ לא חתום. הוא נבנה מהקוד שכאן על ידי GitHub, וקוד האימות שלו מופיע בעמוד ההורדה.
4. בחלון, תחת "איפה הם ישמעו אותך?", מדליקים את Discord או את המשחק. SquadTunes מחברת רק אותם, והמיקרופון הראשי של המחשב לא משתנה. אם כתוב "לא מחובר", בוחרים בתוכנה הזאת את המיקרופון `Default` או `CABLE Output`, או סוגרים ופותחים אותה. ב־CS2 עושים את זה בהגדרות השמע של המשחק.
5. ב־Discord מכבים את סינון הרעשים (`Krisp`), את ביטול ההד ואת כיוון הרגישות האוטומטי, כי הם עלולים לחתוך מוזיקה.

## שימוש

| פעולה | קיצור |
|---|---|
| הפעלה וכיבוי | `Ctrl + Alt + Home` |
| כולם שומעים / רק החברים | `Ctrl + Alt + End` |
| מוזיקה חזקה או חלשה יותר | `Ctrl + Alt + PageUp / PageDown` |

את כל הקיצורים אפשר להחליף באפשרויות: מקש אחד, צירוף מקשים, או כפתור אמצעי או צדדי בעכבר.

הכפתור "מה החברים שומעים?" מקליט חמש שניות ומשמיע לכם בדיוק את מה שעובר לחברים. ההקלטה נשארת בזיכרון ונמחקת.

## טלפון

- **שלט:** בעמוד "טלפון" מדליקים "לאפשר שליטה מהטלפון" וסורקים את הקוד. מהטלפון אפשר להפעיל, לעצור, לשנות עוצמה ולבחור תוכנות. הטלפון והמחשב צריכים להיות באותה רשת ביתית.
- השלט כבוי עד שמדליקים אותו, ובלי הקוד הסודי אי אפשר לשלוט. "קוד חדש" מנתק את כל הטלפונים. הדף אינו מוצפן, לכן כדאי להדליק אותו רק ברשת שסומכים עליה.
- **שירים בבלוטות׳:** טלפון שכבר מחובר ל־Windows יכול לנגן דרך המחשב. בשלב הזה רק אתם שומעים את זה, והחברים עוד לא. צריך Windows 10 בגרסה 2004 ומעלה.

## טוב לדעת

- האפליקציה צריכה להישאר פתוחה, גם ליד השעון. ביציאה היא מחזירה לכל תוכנה את המיקרופון הרגיל שלה. אם אחת מהן כבר סגורה, SquadTunes משביתה את `CABLE Output` עד הפתיחה הבאה. אפשר להפעיל אותו גם בהגדרות השמע של Windows.
- מי שבחר `CABLE Output` ידנית צריך להחזיר את המיקרופון הרגיל בעצמו אם SquadTunes סגורה.
- במשחקים עם "לחץ כדי לדבר", המוזיקה עוברת רק כשהמקש לחוץ.
- המיקרופון שלכם נשמע תמיד, גם כשמשדרים מוזיקה. אין ב־SquadTunes כפתור שמכבה אותו.
- "עוצמה אצלי" משנה רק את מה שאתם שומעים. השאירו את הנגן עצמו (למשל הפס של YouTube) על עוצמה מלאה, כי הנמכה בתוך הנגן מנמיכה גם לחברים. זו עוצמת התוכנה ב־Windows, ולכן היא נשארת כמו שבחרתם גם אחרי היציאה.
- מדפדפן משודרות כל הלשוניות יחד.
- במצב "רק החברים" התוכנה מונמכת אצלכם. העוצמה חוזרת כשמפסיקים, ואחרי קריסה היא חוזרת בפתיחה הבאה של SquadTunes.
- בפתיחה הראשונה האפליקציה מוסיפה את עצמה לתפריט התחל. אפשר לכבות את זה באפשרויות.
- נקודה ירוקה על הסמל ליד השעון אומרת שאתם בשידור.
- שיתוף: הכפתור "שיתוף לחברים" באפשרויות מעתיק הודעה עם קישור להורדה ישירה.
- עדכון: באפשרויות לוחצים "בדיקת עדכון", ואם יש גרסה חדשה לוחצים שוב. האפליקציה מורידה אותה מכאן, בודקת שהקובץ זהה למה שפורסם, ונפתחת מחדש.
- האפליקציה מתחברת לאינטרנט רק כשלוחצים על כפתור העדכון, ולא נוגעת בקבצים או בזיכרון של משחקים.
- שדרו רק למי שרוצה לשמוע, ולפי כללי המשחק והשרת.

</div>

## English

Share the sound of one program with your friends through any voice chat. Install [VB-CABLE](https://vb-audio.com/Cable/), run `SquadTunes.exe` from the [latest release](../../releases/latest), and turn on Discord or your game under "Where will they hear you?". Only those programs are connected to the cable; your default microphone never changes. English is available under Options.

**Build:** run `build.cmd`. It uses the compiler included with Windows; nothing to install. **Test:** `run-tests.cmd`, or `run-tests.cmd cable` with VB-CABLE installed.

| File | Role |
|---|---|
| `src/Interop.cs` | Windows audio declarations |
| `src/Dsp.cs` | Clock-drift buffer, mixer, ducking, limiter |
| `src/Programs.cs` | Program list and "only friends" volume handling |
| `src/Engine.cs` | Streams and automatic recovery |
| `src/AppRoute.cs`, `src/Routes.cs` | Gives only the chosen voice programs the virtual microphone, and returns it |
| `src/MainForm*.cs`, `src/Controls.cs`, `src/Shortcuts.cs` | Window, tray, shortcuts |

MIT license. The virtual microphone is VB-CABLE by VB-Audio (www.vb-cable.com). It is donationware, all participations are welcome. It is not included here.
