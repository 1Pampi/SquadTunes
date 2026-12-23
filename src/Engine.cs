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
        public Action Failed; // wakes the engine, which reopens the device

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
            catch (Exception e) { Error = e.Message; Faulted = true; if (Failed != null) Failed(); } // device unplugged etc.; the engine reopens it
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
        public volatile string Program = "", MicId = "", Targets = ""; // lists are separated by ";"
        public volatile bool Broadcasting, OnlyFriends, KeepDevices;
        public readonly DeviceGuard Guard = new DeviceGuard();

        // Status for the window.
        public volatile bool CableFound, ProgramFound, MicWorking, OutputWorking;
        public volatile bool Checked, SpeakerIsCable;
        // True when the component is installed in the user's own microphone. Then no other device is opened or changed.
        // InMicBlocked: with it the microphone cannot be opened by any program, so it has to be removed.
        // InMicMoved: the user changed to a microphone that does not have the component yet.
        public volatile bool InMic, InMicSilent, InMicBlocked, InMicMoved;
        string checkedMic;
        MicLink link;
        int silent;

        // Tests receive the mix here instead of a virtual microphone.
        internal Action<float[], int> TestSink = null;
        internal bool TestWithoutMic = false, TestWithoutRoutes = false;

        // The sound board: one voice for friends, one for the user's own headphones.
        public readonly ClipVoice ClipFriends = new ClipVoice(), ClipMine = new ClipVoice();
        public readonly Recent Recent = new Recent();
        RenderStream headphones;
        internal bool TestWithoutHeadphones = false;

        internal volatile string LastError;

        // Voice programs using a microphone right now: true when it is ours.
        public volatile string[] GamesListening = new string[0]; // games that use a microphone now
        readonly Dictionary<string, bool> kinds = new Dictionary<string, bool>();
        public volatile Dictionary<string, bool> Listening = new Dictionary<string, bool>();

        const int MaxFrames = 4096;
        readonly DriftBuffer micBuffer = new DriftBuffer(1, 1080);
        readonly float[] music = new float[MaxFrames * 2], one = new float[MaxFrames * 2], board = new float[MaxFrames * 2], voice = new float[MaxFrames];
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly QuietSessions quiet;
        readonly Routes routes;
        readonly Thread thread;
        volatile bool stopping;

        RenderStream output;
        CaptureStream mic;
        sealed class Source { public string Exe; public int Pid; public CaptureStream Stream; public DriftBuffer Buffer; }
        volatile Source[] sources = new Source[0]; // replaced as a whole, because the sound thread reads it
        volatile float[] tape;
        volatile int tapeEnd;
        string outputId, micId, connectedTargets;
        Thread testClock;

        public Engine(string restoreFile)
        {
            quiet = new QuietSessions(restoreFile);
            routes = new Routes(restoreFile + ".routes");
            thread = new Thread(Run) { IsBackground = true, Name = "SquadTunes engine", Priority = ThreadPriority.BelowNormal }; // the game comes first
            thread.SetApartmentState(ApartmentState.MTA);
        }

        public void Start() { thread.Start(); }
        public void Wake() { calm = 0; wake.Set(); }

        // True while another program, usually the game, is in use. Then everything that is stable is checked rarely.
        public volatile bool Relaxed;
        volatile int calm;

        // Changes how loud the user hears the chosen programs. Friends keep hearing them at the same level.
        public void Hear(float volume) { Interlocked.Exchange(ref asked, volume); Wake(); }
        float asked = -1;

        void Run()
        {
            int devicesAge = 99;
            string cable = null, microphone = null;
            try { if (!TestWithoutRoutes) routes.Open(); } catch (COMException) { } catch (InvalidCastException) { }
            while (!stopping)
            {
                try
                {
                    KeepClips(); // first, because somebody just pressed a key
                    bool broken = (output != null && output.Faulted) || (mic != null && mic.Faulted);
                    if (++devicesAge >= (Relaxed && calm >= 10 ? 1 : 3) || broken || Targets != connectedTargets) { devicesAge = 0; FindDevices(out cable, out microphone); }
                    KeepOutput(cable);
                    KeepMic(CableFound ? microphone : null);
                    KeepApps();
                }
                catch (Exception e) // keep the microphone alive whatever happens to one program or device
                {
                    if (e is OutOfMemoryException) throw;
                    LastError = e.ToString();
                }
                Checked = true;
                if (calm < 10) calm++;
                wake.WaitOne(Relaxed && calm >= 10 ? 5000 : 1000);
            }
            // Friends' programs get the real microphone back before the cable goes silent.
            try { if (routes.Pending) routes.Close(new ProcessTree()); } catch (COMException) { } catch (InvalidCastException) { }
            StopAll();
            if (link != null) link.Dispose();
            try { quiet.Restore(null, null); } catch (COMException) { }
            if (mic != null) mic.Dispose();
            if (output != null) output.Dispose();
            if (headphones != null) headphones.Dispose();
        }

        // The headphones are opened only while a clip plays in them.
        void KeepClips()
        {
            if (InMic && link != null && ClipFriends.Playing) link.Start(Fill);
            if (Checked && !CableFound) ClipFriends.Drop(); // nobody could hear it
            if (headphones != null && (headphones.Faulted || !ClipMine.Playing)) { if (headphones.Faulted) ClipMine.Drop(); headphones.Dispose(); headphones = null; }
            if (!ClipMine.Playing || TestWithoutHeadphones || headphones != null) return;
            IMMDevice d; string id;
            if (Wasapi.CreateEnumerator().GetDefaultAudioEndpoint(Wasapi.Render, 0, out d) != 0 || IsCable(Wasapi.FriendlyName(d))) { ClipMine.Drop(); return; }
            d.GetId(out id);
            headphones = new RenderStream(id, delegate(float[] data, int frames) { if (!ClipMine.Read(data, frames)) Array.Clear(data, 0, frames * 2); }) { Failed = Wake };
            headphones.Start();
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
            if (link != null && !MicLink.Installed) { link.Dispose(); link = null; }
            if (link == null && TestSink == null) link = MicLink.Open();
            InMic = link != null;
            if (InMic) cable = null; // programs that were moved to the cable get their own microphone back
            CableFound = cable != null || TestSink != null || InMic;
            ConnectVoice(cable);
            if (KeepDevices) ProtectDevices(all);
            IMMDevice speaker;
            SpeakerIsCable = all.GetDefaultAudioEndpoint(Wasapi.Render, 0, out speaker) == 0 && IsCable(Wasapi.FriendlyName(speaker));

            microphone = RealMicrophone(InMic ? "" : MicId); // always the one the computer uses now
            InMicMoved = InMic && !TestWithoutMic && microphone != null && !MicLink.IsIn(microphone);
            if (!InMic) { InMicBlocked = false; checkedMic = null; }
            else if (!TestWithoutMic && microphone != null && (InMicBlocked || microphone != checkedMic)) { checkedMic = microphone; InMicBlocked = Blocked(all, microphone); }
        }

        readonly Dictionary<string, int> waiting = new Dictionary<string, int>(); // checks since a chosen program should have moved

        void ConnectVoice(string cable)
        {
            connectedTargets = Targets;
            string output = null; // the microphone side of the cable
            var tree = new ProcessTree();
            var listening = new Dictionary<string, bool>();
            foreach (var s in AudioSessions.All(Wasapi.Capture))
            {
                if (!s.Active) continue;
                string exe = tree.Name(tree.Root(s.Pid));
                if (exe == null || exe == "squadtunes.exe") continue;
                bool ours;
                listening.TryGetValue(exe, out ours);
                listening[exe] = ours || (InMic ? MicLink.IsIn(s.Device) : s.OnCable); // another microphone does not get the music
                if (!kinds.ContainsKey(exe)) kinds[exe] = Games.IsGame(s.Id);
            }
            var games = new List<string>();
            foreach (string exe in listening.Keys) if (kinds[exe]) games.Add(exe);
            GamesListening = games.ToArray();
            Listening = listening;
            // Somebody records from the microphone, but the component gives no sign of life: Windows did not load it.
            silent = InMic && listening.ContainsValue(true) && !link.InUse ? silent + 1 : 0;
            InMicSilent = silent >= 3;
            if (TestWithoutRoutes) return;
            if (InMic) { if (routes.Pending) routes.Apply(tree, new string[0], null); return; }
            if (cable != null)
            {
                IMMDeviceCollection list;
                Wasapi.CreateEnumerator().EnumAudioEndpoints(Wasapi.Capture, Wasapi.Active, out list);
                uint count;
                list.GetCount(out count);
                for (uint i = 0; i < count; i++) { IMMDevice d; list.Item(i, out d); if (IsCable(Wasapi.FriendlyName(d))) d.GetId(out output); }
            }
            string[] wanted = Settings.Split(Targets);
            if (wanted.Length > 0 || routes.Pending) routes.Apply(tree, wanted, output);
            foreach (string exe in wanted)
            {
                bool ours;
                if (!listening.TryGetValue(exe, out ours) || ours) { waiting.Remove(exe); continue; }
                int n;
                waiting.TryGetValue(exe, out n);
                waiting[exe] = ++n;
                if (n == 2 || n == 4 || n == 8) routes.Remind(tree, exe, output);
            }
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

        // Asks Windows to prepare the microphone, without recording from it.
        static bool Blocked(IMMDeviceEnumerator all, string id)
        {
            IMMDevice d;
            if (all.GetDevice(id, out d) != 0) return false;
            using (var ready = new AutoResetEvent(false))
            {
                IAudioClient client = null;
                try { client = Wasapi.OpenDevice(d, 2, ready); return false; }
                catch (COMException e) { return IsGraphError(e.ErrorCode); }
                catch (NotImplementedException e) { return IsGraphError(e.HResult); }
                finally { if (client != null) Marshal.ReleaseComObject(client); }
            }
        }

        // 0x887C....: the audio engine could not build its chain of effects. A microphone that is busy or unplugged gives other codes.
        internal static bool IsGraphError(int code) { return (code >> 16 & 0xFFFF) == 0x887C; }

        // The microphone that voice programs use: the chosen one, or the default of Windows. Null when there is none.
        public static string RealMicrophone(string chosen)
        {
            var mics = Microphones();
            foreach (var m in mics) if (m.Id == chosen) return m.Id;
            IMMDevice d;
            string id = null;
            if (Wasapi.CreateEnumerator().GetDefaultAudioEndpoint(Wasapi.Capture, 2, out d) == 0) d.GetId(out id);
            foreach (var m in mics) if (m.Id == id) return id;
            return mics.Count > 0 ? mics[0].Id : null;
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
            if (InMic)
            {
                // Also for a moment after sharing stops, so the music fades out instead of being cut.
                if ((Broadcasting && ProgramFound) || ClipFriends.Playing) link.Start(Fill); else if (!Mixer.MusicOn && Mixer.MusicLevel < 0.001f) link.Stop();
                OutputWorking = true;
                return;
            }
            if (output == null && cable != null) { outputId = cable; output = new RenderStream(cable, Fill) { Failed = Wake }; output.Start(); }
            OutputWorking = output != null && !output.Faulted;
        }

        void KeepMic(string id)
        {
            if (InMic) id = null; // the voice goes straight from the microphone to the programs
            if (mic != null && (mic.Faulted || micId != id)) { mic.Dispose(); mic = null; }
            if (InMic) { MicWorking = true; return; }
            if (TestWithoutMic) return;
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
                mic.Failed = Wake;
                mic.Start();
            }
            MicWorking = mic != null && !mic.Faulted;
        }

        void KeepApps()
        {
            string[] wanted = Broadcasting && CableFound ? Settings.Split(Program) : new string[0];
            float hear = Interlocked.Exchange(ref asked, -1);
            if (wanted.Length == 0)
            {
                Mixer.MusicOn = false;
                if (sources.Length > 0) { Thread.Sleep(80); StopAll(); } // let the music fade out
                if (quiet.Pending) quiet.Restore(null, null);
                if (hear >= 0)
                {
                    var now = new ProcessTree();
                    var chosen = new List<int>();
                    foreach (string exe in Settings.Split(Program)) { int pid = Programs.FindPid(exe, now, 0); if (pid != 0) chosen.Add(pid); }
                    quiet.Change(now, chosen, hear);
                }
                ProgramFound = false;
                return;
            }
            var tree = new ProcessTree();
            var keep = new List<Source>();
            var pids = new List<int>();
            var missing = new List<string>();
            foreach (string exe in wanted)
            {
                Source old = Array.Find(sources, delegate(Source s) { return s.Exe == exe; });
                int pid = Programs.FindPid(exe, tree, old == null ? 0 : old.Pid);
                if (pid == 0) continue;
                pids.Add(pid);
                if (old != null && old.Pid == pid && !old.Stream.Faulted) keep.Add(old); else missing.Add(exe);
            }
            Replace(keep);
            ProgramFound = pids.Count > 0;
            if (hear >= 0)
            {
                bool louder = false;
                if (!OnlyFriends) foreach (var s in sources) if (s.Stream.Boost > 1f / hear) { s.Stream.Boost = 1f / hear; louder = true; }
                if (louder) Thread.Sleep(60); // the same order as below, so friends never get a loud burst
                quiet.Change(tree, pids, hear);
                if (!louder && !OnlyFriends && sources.Length > 0) Thread.Sleep(60); // sound from before the change must not be raised
            }
            var quietPids = OnlyFriends ? pids : new List<int>();
            if (!OnlyFriends && quiet.Pending)
            {
                foreach (var s in sources) s.Stream.Boost = 1f; // first stop raising the copies,
                Thread.Sleep(60);                               // let queued sound pass,
            }
            if (quiet.Pending) quiet.Restore(tree, quietPids);  // and only then return the real volume
            var sounds = OnlyFriends ? null : AudioSessions.All();
            foreach (var s in sources) s.Stream.Boost = OnlyFriends ? quiet.Apply(tree, s.Pid) : BoostOf(sounds, tree, s.Pid);
            foreach (string exe in missing)
            {
                int pid = Programs.FindPid(exe, tree, 0);
                // A program started by another chosen one is already inside its sound.
                if (pid == 0 || pids.Exists(delegate(int p) { return p != pid && tree.IsInside(pid, p); })) continue;
                var s = new Source { Exe = exe, Pid = pid, Buffer = new DriftBuffer(2, 1200) };
                float boost = OnlyFriends ? quiet.Apply(tree, pid) : BoostOf(sounds, tree, pid);
                s.Stream = new CaptureStream("SquadTunes program", 2, s.Buffer, delegate(EventWaitHandle ready) { return Wasapi.OpenProcessLoopback(pid, ready); });
                s.Stream.Failed = Wake;
                s.Stream.Boost = boost;
                s.Stream.Start();
                keep.Add(s);
            }
            sources = keep.ToArray();
            Mixer.MusicOn = ProgramFound;
        }

        static float BoostOf(List<SessionInfo> sounds, ProcessTree tree, int pid)
        {
            float v = AudioSessions.Volume(sounds, tree, pid);
            return v > 0 ? 1f / Math.Max(v, Whisper.Quiet) : 1f;
        }

        void Replace(List<Source> keep)
        {
            var old = sources;
            if (old.Length == keep.Count) return;
            sources = keep.ToArray();
            foreach (var s in old) if (!keep.Contains(s)) s.Stream.Dispose();
        }
        void StopAll() { Replace(new List<Source>()); }

        void Fill(float[] data, int frames)
        {
            Array.Clear(music, 0, frames * 2);
            foreach (var s in sources)
            {
                s.Buffer.Read(one, frames);
                for (int i = 0; i < frames * 2; i++) music[i] += one[i];
            }
            if (sources.Length > 0) Recent.Write(music, frames);
            micBuffer.Read(voice, frames);
            Mixer.Process(music, voice, data, frames, ClipFriends.Read(board, frames) ? board : null);
            var t = tape;
            if (t == null || InMic || tapeEnd >= t.Length) return;
            int n = Math.Min(frames * 2, t.Length - tapeEnd);
            Array.Copy(data, 0, t, tapeEnd, n);
            tapeEnd += n;
        }

        // Records exactly what friends receive, so the user can hear it.
        public void StartTape(int seconds) { tape = null; tapeEnd = 0; tape = new float[seconds * 96000]; if (InMic) RecordMic(tape); }

        // The user's own microphone already carries voice and music together, so that is what is recorded.
        void RecordMic(float[] to)
        {
            var t = new Thread(delegate()
            {
                var buffer = new DriftBuffer(2, 1200);
                var block = new float[960];
                using (var stream = new CaptureStream("SquadTunes check", 2, buffer, delegate(EventWaitHandle ready)
                {
                    IMMDevice device;
                    Marshal.ThrowExceptionForHR(Wasapi.CreateEnumerator().GetDevice(RealMicrophone(""), out device));
                    return Wasapi.OpenDevice(device, 2, ready);
                }))
                {
                    stream.Start();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    // By the clock, so that it also ends when the microphone gives nothing.
                    for (int at = 0; at < to.Length && tape == to && !stopping; )
                    {
                        if (clock.ElapsedMilliseconds * 96 < at + block.Length) { Thread.Sleep(2); continue; }
                        buffer.Read(block, 480);
                        int n = Math.Min(block.Length, to.Length - at);
                        Array.Copy(block, 0, to, at, n);
                        at += n;
                        if (tape == to) tapeEnd = at;
                    }
                }
            }) { IsBackground = true, Name = "SquadTunes check" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
        public float[] TakeTape()
        {
            var t = tape;
            if (t == null || tapeEnd < t.Length) return null;
            tape = null;
            return t;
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
