using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SquadTunes
{
    // Connects the chosen voice programs to the cable, and always gives them their own microphone back.
    // What was changed is written to disk first, so a crash is repaired on the next start.
    sealed class Routes
    {
        readonly string file;
        string lastCable, hidden;
        readonly Dictionary<string, string> originals = new Dictionary<string, string>(); // program -> device it had before ("" = Windows default)

        public Routes(string file)
        {
            this.file = file;
            try
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int tab = line.IndexOf('\t');
                    if (line.StartsWith("*")) hidden = line.Substring(tab + 1);
                    else if (tab > 0) originals[line.Substring(0, tab)] = line.Substring(tab + 1);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public bool Pending { get { return originals.Count > 0; } }

        public void Apply(ProcessTree tree, string[] wanted, string cable)
        {
            if (cable != null)
            {
                lastCable = cable;
                foreach (string exe in wanted)
                {
                    var pids = Find(tree, exe);
                    if (pids.Count == 0) continue;
                    string now = Current(pids);
                    if (now == cable) { if (!originals.ContainsKey(exe)) { originals[exe] = ""; Save(); } continue; }
                    originals[exe] = now;
                    if (Save()) Set(pids, cable);
                }
            }
            var done = new List<string>();
            foreach (var p in originals)
            {
                if (cable != null && Array.IndexOf(wanted, p.Key) >= 0) continue;
                if (Set(Find(tree, p.Key), p.Value)) done.Add(p.Key); // closed: again when it opens
            }
            if (done.Count == 0) return;
            foreach (string exe in done) originals.Remove(exe);
            Save();
        }

        // An open program that did not react is told again that its microphone changed, so it does not have to be reopened.
        public void Remind(ProcessTree tree, string exe, string cable)
        {
            var pids = Find(tree, exe);
            if (cable == null || Current(pids) != cable) return;
            Set(pids, "");
            Set(pids, cable);
        }

        // Called on exit. A closed program cannot be changed, so the virtual microphone itself is switched off until
        // the next start: Windows then gives every program the real microphone.
        public void Close(ProcessTree tree)
        {
            Apply(tree, new string[0], null);
            if (!Pending || lastCable == null || !DefaultDevice.Show(lastCable, false)) return;
            hidden = lastCable;
            Save();
        }

        // Called on start: switches the virtual microphone on again, only if we switched it off.
        public void Open()
        {
            if (hidden == null || !DefaultDevice.Show(hidden, true)) return;
            hidden = null;
            Save();
        }
        static List<int> Find(ProcessTree tree, string exe)
        {
            var pids = new List<int>();
            foreach (int pid in tree.Pids) if (tree.Name(pid) == exe) pids.Add(pid);
            return pids;
        }

        // Discord and browsers run as several processes, and Windows accepts the change only from those that use sound.
        // The choice is stored for the program file, so one success is enough.
        static bool Set(List<int> pids, string device)
        {
            bool ok = false;
            foreach (int pid in pids) ok |= AppRoute.SetMicrophone(pid, device);
            return ok;
        }

        static string Current(List<int> pids)
        {
            foreach (int pid in pids) { string s = AppRoute.Microphone(pid); if (s != "") return s; }
            return "";
        }

        bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var lines = new List<string>();
                if (hidden != null) lines.Add("*\t" + hidden);
                foreach (var p in originals) lines.Add(p.Key + "\t" + p.Value);
                File.WriteAllLines(file, lines.ToArray(), Encoding.UTF8);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
