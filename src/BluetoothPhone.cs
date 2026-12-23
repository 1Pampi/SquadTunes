using System;
using System.Collections.Generic;
using System.Threading;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation;
using Windows.Media.Audio;

namespace SquadTunes
{
    // Makes the computer a Bluetooth speaker for a phone that is already paired in Windows. Needs Windows 10 2004 or newer.
    sealed class BluetoothPhone : IDisposable
    {
        public struct Phone { public string Id, Name; }

        public volatile Phone[] Phones = new Phone[0];
        public volatile bool RadioOn = true, Supported = true;
        public volatile string Wanted, Error; // the phone the user switched on, and why it failed
        volatile bool connected;
        int busy;
        readonly object gate = new object();
        AudioPlaybackConnection connection;

        public bool Connected { get { return connected; } }

        // Both run in the background, because Bluetooth answers slowly.
        public void Refresh() { Run(Find); }
        public void Connect(string id) { Error = null; Wanted = id; Run(delegate { Open(id); }); }
        public void Disconnect() { Wanted = null; Error = null; ThreadPool.QueueUserWorkItem(delegate { lock (gate) Close(); }); }

        void Run(Action work)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool find = work == Find;
                if (find && Interlocked.Exchange(ref busy, 1) == 1) return;
                try { work(); }
                catch (TypeLoadException) { Supported = false; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; if (!find) { Error = e.Message; Wanted = null; } }
                finally { if (find) busy = 0; }
            });
        }

        static T Wait<T>(IAsyncOperation<T> o)
        {
            for (int i = 0; o.Status == AsyncStatus.Started; i++) { if (i > 1500) { o.Cancel(); throw new TimeoutException(); } Thread.Sleep(20); }
            return o.GetResults();
        }

        void Find()
        {
            bool on = false;
            foreach (var r in Wait(Radio.GetRadiosAsync())) on |= r.Kind == RadioKind.Bluetooth && r.State == RadioState.On;
            RadioOn = on;
            var list = new List<Phone>();
            foreach (var d in Wait(DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector()))) list.Add(new Phone { Id = d.Id, Name = d.Name });
            Phones = list.ToArray();
            lock (gate)
            {
                connected = connection != null && connection.State == AudioPlaybackConnectionState.Opened;
                if (connection != null && !connected) { Close(); Wanted = null; } // the phone went away
            }
        }

        void Open(string id)
        {
            lock (gate)
            {
                Close();
                if (Wanted != id) return;
                var c = AudioPlaybackConnection.TryCreateFromId(id);
                if (c == null) throw new InvalidOperationException("The phone was not found");
                connection = c;
                c.Start();
                var r = Wait(c.OpenAsync());
                connected = r.Status == AudioPlaybackConnectionOpenResultStatus.Success;
                if (connected) return;
                Close();
                Error = r.Status.ToString();
                Wanted = null;
            }
        }

        void Close() { connected = false; if (connection != null) connection.Dispose(); connection = null; }

        public void Dispose()
        {
            Wanted = null;
            if (Monitor.TryEnter(gate, 500)) try { if (connection != null) Close(); } finally { Monitor.Exit(gate); }
        }
    }
}
