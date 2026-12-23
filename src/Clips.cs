using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SquadTunes
{
    // A short sound with a name, a picture and a shortcut. Sounds are stereo, 48000 Hz, 16 bit.
    sealed class Clip
    {
        public string Id, Name = "";
        public int Key;
        public int Picture; // changes with every new picture, so that nobody shows an old one
        internal WeakReference sound;
    }

    // Keeps the clips in one folder: a sound and a picture per clip, and one list.
    sealed class ClipStore
    {
        public const int Rate = 48000, MaxSeconds = 60, MaxClips = 60;
        public readonly List<Clip> Items = new List<Clip>();
        readonly string folder;

        public ClipStore(string folder) { this.folder = folder; }

        string List { get { return Path.Combine(folder, "clips.txt"); } }
        public string SoundPath(Clip c) { return Path.Combine(folder, c.Id + ".wav"); }
        public string PicturePath(Clip c) { return Path.Combine(folder, c.Id + ".jpg"); }

        public void Load()
        {
            Items.Clear();
            try
            {
                foreach (string line in File.ReadAllLines(List, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    Guid id; int key, picture;
                    // The name of the files comes from here, so only our own kind of name is accepted.
                    if (p.Length != 4 || !Guid.TryParseExact(p[0], "N", out id) || !int.TryParse(p[1], out key) || !int.TryParse(p[2], out picture)) continue;
                    var c = new Clip { Id = id.ToString("N"), Key = key, Picture = picture, Name = p[3] };
                    if (Items.Count < MaxClips && File.Exists(SoundPath(c))) Items.Add(c);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Save()
        {
            var lines = new List<string>();
            foreach (var c in Items) lines.Add(c.Id + "\t" + c.Key + "\t" + c.Picture + "\t" + CleanName(c.Name));
            Directory.CreateDirectory(folder);
            // Written beside it first, so that a crash cannot leave half a list.
            File.WriteAllLines(List + ".new", lines.ToArray(), Encoding.UTF8);
            if (File.Exists(List)) File.Replace(List + ".new", List, null); else File.Move(List + ".new", List);
        }

        public static string CleanName(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s ?? "") b.Append(char.IsControl(c) ? ' ' : c);
            s = b.ToString().Trim();
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        // Adds a new clip or replaces the sound of an existing one. Throws IOException when the disk refuses.
        public void Put(Clip c, short[] sound)
        {
            Directory.CreateDirectory(folder);
            bool added = c.Id == null;
            if (added) { if (Items.Count >= MaxClips) throw new IOException("full"); c.Id = Guid.NewGuid().ToString("N"); }
            if (sound != null)
            {
                string path = SoundPath(c);
                using (var f = File.Create(path + ".new")) Wave.Write(f, sound);
                if (File.Exists(path)) File.Replace(path + ".new", path, null); else File.Move(path + ".new", path);
                c.sound = null;
            }
            if (added) Items.Add(c);
            Save();
        }

        public void Remove(Clip c)
        {
            Items.Remove(c);
            Save();
            try { File.Delete(SoundPath(c)); File.Delete(PicturePath(c)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // Stays in memory only while there is room.
        public short[] Sound(Clip c)
        {
            var s = c.sound == null ? null : (short[])c.sound.Target;
            if (s != null) return s;
            try { using (var f = File.OpenRead(SoundPath(c))) s = Wave.Read(f); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (s != null) c.sound = new WeakReference(s);
            return s;
        }
    }

    // The one kind of file written above; everything else is read by MediaFile.
    static class Wave
    {
        public static void Write(Stream to, short[] data)
        {
            var w = new BinaryWriter(to);
            w.Write(0x46464952); w.Write(36 + data.Length * 2); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16);
            w.Write((short)1); w.Write((short)2); w.Write(ClipStore.Rate); w.Write(ClipStore.Rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(0x61746164); w.Write(data.Length * 2);
            var b = new byte[data.Length * 2];
            Buffer.BlockCopy(data, 0, b, 0, b.Length);
            w.Write(b); w.Flush();
        }

        public static short[] Read(Stream from)
        {
            var h = new byte[44];
            if (from.Length < 48 || from.Length > 44 + ClipStore.Rate * 4L * (ClipStore.MaxSeconds + 1) || from.Read(h, 0, 44) != 44) return null;
            if (BitConverter.ToInt32(h, 0) != 0x46464952 || BitConverter.ToInt32(h, 24) != ClipStore.Rate || BitConverter.ToInt32(h, 32) != (16 << 16 | 4) || BitConverter.ToInt32(h, 36) != 0x61746164) return null;
            var b = new byte[(from.Length - 44) / 4 * 4];
            int n = 0, got;
            while (n < b.Length && (got = from.Read(b, n, b.Length - n)) > 0) n += got;
            var data = new short[b.Length / 2];
            Buffer.BlockCopy(b, 0, data, 0, b.Length);
            return data;
        }
    }

    static class ClipSound
    {
        const float Target = 0.1f, MaxRaise = 8f, Peak = 0.9f;

        // Makes all clips about equally loud, and softens both ends so they do not click.
        public static void Finish(short[] d)
        {
            double sum = 0; int loud = 0, peak = 1;
            const int block = 4800; // 50 ms; silence between words must not count
            for (int at = 0; at < d.Length; at += block)
            {
                double s = 0; int n = Math.Min(block, d.Length - at);
                for (int i = 0; i < n; i++) { int v = Math.Abs((int)d[at + i]); if (v > peak) peak = v; s += (double)v * v; }
                if (Math.Sqrt(s / n) > 100) { sum += s; loud += n; }
            }
            float gain = 1;
            if (loud > 0) gain = (float)(Target * 32768 / Math.Sqrt(sum / loud));
            gain = Math.Min(Math.Min(gain, MaxRaise), Peak * 32768 / peak);
            int frames = d.Length / 2, fade = Math.Min(480, frames / 2);
            for (int i = 0; i < frames; i++)
            {
                float g = gain;
                int edge = Math.Min(i, frames - 1 - i);
                if (edge < fade) g *= edge / (float)fade;
                d[2 * i] = (short)(d[2 * i] * g); d[2 * i + 1] = (short)(d[2 * i + 1] * g);
            }
        }
    }

    // Plays one clip at a time. A new one waits a hundredth of a second until the old one has faded out.
    sealed class ClipVoice
    {
        const int Fade = 480;
        sealed class Play { public short[] Data; public volatile int At, Left = -1; }
        volatile Play now, next;
        public volatile float Gain = 1f;

        public bool Playing { get { return now != null || next != null; } }
        public float Progress { get { var p = now; return p == null || p.Data.Length == 0 ? 0 : (float)p.At / p.Data.Length; } }

        public void Start(short[] data)
        {
            next = new Play { Data = data };
            var p = now;
            if (p != null && p.Left < 0) p.Left = Fade;
        }
        public void Stop() { next = null; var p = now; if (p != null && p.Left < 0) p.Left = Fade; }
        public void Drop() { next = null; now = null; }

        // Adds nothing and returns false when silent. Runs on the sound thread.
        public bool Read(float[] output, int frames)
        {
            var p = now;
            if (p == null) { p = next; if (p == null) return false; next = null; now = p; }
            float g = Gain / 32768f;
            int i = 0;
            for (; i < frames && p.At + 1 < p.Data.Length && p.Left != 0; i++)
            {
                float f = p.Left < 0 ? g : g * p.Left-- / Fade;
                output[2 * i] = p.Data[p.At] * f; output[2 * i + 1] = p.Data[p.At + 1] * f;
                p.At += 2;
            }
            if (i < frames) Array.Clear(output, i * 2, (frames - i) * 2);
            if (p.Left == 0 || p.At + 1 >= p.Data.Length) now = null;
            return true;
        }
    }

    // The last half minute of what is shared. It is only in memory until the user asks to keep it.
    sealed class Recent
    {
        public const int Seconds = 30;
        const int Size = Seconds * ClipStore.Rate * 2;
        readonly object gate = new object();
        short[] ring;
        long written;

        public void Write(float[] data, int frames)
        {
            lock (gate)
            {
                if (ring == null) ring = new short[Size];
                int at = (int)(written % Size);
                for (int i = 0; i < frames * 2; i++)
                {
                    float v = data[i] * 32767f;
                    ring[at] = (short)(v > 32767f ? 32767f : v > -32768f ? v : v <= -32768f ? -32768f : 0f);
                    if (++at == Size) at = 0;
                }
                written += frames * 2;
            }
        }

        // Without the silence at both ends. Null when there is nothing worth keeping.
        public short[] Take()
        {
            short[] all;
            lock (gate)
            {
                if (ring == null) return null;
                all = new short[(int)Math.Min(written, Size)];
                int start = (int)((written - all.Length) % Size), first = Math.Min(all.Length, Size - start);
                Array.Copy(ring, start, all, 0, first); Array.Copy(ring, 0, all, first, all.Length - first);
            }
            int a = 0, b = all.Length;
            while (a < b && Math.Abs((int)all[a]) < 60) a++;
            while (b > a && Math.Abs((int)all[b - 1]) < 60) b--;
            a &= ~1; b = Math.Min(all.Length, b + 1 & ~1);
            if (b - a < ClipStore.Rate / 2) return null;
            var cut = new short[b - a];
            Array.Copy(all, a, cut, 0, cut.Length);
            return cut;
        }

        public void Forget() { lock (gate) { ring = null; written = 0; } }
    }
}
