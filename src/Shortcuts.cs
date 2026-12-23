using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SquadTunes
{
    // Shortcuts that Windows cannot reserve: single keys, mouse buttons and combinations another program already took.
    // They are only looked at, never swallowed, so the game and typing still receive them. No keyboard hook is used.
    sealed class KeyWatcher
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        readonly bool[] held;
        readonly long[] next;
        public KeyWatcher(int count) { held = new bool[count]; next = new long[count]; Reset(); }

        // After choosing a shortcut the key is still down; it has to be released before it counts.
        public void Reset() { for (int i = 0; i < held.Length; i++) { held[i] = true; next[i] = long.MaxValue; } }

        public static bool IsMouse(int key) { key &= (int)Keys.KeyCode; return key >= 4 && key <= 6; }
        public static bool MustWatch(int key) { return key != 0 && (IsMouse(key) || (key & (int)(Keys.Control | Keys.Alt)) == 0); }

        public static bool IsDown(int key)
        {
            short s = GetAsyncKeyState(key & (int)Keys.KeyCode); // the low bit catches a tap between two looks
            if (s == 0) return false;
            if ((key & (int)Keys.Control) != 0 && GetAsyncKeyState(0x11) >= 0) return false;
            if ((key & (int)Keys.Alt) != 0 && GetAsyncKeyState(0x12) >= 0) return false;
            if ((key & (int)Keys.Shift) != 0 && GetAsyncKeyState(0x10) >= 0) return false;
            return true;
        }

        // True once per press, and repeatedly while held if asked.
        public bool Step(int i, bool down, bool repeat, long now)
        {
            if (!down) { held[i] = false; return false; }
            if (!held[i]) { held[i] = true; next[i] = now + 400; return true; }
            if (!repeat || now < next[i]) return false;
            next[i] = now + 90;
            return true;
        }
    }
}
