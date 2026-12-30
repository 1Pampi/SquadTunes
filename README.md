<div dir="rtl">

<img src="docs/logo.png" width="96" alt="">

# SquadTunes

<img src="docs/window.png" width="640" alt="החלון הראשי של SquadTunes">

בוחרים תוכנה אחת או יותר במחשב, והחברים שומעים אותן בשיחה הקולית ב־Discord, ב־CS2 או בכל משחק אחר. חינמי ובקוד פתוח, ל־Windows, למק וללינוקס.

**[האתר של SquadTunes](https://1pampi.github.io/SquadTunes/)**

## הורדה

| מערכת | הורדה | מצב | הסבר |
|---|---|---|---|
| **Windows 11** | **[⬇ `SquadTunes.exe`](https://github.com/1Pampi/SquadTunes/releases/latest/download/SquadTunes.exe)** | גרסה מלאה | בהמשך הדף |
| **מק** (macOS 14.4 ומעלה) | [⬇ `SquadTunes-mac.zip`](https://github.com/1Pampi/SquadTunes/releases/download/mac-trial-4/SquadTunes-mac.zip) | גרסת ניסיון | [הסבר ותמונות למק](mac/README.md) |
| **לינוקס** (עם PipeWire) | [⬇ `SquadTunes-linux.tar.gz`](https://github.com/1Pampi/SquadTunes/releases/download/linux-trial-4/SquadTunes-linux.tar.gz) | גרסת ניסיון | [הסבר ותמונות ללינוקס](linux/README.md) |

גרסאות הניסיון עוד לא נוסו בשיחה אמיתית. במק כדאי לקרוא קודם את ההסבר, כי צריך להתקין גם מיקרופון וירטואלי.

### מה יש בכל מערכת

| | Windows | מק | לינוקס |
|---|---|---|---|
| שידור תוכנה לחברים, ו"רק החברים" | ✓ | ✓ | ✓ |
| המיקרופון הרגיל נשאר בדיסקורד ובמשחק | ✓ | בוחרים `BlackHole 2ch` | ✓ |
| לוח צלילים ושמירת 30 השניות האחרונות | ✓ | ✓ | ✓ |
| שלט מהטלפון | ✓ | ✓ | ✓ |
| "מה החברים שומעים?" ו"איך משתמשים?" | ✓ | ✓ | ✓ |
| עדכון מתוך האפליקציה | ✓ | ✓ | ✓ |
| מסך מפוצל, חלון בכל גודל, ומראה כהה או בהיר לפי המערכת | ✓ | ✓ | ✓ |
| קיצורים באמצע משחק | ✓ | ✓ | דרך הגדרות המקלדת |
| שירים מהטלפון בבלוטות׳ | רק אתם שומעים | אין | עוד לא נוסה |

<img src="docs/mac.jpg" width="420" alt="החלון של SquadTunes במק"> <img src="docs/linux.png" width="380" alt="החלון של SquadTunes בלינוקס">

## התקנה ב־Windows

1. מורידים את [`SquadTunes.exe`](https://github.com/1Pampi/SquadTunes/releases/latest/download/SquadTunes.exe) ופותחים. ייתכן ש־Windows יזהיר מפני מפרסם לא מוכר, כי הקובץ לא חתום. הוא נבנה מהקוד שכאן על ידי GitHub, וקוד האימות שלו מופיע בעמוד ההורדה.
2. סוגרים משחקים ושיחות, לוחצים "להתקין במיקרופון שלי" ומאשרים ל־Windows. השמע נעצר לכמה שניות וחוזר. עושים את זה פעם אחת.
3. ב־Discord ובמשחקים משאירים את המיקרופון הרגיל. **לא מחליפים אוזניות, רמקול או מיקרופון בשום מקום.**
4. ב־Discord מכבים את סינון הרעשים (`Krisp`), את ביטול ההד ואת כיוון הרגישות האוטומטי, כי הם עלולים לחתוך מוזיקה.

### מה ההתקנה משנה

- מוסיפה רכיב שמע קטן למיקרופון שלכם. הוא מערבב את המוזיקה עם הקול, ולא נוצר שום התקן חדש ברשימות של Windows.
- מדליקה למיקרופון הזה את "שיפורי שמע" ומכבה בו את `Voice Clarity`, כי Windows לא מפעילה את שניהם יחד.
- אם הרכיב לא עובד, ההתקנה מבטלת את עצמה. "להסיר" באפשרויות מחזיר את ההגדרות הקודמות.
- הרכיב לא חתום. במחשב עם `Smart App Control` פעיל, Windows תחסום אותו.
- הרכיב רץ במנוע השמע של Windows ולא נוגע במשחקים, אבל אין הבטחה שכל מערכת נגד רמאות תקבל אותו.

## שימוש ב־Windows

| פעולה | קיצור |
|---|---|
| הפעלה וכיבוי | `Ctrl + Alt + Home` |
| כולם שומעים / רק החברים | `Ctrl + Alt + End` |
| מוזיקה חזקה או חלשה יותר | `Ctrl + Alt + PageUp / PageDown` |
| שמירת 30 השניות האחרונות ללוח | `Ctrl + Alt + Insert` |
| עצירת כל הקטעים בלוח | `Ctrl + Alt + Backspace` |

את כל הקיצורים אפשר להחליף באפשרויות: מקש אחד, צירוף מקשים, או כפתור אמצעי או צדדי בעכבר.

הכפתור "מה החברים שומעים?" מקליט חמש שניות ומשמיע לכם בדיוק את מה שעובר לחברים. ההקלטה נשארת בזיכרון ונמחקת.

### מסך מפוצל ומראה

<img src="docs/window-light.png" width="430" alt="החלון במראה בהיר"> <img src="docs/window-half.png" width="190" alt="החלון בחצי מסך צר">

- **ליד המשחק או Discord:** גוררים את החלון לצד המסך, לוחצים `Win` עם חץ, או עומדים עם העכבר על כפתור ההגדלה ובוחרים מקום. החלון מסתדר לבד בחצי מסך, בשליש, ברבע ובמסך מלא, ונפתח בפעם הבאה באותו מקום ובאותו גודל.
- **כהה או בהיר:** האפליקציה עוקבת אחרי Windows ומתחלפת מיד יחד איתה. באפשרויות, תחת "מראה", אפשר לבחור תמיד כהה או תמיד בהיר.
- **שפה:** בפתיחה הראשונה האפליקציה עולה בשפה של Windows.

## לוח צלילים

<img src="docs/board.png" width="640" alt="לוח הצלילים: קטעים עם תמונה, שם ומקש">

קטעים קצרים שמשמיעים לחברים בלחיצת מקש, גם כשהשידור כבוי.

- **ממה ששידרתם עכשיו:** מקש אחד שומר את 30 השניות האחרונות. עד שלוחצים הן רק בזיכרון.
- **מקובץ:** גוררים לחלון שיר או סרטון, בוחרים התחלה וסוף (עד דקה), ושומרים. מסרטון אפשר לבחור גם את הרגע שיהיה התמונה.
- לחיצה מנגנת, ולחיצה נוספת עוצרת. שלוש הנקודות על קטע פותחות עריכה: חיתוך, שם, תמונה ומקש.
- בוחרים מי שומע: כולם, רק החברים או רק אתם. העוצמה של כל הקטעים מושווית, והמוזיקה נחלשת בזמן שקטע מתנגן.
- במשחק עם "לחץ כדי לדבר" מחזיקים את מקש הדיבור בעצמכם. האפליקציה לא לוחצת על מקשים במשחק.
- הקטעים נשמרים רק במחשב שלכם, עד 60 קטעים.

## טלפון

<img src="docs/phone.png" width="280" alt="השלט בטלפון: שידור, עוצמה, תוכנות ולוח צלילים">

- **שלט:** בעמוד "טלפון" מדליקים "לאפשר שליטה מהטלפון" וסורקים את הקוד. מהטלפון אפשר להפעיל, לעצור, לשנות עוצמה, לבחור תוכנות ולנגן קטעים מלוח הצלילים. הטלפון והמחשב צריכים להיות באותה רשת ביתית.
- השלט כבוי עד שמדליקים אותו, ובלי הקוד הסודי אי אפשר לשלוט. "קוד חדש" מנתק את כל הטלפונים. הדף אינו מוצפן, לכן כדאי להדליק אותו רק ברשת שסומכים עליה.
- **שירים בבלוטות׳:** טלפון שכבר מחובר ל־Windows יכול לנגן דרך המחשב. בשלב הזה רק אתם שומעים את זה, והחברים עוד לא. צריך Windows 10 בגרסה 2004 ומעלה.

## לא שומעים?

לוחצים על "איך משתמשים?" בחלון. העמוד מראה בזמן אמת איזה שלב חסר.

## טוב לדעת

- האפליקציה צריכה להישאר פתוחה, גם ליד השעון, כדי שהמוזיקה תעבור. כשהיא סגורה, המיקרופון עובד כרגיל.
- מי שעבר מגרסה ישנה כבר לא צריך את `VB-CABLE`, ואפשר להסיר אותו.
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

**[Website](https://1pampi.github.io/SquadTunes/en/)**

Share the sound of one program with your friends through any voice chat, on Windows, Mac and Linux.

On Windows it works on the microphone and headphones you already use. Run `SquadTunes.exe` from the [latest release](../../releases/latest), press the setup button once and approve it. A small audio effect is added to your own microphone; no virtual device is created and nothing has to be chosen in Discord or in the game. English is available under Options.

On Linux with PipeWire, try the [trial version](https://github.com/1Pampi/SquadTunes/releases/download/linux-trial-4/SquadTunes-linux.tar.gz) and read [its instructions](linux/README.md#squadtunes-for-linux).

On a Mac, try the [trial version](https://github.com/1Pampi/SquadTunes/releases/download/mac-trial-4/SquadTunes-mac.zip) and read [its instructions](mac/README.md#squadtunes-for-mac) first: it needs a virtual microphone.

The sound board plays short clips to your friends at the press of a key. Keep the last 30 seconds of what you shared, or cut a clip of up to a minute out of a song or a video, with a picture and a key of its own. Clips stay on your computer.

**Build:** run `build.cmd`. It uses the compiler included with Windows. The microphone component needs CMake and Visual Studio, see [mic/README.md](mic/README.md); without its files in `build\mic` the program falls back to VB-CABLE. **Test:** `run-tests.cmd`.

| File | Role |
|---|---|
| `src/Interop.cs` | Windows audio declarations |
| `src/Dsp.cs` | Clock-drift buffer, mixer, ducking, limiter |
| `src/Programs.cs` | Program list and "only friends" volume handling |
| `src/Engine.cs` | Streams and automatic recovery |
| `src/Clips.cs`, `src/MediaFile.cs` | Sound board: storage, playing, the last 30 seconds; reads music and video files |
| `src/MicLink.cs`, `src/MicSetup.cs` | Sends the music to the component; installs and removes it |
| `mic/` | The microphone component (C++) |
| `src/AppRoute.cs`, `src/Routes.cs` | Only with VB-CABLE: gives chosen programs the virtual microphone, and returns it |
| `src/MainForm.Layout.cs` | Fits the window to any size, and follows the light or dark look of Windows |
| `src/MainForm*.cs`, `src/Controls.cs`, `src/ClipViews.cs`, `src/Shortcuts.cs` | Window, tray, shortcuts |

MIT license. The microphone component is based on [Somike](https://github.com/Eric-MR/somike) by Eric-MR and the Somike contributors, MIT license, see [mic/LICENSE-somike.txt](mic/LICENSE-somike.txt).

VB-CABLE by VB-Audio (www.vb-cable.com) is optional donationware, all participations are welcome. It is not included here.
