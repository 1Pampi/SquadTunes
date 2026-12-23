using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SquadTunes
{
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void a1(); void a2(); void a3(); void a4();
        [PreserveSig] int GetUINT32(ref Guid key, out int value);
        [PreserveSig] int GetUINT64(ref Guid key, out long value);
        void a7();
        [PreserveSig] int GetGUID(ref Guid key, out Guid value);
        void a9(); void a10(); void a11(); void a12();
        [PreserveSig] int GetBlob(ref Guid key, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] value, int size, out int length);
        void a14(); void a15(); void a16(); void a17(); void a18();
        void SetUINT32(ref Guid key, int value);
        void SetUINT64(ref Guid key, long value);
        void a21();
        void SetGUID(ref Guid key, ref Guid value);
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaTypeTag { }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10();
        void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20();
        void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29(); void a30();
        void b1(); void b2(); void b3(); void b4(); void b5(); void b6(); void b7(); void b8();
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer { void Lock(out IntPtr data, out int max, out int length); void Unlock(); }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void GetStreamSelection(int stream, out int selected);
        [PreserveSig] int SetStreamSelection(int stream, int selected);
        [PreserveSig] int GetNativeMediaType(int stream, int index, out IMFAttributes type);
        void GetCurrentMediaType(int stream, out IMFAttributes type);
        [PreserveSig] int SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaTypeTag type);
        void SetCurrentPosition(ref Guid format, ref MediaTime time);
        [PreserveSig] int ReadSample(int stream, int control, out int actual, out int flags, out long time, out IMFSample sample);
        void Flush(int stream);
        void a9();
        [PreserveSig] int GetPresentationAttribute(int stream, ref Guid key, out MediaTime value);
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct MediaTime { [FieldOffset(0)] public short Kind; [FieldOffset(8)] public long Value; }

    // Reads sound and pictures from music and video files with what is built into Windows. Use it on one thread.
    sealed class MediaFile : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IMFAttributes attributes, int size);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType([MarshalAs(UnmanagedType.Interface)] out IMFMediaTypeTag type);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IMFAttributes attributes, out IMFSourceReader reader);

        const int Audio = -3, Video = -4, Ended = 2;
        public const int PeakRate = 100; // peaks a second

        static Guid major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            audio = new Guid("73647561-0000-0010-8000-00AA00389B71"), video = new Guid("73646976-0000-0010-8000-00AA00389B71"),
            pcm = new Guid("00000001-0000-0010-8000-00aa00389b71"), real = new Guid("00000003-0000-0010-8000-00aa00389b71"), rgb = new Guid("00000016-0000-0010-8000-00aa00389b71"),
            rateKey = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), channelsKey = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), bitsKey = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            sizeKey = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), strideKey = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
            shownKey = new Guid("d7388766-18fe-48c6-a177-ee894867c8c4"), turnKey = new Guid("c380465d-2271-428c-9b83-ecea3b4a85c1"),
            convert = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), durationKey = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");

        readonly IMFSourceReader reader;
        int rate, channels, bits;
        bool isReal;
        byte[] raw = new byte[0];
        public readonly double Duration; // seconds, 0 when the file does not say
        public readonly bool HasVideo;

        // Throws IOException when Windows cannot read the sound of this file.
        public MediaFile(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException();
            MFStartup(0x00020070, 0);
            IMFAttributes options;
            Check(MFCreateAttributes(out options, 1));
            options.SetUINT32(ref convert, 1);
            Check(MFCreateSourceReaderFromURL(Path.GetFullPath(path), options, out reader));
            try
            {
                reader.SetStreamSelection(-2, 0); // all
                if (reader.SetStreamSelection(Audio, 1) < 0) throw new IOException("no sound");
                if (!Ask(audio, pcm, Audio)) { if (!Ask(audio, real, Audio)) throw new IOException("no decoder"); }
                ReadFormat();
                IMFAttributes native;
                HasVideo = reader.GetNativeMediaType(Video, 0, out native) >= 0;
                MediaTime t;
                if (reader.GetPresentationAttribute(-1, ref durationKey, out t) >= 0) Duration = t.Value / 1e7;
            }
            catch { Dispose(); throw; }
        }

        static void Check(int hr) { if (hr < 0) throw new IOException("media 0x" + hr.ToString("X8")); }

        bool Ask(Guid kind, Guid format, int stream)
        {
            IMFMediaTypeTag type;
            Check(MFCreateMediaType(out type));
            var a = (IMFAttributes)type;
            a.SetGUID(ref major, ref kind); a.SetGUID(ref sub, ref format);
            return reader.SetCurrentMediaType(stream, IntPtr.Zero, type) >= 0;
        }

        void ReadFormat()
        {
            IMFAttributes f; Guid kind;
            reader.GetCurrentMediaType(Audio, out f);
            f.GetUINT32(ref rateKey, out rate); f.GetUINT32(ref channelsKey, out channels); f.GetUINT32(ref bitsKey, out bits); f.GetGUID(ref sub, out kind);
            isReal = kind == real;
            if (rate < 4000 || rate > 768000 || channels < 1 || channels > 32 || (bits != 8 && bits != 16 && bits != 24 && bits != 32)) throw new IOException("format");
        }

        void Seek(double seconds)
        {
            var any = Guid.Empty;
            var t = new MediaTime { Kind = 20, Value = (long)(Math.Max(0, Duration > 0 ? Math.Min(seconds, Duration - 0.05) : seconds) * 1e7) }; // past the end is an error
            reader.SetCurrentPosition(ref any, ref t);
        }

        // The next piece in raw; its length in bytes, or -1 at the end.
        int Next(int stream, out double time)
        {
            while (true)
            {
                int actual, flags, max, length; long at; IMFSample sample;
                Check(reader.ReadSample(stream, 0, out actual, out flags, out at, out sample));
                time = at / 1e7;
                if ((flags & 1) != 0) throw new IOException("read");
                if (stream == Audio && (flags & 32) != 0) ReadFormat(); // some files change in the middle
                if (sample == null) { if ((flags & Ended) != 0) return -1; continue; }
                IMFMediaBuffer b; IntPtr p;
                sample.ConvertToContiguousBuffer(out b);
                b.Lock(out p, out max, out length);
                try { if (raw.Length < length) raw = new byte[length]; Marshal.Copy(p, raw, 0, length); }
                finally { b.Unlock(); Marshal.ReleaseComObject(b); Marshal.ReleaseComObject(sample); }
                return length;
            }
        }

        float Sample(int frame, int channel)
        {
            int at = (frame * channels + channel) * (bits / 8);
            if (isReal) return bits == 32 ? BitConverter.ToSingle(raw, at) : 0;
            return bits == 16 ? BitConverter.ToInt16(raw, at) / 32768f : bits == 24 ? (raw[at] << 8 | raw[at + 1] << 16 | raw[at + 2] << 24) / 2147483648f
                : bits == 32 ? BitConverter.ToInt32(raw, at) / 2147483648f : (raw[at] - 128) / 128f;
        }

        // The shape of the whole sound, for drawing. progress gets what is there so far and answers whether to go on.
        public float[] Peaks(double limit, Func<System.Collections.Generic.List<float>, bool> progress)
        {
            var all = new System.Collections.Generic.List<float>();
            float peak = 0; double due = 0, time; int length; Seek(0);
            while ((length = Next(Audio, out time)) >= 0)
            {
                int frames = length / (channels * bits / 8);
                for (int i = 0; i < frames; i++)
                {
                    for (int c = 0; c < Math.Min(channels, 2); c++) { float v = Math.Abs(Sample(i, c)); if (v > peak && v <= 4) peak = v; }
                    if (++due >= (double)rate / PeakRate) { due -= (double)rate / PeakRate; all.Add(peak); peak = 0; }
                }
                if (all.Count >= limit * PeakRate || (progress != null && !progress(all))) break;
            }
            return all.ToArray();
        }

        // Stereo, 48000 a second.
        public short[] Read(double from, double seconds)
        {
            Seek(Math.Max(0, from - 0.2)); // compressed sound needs a little run-up
            int total = (int)(Math.Min(seconds, ClipStore.MaxSeconds) * ClipStore.Rate);
            var result = new short[total * 2];
            double time; int length, made = 0; long input = 0; double start = -1;
            float[] a = new float[2], b = new float[2], c = new float[2], d = new float[2]; // four neighbours for a smooth curve
            while (made < total && (length = Next(Audio, out time)) >= 0)
            {
                if (start < 0) start = time;
                int frames = length / (channels * bits / 8);
                double step = (double)rate / ClipStore.Rate, first = (from - start) * rate;
                for (int i = 0; i < frames && made < total; i++, input++)
                {
                    var old = a; a = b; b = c; c = d; d = old;
                    d[0] = Sample(i, 0); d[1] = channels > 1 ? Sample(i, 1) : d[0];
                    if (channels >= 6) { float mid = Sample(i, 2) * 0.7f; d[0] += mid + Sample(i, 4) * 0.5f; d[1] += mid + Sample(i, 5) * 0.5f; } // speech of films is in the middle
                    // b is input - 2
                    while (made < total)
                    {
                        double at = first + made * step - (input - 2);
                        if (at >= 1) break;
                        float t = (float)Math.Max(0, at);
                        for (int ch = 0; ch < 2; ch++)
                        {
                            float v = b[ch] + 0.5f * t * (c[ch] - a[ch] + t * (2 * a[ch] - 5 * b[ch] + 4 * c[ch] - d[ch] + t * (3 * (b[ch] - c[ch]) + d[ch] - a[ch])));
                            v *= 32767f;
                            result[made * 2 + ch] = (short)(v > 32767f ? 32767f : v > -32768f ? v : v <= -32768f ? -32768f : 0f);
                        }
                        made++;
                    }
                }
            }
            if (made < total) Array.Resize(ref result, made * 2);
            return result;
        }

        // One picture of a video, or null.
        public Bitmap Frame(double second)
        {
            if (!HasVideo) return null;
            reader.SetStreamSelection(Audio, 0);
            reader.SetStreamSelection(Video, 1);
            try
            {
                if (!Ask(video, rgb, Video)) return null;
                // Many files start their pictures a little after zero, while the sound starts at zero.
                double time; int length = -1;
                Seek(0);
                if (Next(Video, out time) >= 0 && time > 0 && time < 1) second += time;
                Seek(second);
                for (int i = 0; i < 400; i++) // from the last complete picture up to the wanted one
                {
                    int n = Next(Video, out time);
                    if (n < 0) break;
                    length = n;
                    if (time >= second - 0.02) break;
                }
                if (length <= 0) return null;
                IMFAttributes f; long size; int stride;
                reader.GetCurrentMediaType(Video, out f);
                if (f.GetUINT64(ref sizeKey, out size) < 0) return null;
                int w = (int)(size >> 32), h = (int)(size & 0xFFFFFFFF);
                if (w < 1 || h < 1 || w > 16384 || h > 16384) return null;
                if (f.GetUINT32(ref strideKey, out stride) < 0) stride = w * 4;
                int row = Math.Abs(stride);
                if (row < w * 4 || (long)row * h > length) return null;
                // Decoders add rows and columns that are not part of the picture.
                int left = 0, top = 0, fullH = h, n4, turn = 0; var area = new byte[16];
                if (f.GetBlob(ref shownKey, area, 16, out n4) >= 0 && n4 == 16)
                {
                    int x = BitConverter.ToInt16(area, 2), y = BitConverter.ToInt16(area, 6), cx = BitConverter.ToInt32(area, 8), cy = BitConverter.ToInt32(area, 12);
                    if (x >= 0 && y >= 0 && cx > 0 && cy > 0 && x + cx <= w && y + cy <= h) { left = x; top = y; w = cx; h = cy; }
                }
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < h; y++) Marshal.Copy(raw, (stride < 0 ? fullH - 1 - y - top : y + top) * row + left * 4, IntPtr.Add(d.Scan0, y * d.Stride), w * 4);
                bmp.UnlockBits(d);
                IMFAttributes native; // phones save upright videos lying down
                if (reader.GetNativeMediaType(Video, 0, out native) >= 0 && native.GetUINT32(ref turnKey, out turn) >= 0 && turn != 0)
                    bmp.RotateFlip(turn == 90 ? RotateFlipType.Rotate90FlipNone : turn == 180 ? RotateFlipType.Rotate180FlipNone : turn == 270 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone);
                return bmp;
            }
            finally
            {
                reader.SetStreamSelection(Video, 0);
                reader.SetStreamSelection(Audio, 1);
            }
        }

        public void Dispose() { if (reader != null) Marshal.ReleaseComObject(reader); }
    }
}
