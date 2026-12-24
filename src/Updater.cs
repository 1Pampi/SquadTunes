using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SquadTunes
{
    // Updates the program from its own GitHub releases. Uses the internet only when the user presses the button.
    sealed class Updater
    {
        const string Api = "https://api.github.com/repos/1Pampi/SquadTunes/releases/latest";
        const string Files = "https://github.com/1Pampi/SquadTunes/releases/download/v{0}/SquadTunes.exe";
        public const string Download = "https://github.com/1Pampi/SquadTunes/releases/latest/download/SquadTunes.exe"; // always the newest version
        const int MaxSize = 30 * 1024 * 1024;

        public struct Release { public Version Version; public string Sha256; }

        // The answer must contain a normal version and the fingerprint of the program itself, or there is nothing to install. The release may hold other files too.
        public static Release Parse(string json)
        {
            var v = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v(\\d{1,4}\\.\\d{1,4}\\.\\d{1,4})\"");
            var h = Regex.Matches(json, "\"name\"\\s*:\\s*\"SquadTunes\\.exe\"(?:(?!\"name\"\\s*:).)*?\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\"", RegexOptions.Singleline);
            if (!v.Success || h.Count != 1) throw new InvalidDataException("Unexpected answer");
            return new Release { Version = new Version(v.Groups[1].Value), Sha256 = h[0].Groups[1].Value };
        }

        public static bool IsNewer(Version found, Version mine) { return found > new Version(mine.Major, mine.Minor, mine.Build); }

        static HttpWebResponse Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "SquadTunes"; r.Timeout = r.ReadWriteTimeout = 15000;
            return (HttpWebResponse)r.GetResponse();
        }

        public static Release Check()
        {
            using (var a = Get(Api)) using (var s = new StreamReader(a.GetResponseStream())) return Parse(s.ReadToEnd());
        }

        // Downloads next to the program, checks the fingerprint, and only then replaces it.
        public static void Install(Release r, string exe, Action<int> percent)
        {
            string fresh = exe + ".new";
            try
            {
                using (var a = Get(string.Format(Files, r.Version))) using (var from = a.GetResponseStream()) using (var to = File.Create(fresh))
                {
                    var b = new byte[65536];
                    long done = 0, total = a.ContentLength;
                    for (int n; (n = from.Read(b, 0, b.Length)) > 0; )
                    {
                        to.Write(b, 0, n);
                        done += n;
                        if (done > MaxSize) throw new InvalidDataException("The file is too big");
                        if (total > 0) percent((int)(done * 100 / total));
                    }
                }
                Replace(fresh, exe, r.Sha256);
            }
            finally { try { File.Delete(fresh); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        // Windows lets a running program be renamed, so the old one steps aside and comes back if anything fails.
        public static void Replace(string fresh, string exe, string sha256)
        {
            if (Hash(fresh) != sha256) throw new InvalidDataException("The file is damaged");
            string old = exe + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            try { File.Move(fresh, exe); }
            catch { File.Move(old, exe); throw; }
            try { File.SetAttributes(old, FileAttributes.Hidden); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        static string Hash(string file)
        {
            using (var s = File.OpenRead(file)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        // Removes the previous version, once it has really closed.
        public static void Clean(string exe)
        {
            string old = exe + ".old";
            for (int i = 0; i < 20 && File.Exists(old); i++)
            {
                try { File.SetAttributes(old, FileAttributes.Normal); File.Delete(old); return; }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
                System.Threading.Thread.Sleep(500);
            }
        }
    }
}
