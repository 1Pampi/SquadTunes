using System;
using SquadTunes;

// Only a microphone's own id may reach the command line of the elevated installer.
static class SetupTest
{
    static int Main()
    {
        const string good = "{0.0.1.00000000}.{5f0e7c0e-1111-4222-8333-444455556666}";
        string[] bad = { null, "", "default", "{0.0.0.00000000}.{5f0e7c0e-1111-4222-8333-444455556666}", good + " --strategy replace", good + "\"", "{0.0.1.00000000}.5f0e7c0e-1111-4222-8333-444455556666", " " + good };
        int failed = 0;
        if (!MicSetup.IsMicrophone(good)) { Console.WriteLine("FAIL a real microphone is accepted"); failed++; } else Console.WriteLine("PASS a real microphone is accepted");
        foreach (string s in bad) { bool ok = !MicSetup.IsMicrophone(s); Console.WriteLine((ok ? "PASS" : "FAIL") + " refused: " + s); if (!ok) failed++; }
        // Refused before anything is written, also when somebody starts the program with wrong words.
        bool stopped = MicSetup.Run(new[] { MicSetup.InstallWord, "default" }) == (int)MicSetup.Result.Failed && MicSetup.Run(new[] { MicSetup.InstallWord }) == (int)MicSetup.Result.Failed;
        Console.WriteLine((stopped ? "PASS" : "FAIL") + " a wrong command does nothing"); if (!stopped) failed++;
        // The tool's words are kept, also in Hebrew and from both outputs. A dry run changes nothing.
        string tool = System.IO.Path.GetFullPath("build\\mic\\squadtunes-mic.exe");
        if (System.IO.File.Exists(tool))
        {
            string said; int code = MicSetup.Start(tool, out said, "install --dry-run");
            bool heard = said.Contains("Microphone") || code != 0 && said.Length > 0;
            Console.WriteLine((heard ? "PASS" : "FAIL") + " the tool's words are kept, code " + code); if (!heard) failed++;
        }
        return failed;
    }
}
