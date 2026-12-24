// "update.exe" checks the rules; "update.exe online" also downloads the published version into a temporary folder.
using System;
using System.IO;
using System.Security.Cryptography;
using SquadTunes;

static class UpdateTest
{
    static int failed;
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static bool Throws(Action a) { try { a(); return false; } catch (InvalidDataException) { return true; } }
    static string Sha(string f) { using (var s = File.OpenRead(f)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }

    static string File_(string name, string hash) { return "{\n \"name\": \"" + name + "\",\n \"uploader\": { \"login\": \"x\" },\n \"size\": 5,\n \"digest\": \"sha256:" + hash + "\"\n}"; }

    static int Main(string[] a)
    {
        string hash = new string('a', 64), good = "{\"tag_name\": \"v2.10.3\", \"assets\": [" + File_("SquadTunes.exe", hash) + "]}";
        var r = Updater.Parse(good); Check("update: reads the release", r.Version == new Version(2, 10, 3) && r.Sha256 == hash, r.Version);
        string many = good.Replace("[{", "[" + File_("LICENSE.txt", new string('b', 64)) + ", " + File_("SquadTunes-linux.tar.gz", new string('c', 64)) + ", {").Replace("}]", "}, " + File_("SquadTunes.exe.txt", new string('d', 64)) + "]");
        Check("update: finds the program between other files", Updater.Parse(many).Sha256 == hash, "");
        Check("update: refuses a release without the program, or without its fingerprint", Throws(delegate { Updater.Parse(many.Replace("\"SquadTunes.exe\"", "\"Other.exe\"")); }) && Throws(delegate { Updater.Parse(many.Replace("sha256:" + hash, "")); }), "");
        Check("update: strange answers are refused", Throws(delegate { Updater.Parse("{}"); }) && Throws(delegate { Updater.Parse(good.Replace("v2.10.3", "v2/../x")); }) && Throws(delegate { Updater.Parse(good.Replace("sha256:aa", "sha256:zz")); }), "");
        Check("update: only newer versions", Updater.IsNewer(new Version("1.10.0"), new Version("1.9.9.0")) && !Updater.IsNewer(new Version("1.5.0"), new Version("1.5.0.0")) && !Updater.IsNewer(new Version("1.4.9"), new Version("1.5.0.0")), "");
        string dir = Path.Combine(Path.GetTempPath(), "squadtunes-update-test"); Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, "App.exe"), fresh = exe + ".new"; File.Delete(exe + ".old");
        File.WriteAllText(exe, "old"); File.WriteAllText(fresh, "new");
        Check("update: a damaged file changes nothing", Throws(delegate { Updater.Replace(fresh, exe, hash); }) && File.ReadAllText(exe) == "old", "");
        using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) Updater.Replace(fresh, exe, Sha(fresh)); // open, like a running program
        Check("update: replaces the program", File.ReadAllText(exe) == "new" && File.Exists(exe + ".old") && !File.Exists(fresh), "");
        Updater.Clean(exe); Check("update: the old copy is removed", !File.Exists(exe + ".old"), "");
        bool blocked = false; File.WriteAllText(fresh, "newer"); string sha = Sha(fresh);
        using (File.Open(fresh, FileMode.Open, FileAccess.Read, FileShare.Read)) { try { Updater.Replace(fresh, exe, sha); } catch (IOException) { blocked = true; } }
        Check("update: failing in the middle brings the program back", blocked && File.ReadAllText(exe) == "new", "");
        if (a.Length > 0 && a[0] == "online")
        {
            var now = Updater.Check(); int last = 0; Updater.Install(now, exe, delegate(int p) { last = p; });
            Check("update: real download", Sha(exe) == now.Sha256 && System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion == now.Version + ".0" && last == 100, now.Version);
        }
        foreach (string f in Directory.GetFiles(dir)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } Directory.Delete(dir);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }
}
