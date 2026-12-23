using System;
using System.Text;

namespace SquadTunes
{
    // The smallest QR maker that fits our link: version 4, level L, byte mode, mask 0. Up to 78 characters.
    static class Qr
    {
        public const int Size = 33, MaxText = 78;
        const int DataBytes = 80, CheckBytes = 20;

        public static bool[,] Make(string text)
        {
            byte[] t = Encoding.ASCII.GetBytes(text);
            if (t.Length > MaxText) throw new ArgumentException("Too long");
            var all = new byte[DataBytes + CheckBytes];
            all[0] = (byte)(0x40 | t.Length >> 4);
            all[1] = (byte)(t.Length << 4);
            for (int i = 0; i < t.Length; i++) { all[i + 1] |= (byte)(t[i] >> 4); all[i + 2] = (byte)(t[i] << 4); }
            for (int i = t.Length + 2, n = 0; i < DataBytes; i++, n++) all[i] = (byte)(n % 2 == 0 ? 0xEC : 0x11);
            AddCheck(all);

            var on = new bool[Size, Size]; var used = new bool[Size, Size]; // [x, y]
            Finder(on, used, 3, 3); Finder(on, used, Size - 4, 3); Finder(on, used, 3, Size - 4);
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(on, used, 26 + x, 26 + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
            for (int i = 8; i < Size - 8; i++) { Set(on, used, i, 6, i % 2 == 0); Set(on, used, 6, i, i % 2 == 0); }
            Format(on, used);

            int bit = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int v = 0; v < Size; v++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = ((right + 1) & 2) == 0 ? Size - 1 - v : v;
                        if (used[x, y]) continue;
                        bool b = bit < all.Length * 8 && (all[bit >> 3] >> (7 - (bit & 7)) & 1) != 0;
                        bit++;
                        on[x, y] = b ^ (x + y) % 2 == 0;
                    }
            }
            return on;
        }

        static void Set(bool[,] on, bool[,] used, int x, int y, bool v)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            on[x, y] = v; used[x, y] = true;
        }

        static void Finder(bool[,] on, bool[,] used, int cx, int cy)
        {
            for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++) { int d = Math.Max(Math.Abs(x), Math.Abs(y)); Set(on, used, cx + x, cy + y, d != 2 && d != 4); }
        }

        static void Format(bool[,] on, bool[,] used)
        {
            int data = 1 << 3, rem = data; // level L, mask 0
            for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
            int bits = (data << 10 | rem) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool b = (bits >> i & 1) != 0;
                if (i < 6) Set(on, used, 8, i, b); else if (i < 8) Set(on, used, 8, i + 1, b); else if (i == 8) Set(on, used, 7, 8, b); else Set(on, used, 14 - i, 8, b);
                if (i < 8) Set(on, used, Size - 1 - i, 8, b); else Set(on, used, 8, Size - 15 + i, b);
            }
            Set(on, used, 8, Size - 8, true);
        }

        // Reed-Solomon, so the code can be read even when part of it is hidden.
        static void AddCheck(byte[] all)
        {
            var g = new byte[CheckBytes];
            g[CheckBytes - 1] = 1;
            byte root = 1;
            for (int i = 0; i < CheckBytes; i++)
            {
                for (int j = 0; j < CheckBytes; j++) { g[j] = Mul(g[j], root); if (j + 1 < CheckBytes) g[j] ^= g[j + 1]; }
                root = Mul(root, 2);
            }
            var r = new byte[CheckBytes];
            for (int i = 0; i < DataBytes; i++)
            {
                byte f = (byte)(all[i] ^ r[0]);
                Array.Copy(r, 1, r, 0, CheckBytes - 1);
                r[CheckBytes - 1] = 0;
                for (int j = 0; j < CheckBytes; j++) r[j] ^= Mul(g[j], f);
            }
            r.CopyTo(all, DataBytes);
        }

        static byte Mul(byte a, byte b)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (b >> i & 1) * a; }
            return (byte)z;
        }
    }
}
