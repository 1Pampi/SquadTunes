using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace SquadTunes
{
    // Sends music to the component inside the user's own microphone (folder "mic") through a small shared file.
    // The layout is in mic/src/protocol/include/somike/protocol/shared_ring.h. When nothing is sent, or this
    // program is gone, the component leaves the microphone exactly as it is.
    sealed class MicLink : IDisposable
    {
        const int Magic = 0x4E555453, Version = 1, Header = 4096, Rate = 48000, Channels = 2, Capacity = 1 << 15;
        const int Position = 64, Heartbeat = 72, State = 80, Session = 84, MusicGain = 88, VoiceGain = 92, Alive = 128;
        const int Block = 480; // 10 ms

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        readonly MemoryMappedFile file;
        readonly MemoryMappedViewAccessor view;
        readonly IntPtr memory;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        Thread thread;
        volatile bool stopping;

        static string FilePath
        {
            get { return Path.Combine(Environment.GetEnvironmentVariable("ProgramData") ?? "C:\\ProgramData", "SquadTunes\\ring-v1.bin"); }
        }

        public static bool Installed { get { return File.Exists(FilePath); } }

        // Whether this microphone passes through the component.
        public static bool IsIn(string microphone)
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = machine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\Capture\\" + microphone.Substring(microphone.LastIndexOf('.') + 1) + "\\FxProperties"))
                return key != null && string.Equals(key.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7") as string, "{AB6BB1AF-9C4C-45B3-A592-D08B57AE3885}", StringComparison.OrdinalIgnoreCase);
        }

        // Null when the component is not installed.
        public static MicLink Open()
        {
            MicLink link = null;
            try
            {
                link = new MicLink();
                if (link.Int(0) == Magic && link.Int(4) == Version && link.Int(8) == Header && link.Int(12) == Rate && link.Int(16) == Channels && link.Int(20) == Capacity) return link;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { } // smaller than expected
            if (link != null) link.Dispose();
            return null;
        }

        MicLink()
        {
            var stream = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                if (stream.Length < Header + Capacity * Channels * 4) throw new IOException("ring too small");
                file = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.ReadWrite, null, HandleInheritability.None, false);
            }
            catch { stream.Dispose(); throw; }
            view = file.CreateViewAccessor(0, Header + Capacity * Channels * 4);
            memory = view.SafeMemoryMappedViewHandle.DangerousGetHandle();
        }

        int Int(int place) { return Marshal.ReadInt32(memory, place); }

        // The component reads the numbers from another process, so the sound must be there before its position.
        void Put(int place, int value) { Thread.MemoryBarrier(); Marshal.WriteInt32(memory, place, value); }
        void Put(int place, long value) { Thread.MemoryBarrier(); Marshal.WriteInt64(memory, place, value); }

        // True while a program uses the microphone and the component works in it (it reports once a second).
        public bool InUse { get { long last = Marshal.ReadInt64(memory, Alive); return last != 0 && (long)GetTickCount64() - last < 2500; } }

        public bool Sending { get { return thread != null; } }

        // fill gets a stereo buffer and a number of frames, every 10 ms.
        public void Start(Action<float[], int> fill)
        {
            if (thread != null) return;
            stopping = false;
            Put(MusicGain, BitConverter.ToInt32(BitConverter.GetBytes(1f), 0));
            Put(VoiceGain, BitConverter.ToInt32(BitConverter.GetBytes(1f), 0)); // the user's voice always passes as it is
            Put(Session, Int(Session) + 1);
            Put(Heartbeat, (long)GetTickCount64());
            Put(State, 1);
            thread = new Thread(delegate() { Run(fill); }) { IsBackground = true, Name = "SquadTunes to microphone", Priority = ThreadPriority.AboveNormal };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Stop()
        {
            if (thread == null) return;
            stopping = true;
            wake.Set();
            thread.Join(1000);
            thread = null;
            Put(State, 0);
        }

        void Run(Action<float[], int> fill)
        {
            var data = new float[Block * Channels];
            var clock = Stopwatch.StartNew();
            long done = 0;
            while (!stopping)
            {
                long due = clock.ElapsedTicks * Rate / Stopwatch.Frequency;
                if (due - done > Rate / 5) done = due - Block; // the computer slept: continue from now
                while (done + Block <= due) { fill(data, Block); Write(data); done += Block; }
                wake.WaitOne(5);
            }
        }

        void Write(float[] data)
        {
            long at = Marshal.ReadInt64(memory, Position);
            int start = (int)(at & (Capacity - 1)), first = Math.Min(Block, Capacity - start);
            Marshal.Copy(data, 0, IntPtr.Add(memory, Header + start * Channels * 4), first * Channels);
            if (first < Block) Marshal.Copy(data, first * Channels, IntPtr.Add(memory, Header), (Block - first) * Channels);
            Put(Position, at + Block);
            Put(Heartbeat, (long)GetTickCount64());
        }

        public void Dispose()
        {
            Stop();
            if (view != null) view.Dispose();
            if (file != null) file.Dispose();
        }
    }
}
