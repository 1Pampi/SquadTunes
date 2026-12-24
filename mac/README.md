<div dir="rtl">

# SquadTunes למק

החברים בדיסקורד או במשחק שומעים את המוזיקה שלך, ליד הקול שלך. האוזניות והמיקרופון שלך נשארים כמו שהם.

**זו גרסת ניסיון.** היא נבדקה על מחשבי מק אמיתיים עם התקני שמע מדומים, ועוד לא בשיחה אמיתית בדיסקורד או במשחק. אם ניסית אותה, ספר לנו איך היה.

## התקנה, פעם אחת
1. צריך macOS 14.4 ומעלה.
2. התקן את [BlackHole 2ch](https://existential.audio/blackhole/), מיקרופון וירטואלי חינמי בקוד פתוח. במק אי אפשר להוסיף מוזיקה למיקרופון רגיל.
3. הורד את [`SquadTunes-mac.zip`](https://github.com/1Pampi/SquadTunes/releases/download/mac-trial-2/SquadTunes-mac.zip), פתח אותו וגרור את SquadTunes לתיקיית היישומים.
4. פתח את SquadTunes. המק יחסום אותה בפעם הראשונה, כי אין לה חתימה בתשלום של אפל. אם אתה סומך על הקוד שכאן: הגדרות המערכת, פרטיות ואבטחה, ולמטה "פתח בכל זאת".
5. אשר את המיקרופון ואת הקלטת שמע המערכת.
6. בהגדרות השמע של דיסקורד או של המשחק בחר במיקרופון **BlackHole 2ch**. את האוזניות לא מחליפים.

## חשוב לדעת
- כש־SquadTunes סגורה, המיקרופון הזה שקט, **גם הקול שלך לא עובר**. פתח אותה שוב, או בחר בדיסקורד במיקרופון הרגיל.
- יש גם "רק החברים", עוצמה נפרדת לך ולהם, לוח צלילים, שמירת 30 השניות האחרונות ושלט מהטלפון.
- השלט כבוי עד שמדליקים אותו. הוא עובד רק ברשת הביתית ורק עם הקוד הסודי.
- לוח הצלילים פותח קבצים שהמק מכיר, כמו MP3, M4A, WAV, MP4 ו־MOV.
- אין עדכון מתוך האפליקציה. גרסאות חדשות יופיעו בעמוד הזה.

</div>

## SquadTunes for Mac

Friends hear a program next to your voice, in Discord or in a game. Your headphones and microphone stay as they are.

**This is a trial.** It was tested on real Macs with pretend sound devices, and not yet in a real call.

1. You need macOS 14.4 or newer.
2. Install [BlackHole 2ch](https://existential.audio/blackhole/), a free and open source virtual microphone. macOS can't add music to a regular microphone.
3. Download [`SquadTunes-mac.zip`](https://github.com/1Pampi/SquadTunes/releases/download/mac-trial-2/SquadTunes-mac.zip), open it, and drag SquadTunes to Applications.
4. Open SquadTunes. macOS blocks it the first time, because it has no paid signature from Apple. If you trust the source here: System Settings, Privacy & Security, and at the bottom Open Anyway.
5. Allow the microphone and the recording of system audio.
6. In the sound settings of Discord or the game choose the microphone **BlackHole 2ch**. Keep your headphones.

While SquadTunes is closed, that microphone is silent, **your voice included**. Open it again, or choose your usual microphone in Discord.

The phone remote is off until you turn it on. It works only in your home network, and only with the secret code. The sound board opens what the Mac can play, such as MP3, M4A, WAV, MP4 and MOV.

**Build:** `bash mac/build.sh`, with Apple's command line tools. **Without the window:** `mac/build/SquadTunes.app/Contents/MacOS/SquadTunes --list`, or `--volume 0.5 "Google Chrome"`; `--only-friends` makes the program silent for you. **Test:** `mac/tests/machine.sh`, only on a temporary machine: it changes the sound devices and the permissions.
