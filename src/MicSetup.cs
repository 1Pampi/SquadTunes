using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

namespace SquadTunes
{
    // Installs or removes the component in the user's own microphone. Windows asks for an administrator, so this
    // program starts itself once more for that. The files are inside this program and are unpacked into Program Files,
    // where other programs cannot replace them.
    static class MicSetup
    {
        public const string InstallWord = "--mic-install", RemoveWord = "--mic-remove";
        const string Tool = "squadtunes-mic.exe", Library = "squadtunes_mic.dll";
        public enum Result { Done, Refused, NotAllowed, Undone, Reboot, Failed }

        // Builds without the component do not offer it.
        public static bool Available { get { return typeof(MicSetup).Assembly.GetManifestResourceInfo(Library) != null && typeof(MicSetup).Assembly.GetManifestResourceInfo(Tool) != null; } }

        // Waits until it is finished; call it away from the window's thread.
        public static Result Ask(bool install, string microphone)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(typeof(MicSetup).Assembly.Location, install ? InstallWord + " " + microphone : RemoveWord) { UseShellExecute = true, Verb = "runas" }))
                {
                    p.WaitForExit();
                    return Enum.IsDefined(typeof(Result), p.ExitCode) ? (Result)p.ExitCode : Result.Failed;
                }
            }
            catch (Win32Exception) { return Result.NotAllowed; } // the user said no
        }

        // Runs as an administrator.
        public static int Run(string[] args)
        {
            bool install = args[0] == InstallWord;
            if (install && (args.Length != 2 || !IsMicrophone(args[1]))) return (int)Result.Failed;
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SquadTunes\\setup");
            try
            {
                Directory.CreateDirectory(folder);
                Unpack(Tool, folder);
                Unpack(Library, folder);
                string said;
                int code = Start(Path.Combine(folder, Tool), out said, install ? "install --endpoint " + args[1] + " --verify" : "uninstall --all --restart-audio");
                // Says why, when it did not work. It is next to the component, where only an administrator can write.
                string log = Path.Combine(Path.GetDirectoryName(folder), "setup.txt");
                if (!install && code == 0) File.Delete(log); else File.WriteAllText(log, DateTime.Now + "  " + args[0] + "  code " + code + "\r\n" + said);
                if (!install || code == 5) Delete(folder);
                return (int)(code == 0 ? Result.Done : code == 3 ? Result.Refused : code == 5 ? Result.Undone : code == 6 ? Result.Reboot : Result.Failed);
            }
            catch (IOException) { return (int)Result.Failed; }
            catch (UnauthorizedAccessException) { return (int)Result.Failed; }
            catch (Win32Exception) { return (int)Result.Failed; }
        }

        // {0.0.1.00000000}.{guid}: nothing else may reach the command line.
        internal static bool IsMicrophone(string id)
        {
            const string start = "{0.0.1.00000000}.";
            Guid g;
            return id != null && id.StartsWith(start, StringComparison.Ordinal) && Guid.TryParseExact(id.Substring(start.Length), "B", out g);
        }

        internal static int Start(string file, out string said, string arguments)
        {
            using (var p = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(file) }))
            {
                // Both are read at the same time, so that neither can fill up and stop the tool.
                var errors = new StringBuilder();
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) errors.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                said = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                said += errors;
                return p.ExitCode;
            }
        }

        static void Unpack(string name, string folder)
        {
            using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var to = File.Create(Path.Combine(folder, name))) from.CopyTo(to);
        }

        static void Delete(string folder)
        {
            try { File.Delete(Path.Combine(folder, Tool)); File.Delete(Path.Combine(folder, Library)); Directory.Delete(folder); Directory.Delete(Path.GetDirectoryName(folder)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
