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
                    int pid = Find(tree, exe);
                    if (pid == 0) continue;
                    string now = AppRoute.Microphone(pid);
                    if (now == cable) { if (!originals.ContainsKey(exe)) { originals[exe] = ""; Save(); } continue; }
                    originals[exe] = now;
                    if (Save()) AppRoute.SetMicrophone(pid, cable);
                }
            }
            var done = new List<string>();
            foreach (var p in originals)
            {
                if (cable != null && Array.IndexOf(wanted, p.Key) >= 0) continue;
                int pid = Find(tree, p.Key);
                if (pid != 0 && AppRoute.SetMicrophone(pid, p.Value)) done.Add(p.Key); // closed: again when it opens
            }
            if (done.Count == 0) return;
            foreach (string exe in done) originals.Remove(exe);
            Save();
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
        static int Find(ProcessTree tree, string exe)
        {
            foreach (int pid in tree.Pids) if (tree.Name(pid) == exe) return tree.Root(pid);
            return 0;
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
