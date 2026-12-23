using System;
using System.Runtime.InteropServices;

namespace SquadTunes
{
    // Windows' own "app volume and device preferences": gives one program a different default microphone.
    // The user's real default microphone is never touched. Undocumented, so every failure is reported, not thrown.
    static class AppRoute
    {
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string text, int length, out IntPtr hstring);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr hstring);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out int length);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetEndpoint(IntPtr self, int pid, int flow, int role, IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetEndpoint(IntPtr self, int pid, int flow, int role, out IntPtr device);

        const int SetSlot = 25; // 3 IUnknown + 3 IInspectable + 19 others
        const string Prefix = "\\\\?\\SWD#MMDEVAPI#", CaptureSuffix = "#{2eef81be-33fa-4800-9670-1cd474972c3f}";
        static readonly Guid[] Versions = { new Guid("ab3d4648-e242-459f-b02f-541c70306324"), new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258") };

        static IntPtr Factory()
        {
            IntPtr name, factory = IntPtr.Zero;
            const string type = "Windows.Media.Internal.AudioPolicyConfig";
            if (WindowsCreateString(type, type.Length, out name) < 0) return IntPtr.Zero;
            try
            {
                foreach (Guid v in Versions) { Guid iid = v; if (RoGetActivationFactory(name, ref iid, out factory) >= 0) return factory; }
                return IntPtr.Zero;
            }
            finally { WindowsDeleteString(name); }
        }

        static T Method<T>(IntPtr self, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size), typeof(T));
        }

        // An empty id gives the program back the normal Windows default.
        public static bool SetMicrophone(int pid, string deviceId)
        {
            IntPtr f = Factory(), text = IntPtr.Zero;
            if (f == IntPtr.Zero) return false;
            try
            {
                if (!string.IsNullOrEmpty(deviceId)) { string full = Prefix + deviceId + CaptureSuffix; WindowsCreateString(full, full.Length, out text); }
                var set = Method<SetEndpoint>(f, SetSlot);
                bool ok = true;
                for (int role = 0; role < 3; role++) ok &= set(f, pid, Wasapi.Capture, role, text) >= 0;
                return ok;
            }
            finally { if (text != IntPtr.Zero) WindowsDeleteString(text); Marshal.Release(f); }
        }

        // The device id this program was given, or "" when it follows Windows.
        public static string Microphone(int pid)
        {
            IntPtr f = Factory(), text;
            if (f == IntPtr.Zero) return "";
            try
            {
                if (Method<GetEndpoint>(f, SetSlot + 1)(f, pid, Wasapi.Capture, 0, out text) < 0 || text == IntPtr.Zero) return "";
                int n;
                string s = Marshal.PtrToStringUni(WindowsGetStringRawBuffer(text, out n));
                WindowsDeleteString(text);
                if (s.StartsWith(Prefix)) s = s.Substring(Prefix.Length);
                int end = s.LastIndexOf("#{");
                return end > 0 ? s.Substring(0, end) : s;
            }
            finally { Marshal.Release(f); }
        }
    }
}
