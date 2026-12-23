using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SquadTunes
{
    // One audio device on its own high-priority thread. Sleeps until Windows has data ready.
    abstract class AudioStream : IDisposable
    {
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

        protected readonly AutoResetEvent Ready = new AutoResetEvent(false);
        readonly Thread thread;
        volatile bool stopping;
        public volatile bool Faulted;
        public volatile string Error;

        protected AudioStream(string name)
        {
            thread = new Thread(Run) { IsBackground = true, Name = name };
            thread.SetApartmentState(ApartmentState.MTA);
        }

        public void Start() { thread.Start(); }
        protected abstract IAudioClient Open();
        protected abstract void Pump();

        void Run()
        {
            IAudioClient client = null;
            int index = 0;
            IntPtr boost = IntPtr.Zero;
            try
            {
                client = Open();
                boost = AvSetMmThreadCharacteristicsW("Audio", ref index);
                client.Start();
                while (!stopping)
                {
                    Ready.WaitOne(200);
                    if (!stopping) Pump();
                }
            }
            catch (Exception e) { Error = e.Message; Faulted = true; } // device unplugged etc.; the engine reopens it
            finally
            {
                if (boost != IntPtr.Zero) AvRevertMmThreadCharacteristics(boost);
                if (client != null)
                {
                    try { client.Stop(); } catch (COMException) { }
                    Marshal.ReleaseComObject(client);
                }
            }
        }

        public void Dispose()
        {
            stopping = true;
            Ready.Set();
            if (thread.IsAlive) thread.Join(1500);
        }
    }

    sealed class CaptureStream : AudioStream
    {
        const int Chunk = 4096;
        readonly Func<EventWaitHandle, IAudioClient> open;
        readonly DriftBuffer buffer;
        readonly int channels;
        readonly float[] data;
        IAudioCaptureClient capture;
        public volatile float Boost = 1f;

        public CaptureStream(string name, int channels, DriftBuffer buffer, Func<EventWaitHandle, IAudioClient> open) : base(name)
        {
            this.channels = channels; this.buffer = buffer; this.open = open;
            data = new float[Chunk * channels];
        }

        protected override IAudioClient Open()
        {
            var client = open(Ready);
            capture = Wasapi.Service<IAudioCaptureClient>(client);
            buffer.Clear();
            return client;
        }

        protected override void Pump()
        {
            uint next;
            capture.GetNextPacketSize(out next);
            while (next > 0)
            {
                IntPtr p;
                uint frames, flags;
                capture.GetBuffer(out p, out frames, out flags, IntPtr.Zero, IntPtr.Zero);
                int n = (int)Math.Min(frames, Chunk);
                if ((flags & 2) != 0) Array.Clear(data, 0, n * channels);
                else Marshal.Copy(p, data, 0, n * channels);
                capture.ReleaseBuffer(frames);
                Whisper.Compensate(data, n * channels, Boost);
                buffer.Write(data, n);
                capture.GetNextPacketSize(out next);
            }
        }
    }

    sealed class RenderStream : AudioStream
    {
        const int KeepFrames = 960; // 20 ms queued in Windows
        readonly string deviceId;
        readonly Action<float[], int> fill;
        IAudioClient client;
        IAudioRenderClient render;
        uint size;
        float[] data;

        public RenderStream(string deviceId, Action<float[], int> fill) : base("SquadTunes output") { this.deviceId = deviceId; this.fill = fill; }

        protected override IAudioClient Open()
        {
            IMMDevice device;
            Marshal.ThrowExceptionForHR(Wasapi.CreateEnumerator().GetDevice(deviceId, out device));
            client = Wasapi.OpenDevice(device, 2, Ready);
            render = Wasapi.Service<IAudioRenderClient>(client);
            client.GetBufferSize(out size);
            data = new float[size * 2];
            return client;
        }

        protected override void Pump()
        {
            uint queued;
            client.GetCurrentPadding(out queued);
            int frames = (int)Math.Min(KeepFrames, size) - (int)queued;
            if (frames <= 0) return;
            fill(data, frames);
            IntPtr p;
            render.GetBuffer((uint)frames, out p);
            Marshal.Copy(data, 0, p, frames * 2);
            render.ReleaseBuffer((uint)frames, 0);
        }
    }

    struct MicInfo { public string Id, Name; }

    // Owns every stream and repairs them when devices or programs come and go.
    sealed class Engine : IDisposable
    {
        public readonly Mixer Mixer = new Mixer();
        public volatile string Program = "", MicId = "";
        public volatile bool Broadcasting, OnlyFriends, KeepDevices;
        public readonly DeviceGuard Guard = new DeviceGuard();

        // Status for the window.
        public volatile bool CableFound, ProgramFound, MicWorking, OutputWorking;
        public volatile bool Checked, SpeakerIsCable;

        // Tests receive the mix here instead of a virtual microphone.
        internal Action<float[], int> TestSink = null;
        internal bool TestWithoutMic = false;

        const int MaxFrames = 4096;
        readonly DriftBuffer musicBuffer = new DriftBuffer(2, 1200), micBuffer = new DriftBuffer(1, 1080);
        readonly float[] music = new float[MaxFrames * 2], voice = new float[MaxFrames];
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly QuietSessions quiet;
        readonly Thread thread;
        volatile bool stopping;

        RenderStream output;
        CaptureStream mic, app;
        string outputId, micId;
        int appPid;
        Thread testClock;

        public Engine(string restoreFile)
        {
            quiet = new QuietSessions(restoreFile);
            thread = new Thread(Run) { IsBackground = true, Name = "SquadTunes engine" };
            thread.SetApartmentState(ApartmentState.MTA);
        }

        public void Start() { thread.Start(); }
        public void Wake() { wake.Set(); }

        void Run()
        {
            int devicesAge = 99;
            string cable = null, microphone = null;
            while (!stopping)
            {
                try
                {
                    bool broken = (output != null && output.Faulted) || (mic != null && mic.Faulted);
                    if (++devicesAge >= 2 || broken) { devicesAge = 0; FindDevices(out cable, out microphone); }
                    KeepOutput(cable);
                    KeepMic(CableFound ? microphone : null);
                    KeepApp();
                }
                catch (Exception e) // keep the microphone alive whatever happens to one program or device
                {
                    if (e is OutOfMemoryException) throw;
                }
                Checked = true;
                wake.WaitOne(1000);
            }
            StopApp();
            try { quiet.Restore(); } catch (COMException) { }
            if (mic != null) mic.Dispose();
            if (output != null) output.Dispose();
        }

        void FindDevices(out string cable, out string microphone)
        {
            var all = Wasapi.CreateEnumerator();
            cable = null;
            IMMDeviceCollection list;
            all.EnumAudioEndpoints(Wasapi.Render, Wasapi.Active, out list);
            uint count;
            list.GetCount(out count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice d;
                list.Item(i, out d);
                string name = Wasapi.FriendlyName(d);
                // Newer versions also add "CABLE In 16ch"; the normal stereo input is the right one.
                if (IsCable(name) && (cable == null || name.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase))) d.GetId(out cable);
            }
            CableFound = cable != null || TestSink != null;
            if (KeepDevices) ProtectDevices(all);
            IMMDevice speaker;
            SpeakerIsCable = all.GetDefaultAudioEndpoint(Wasapi.Render, 0, out speaker) == 0 && IsCable(Wasapi.FriendlyName(speaker));

            microphone = null;
            var mics = Microphones();
            foreach (var m in mics) if (m.Id == MicId) microphone = m.Id;
            if (microphone != null) return;
            IMMDevice preferred;
            if (all.GetDefaultAudioEndpoint(Wasapi.Capture, 2, out preferred) == 0)
            {
                string id;
                preferred.GetId(out id);
                foreach (var m in mics) if (m.Id == id) microphone = id;
            }
            if (microphone == null && mics.Count > 0) microphone = mics[0].Id; // the default is our own cable: pick a real one
        }

        void ProtectDevices(IMMDeviceEnumerator all)
        {
            for (int flow = 0; flow < 2; flow++)
            {
                var real = new List<string>();
                IMMDeviceCollection list;
                all.EnumAudioEndpoints(flow, Wasapi.Active, out list);
                uint count;
                list.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice d;
                    list.Item(i, out d);
                    if (IsCable(Wasapi.FriendlyName(d))) continue;
                    string id;
                    d.GetId(out id);
                    real.Add(id);
                }
                for (int role = 0; role < 3; role++)
                {
                    IMMDevice d;
                    string current = null;
                    if (all.GetDefaultAudioEndpoint(flow, role, out d) == 0) d.GetId(out current);
                    string restore = Guard.Check(flow * 3 + role, current, real);
                    if (restore != null) DefaultDevice.Set(restore, role);
                }
            }
        }

        // Installing the cable often makes it the main speaker, and then the user hears nothing.
        // Returns false when there is more than one real speaker and the user has to choose.
        public static bool FixSpeaker()
        {
            string id = null;
            int real = 0;
            IMMDeviceCollection list;
            Wasapi.CreateEnumerator().EnumAudioEndpoints(Wasapi.Render, Wasapi.Active, out list);
            uint count;
            list.GetCount(out count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice d;
                list.Item(i, out d);
                if (IsCable(Wasapi.FriendlyName(d))) continue;
                real++;
                d.GetId(out id);
            }
            if (real != 1) return false;
            DefaultDevice.Set(id);
            return true;
        }

        public static bool IsCable(string name) { return name.IndexOf("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase) >= 0; }

        // Real microphones only. The virtual one would feed the mix back into itself.
        public static List<MicInfo> Microphones()
        {
            var result = new List<MicInfo>();
            IMMDeviceCollection list;
            Wasapi.CreateEnumerator().EnumAudioEndpoints(Wasapi.Capture, Wasapi.Active, out list);
            uint count;
            list.GetCount(out count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice d;
                list.Item(i, out d);
                var m = new MicInfo { Name = Wasapi.FriendlyName(d) };
                d.GetId(out m.Id);
                if (!IsCable(m.Name)) result.Add(m);
            }
            return result;
        }

        void KeepOutput(string cable)
        {
            if (TestSink != null)
            {
                if (testClock == null) { testClock = new Thread(TestClock) { IsBackground = true }; testClock.Start(); }
                OutputWorking = true;
                return;
            }
            if (output != null && (output.Faulted || outputId != cable)) { output.Dispose(); output = null; }
            if (output == null && cable != null) { outputId = cable; output = new RenderStream(cable, Fill); output.Start(); }
            OutputWorking = output != null && !output.Faulted;
        }

        void KeepMic(string id)
        {
            if (TestWithoutMic) return;
            if (mic != null && (mic.Faulted || micId != id)) { mic.Dispose(); mic = null; }
            if (mic == null && id != null)
            {
                micId = id;
                string wanted = id;
                mic = new CaptureStream("SquadTunes microphone", 1, micBuffer, delegate(EventWaitHandle ready)
                {
                    IMMDevice device;
                    Marshal.ThrowExceptionForHR(Wasapi.CreateEnumerator().GetDevice(wanted, out device));
                    return Wasapi.OpenDevice(device, 1, ready);
                });
                mic.Start();
            }
            MicWorking = mic != null && !mic.Faulted;
        }

        void KeepApp()
        {
            if (!Broadcasting || !CableFound)
            {
                Mixer.MusicOn = false;
                if (app != null) { Thread.Sleep(80); StopApp(); } // let the music fade out
                if (quiet.Pending) quiet.Restore();
                ProgramFound = false;
                return;
            }
            var tree = new ProcessTree();
            int pid = Programs.FindPid(Program, tree, appPid);
            if (app != null && (app.Faulted || pid != appPid)) { StopApp(); quiet.Restore(); }
            ProgramFound = pid != 0;
            if (pid == 0) { if (quiet.Pending) quiet.Restore(); return; }
            appPid = pid;

            float boost = 1f;
            if (OnlyFriends) boost = quiet.Apply(tree, pid);
            if (app == null)
            {
                app = new CaptureStream("SquadTunes program", 2, musicBuffer, delegate(EventWaitHandle ready) { return Wasapi.OpenProcessLoopback(pid, ready); });
                app.Boost = boost;
                app.Start();
            }
            else if (OnlyFriends) app.Boost = boost;
            else if (quiet.Pending)
            {
                app.Boost = 1f;    // first stop raising the copy,
                Thread.Sleep(60);  // let queued sound pass,
                quiet.Restore();   // and only then return the real volume
            }
            Mixer.MusicOn = true;
        }

        void StopApp()
        {
            if (app != null) app.Dispose();
            app = null;
            appPid = 0;
            musicBuffer.Clear();
        }

        void Fill(float[] data, int frames)
        {
            musicBuffer.Read(music, frames);
            micBuffer.Read(voice, frames);
            Mixer.Process(music, voice, data, frames);
        }

        void TestClock()
        {
            var data = new float[960];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (long done = 0; !stopping; )
            {
                if (sw.ElapsedMilliseconds * 48 < done + 480) { Thread.Sleep(1); continue; }
                Fill(data, 480);
                TestSink(data, 480);
                done += 480;
            }
        }

        public void Dispose()
        {
            stopping = true;
            wake.Set();
            if (thread.IsAlive) thread.Join(4000);
        }
    }
}
