// The phone remote on this computer only: nothing is opened to the network.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using SquadTunes;

static class RemoteTest
{
    static int failed, port; static string last = "";
    static void Check(string n, bool ok, object i) { Console.WriteLine((ok ? "PASS " : "FAIL ") + n + "  [" + i + "]"); if (!ok) failed++; }
    static string Raw(string request)
    {
        using (var c = new TcpClient("127.0.0.1", port))
        {
            c.ReceiveTimeout = 7000; var s = c.GetStream(); byte[] b = Encoding.ASCII.GetBytes(request);
            try { s.Write(b, 0, b.Length); return new StreamReader(s, Encoding.UTF8).ReadToEnd(); } catch (IOException) { return ""; }
        }
    }
    static string Ask(string line, string key) { return Raw(line + " HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\n" + (key == null ? "" : "X-Key: " + key + "\r\n") + "\r\n"); }

    static int Main(string[] a)
    {
        string key = RemoteServer.NewKey();
        if (a.Length > 1 && a[0] == "qr") { var m = Qr.Make(a[1]); for (int y = 0; y < Qr.Size; y++) { var row = new StringBuilder(); for (int x = 0; x < Qr.Size; x++) row.Append(m[x, y] ? '1' : '0'); Console.WriteLine(row); } return 0; }
        if (a.Length > 0 && a[0] == "serve") // the page with pretend programs, to look at it in a browser
        {
            bool live = false; int mine = 40, theirs = 60; bool only = false, chrome = true, spotify = true; string clip = "";
            using (var demo = new RemoteServer(IPAddress.Loopback, 47811, "00112233445566778899aabbccddeeff", File.ReadAllText("src\\remote.html"), delegate(string x, string v)
            {
                if (x == "live") live = v == "1"; if (x == "mine") mine = int.Parse(v); if (x == "theirs") theirs = int.Parse(v); if (x == "who") only = v == "friends";
                if (x == "clip") clip = clip == v ? "" : v; if (x == "clipstop") clip = "";
                if (x == "picture") return "{\"picture\":\"data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.ASCII.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='320' height='180'><rect width='320' height='180' fill='#7a3b8f'/><circle cx='160' cy='90' r='50' fill='#ffd25e'/></svg>")) + "\"}";
                if (x == "program") { if (v == "chrome.exe") chrome = !chrome; else spotify = !spotify; }
                return "{\"english\":false,\"live\":" + (live ? "true" : "false") + ",\"sending\":" + (live ? "true" : "false") + ",\"onlyFriends\":" + (only ? "true" : "false") + ",\"status\":" + RemoteServer.Quote(live ? "בשידור: Spotify" : "השידור כבוי. החברים שומעים רק אותך.") +
                    ",\"mine\":" + mine + ",\"theirs\":" + theirs + ",\"programs\":[{\"exe\":\"spotify.exe\",\"name\":\"Spotify\",\"playing\":true,\"on\":" + (spotify ? "true" : "false") + "},{\"exe\":\"chrome.exe\",\"name\":\"Google Chrome\",\"playing\":false,\"on\":" + (chrome ? "true" : "false") + "}],\"clips\":[{\"id\":\"a\",\"name\":\"וואו\",\"picture\":1,\"playing\":" + (clip == "a" ? "true" : "false") + "},{\"id\":\"b\",\"name\":\"ניצחון של השנה\",\"picture\":0,\"playing\":" + (clip == "b" ? "true" : "false") + "},{\"id\":\"c\",\"name\":\"Bruh\",\"picture\":0,\"playing\":false},{\"id\":\"d\",\"name\":\"קטע 4\",\"picture\":0,\"playing\":false}]}";
            })) { Console.WriteLine(demo.Link); Thread.Sleep(int.Parse(a[1]) * 1000); }
            return 0;
        }
        using (var r = new RemoteServer(IPAddress.Loopback, 0, key, "<p>page</p>", delegate(string x, string v) { last = x + "=" + v; return x == "bad" ? null : "{\"ok\":" + RemoteServer.Quote("שלום\"<") + "}"; }))
        {
            string link = r.Link; port = int.Parse(link.Substring(17, link.IndexOf('/', 8) - 17));
            string page = Ask("GET /", null);
            Check("remote: page opens, without the key in it", page.Contains("200 OK") && page.Contains("<p>page</p>") && !page.Contains(key), "");
            Check("remote: no key is refused", Ask("GET /state", null).Contains("403") && last == "", last);
            Check("remote: wrong key is refused", Ask("POST /do?a=live&v=1", RemoteServer.NewKey()).Contains("403") && Ask("POST /do?a=live&v=1", key.Substring(1)).Contains("403") && last == "", last);
            Check("remote: right key works", Ask("POST /do?a=theirs&v=55", key).Contains("200 OK") && last == "theirs=55", last);
            string state = Ask("GET /state", key); Check("remote: text is sent safely", state.Contains("\\u05e9") && !state.Contains("\"<\""), "");
            last = ""; Check("remote: a plain link cannot give commands", Ask("GET /do?a=live&v=1", key).Contains("405") && last == "", last);
            Check("remote: another site cannot use the address", Raw("GET /state HTTP/1.1\r\nHost: evil.example\r\nX-Key: " + key + "\r\n\r\n").Contains("403") && last == "", last);
            Check("remote: unknown command and page", Ask("POST /do?a=bad", key).Contains("400") && Ask("GET /../settings.ini", key).Contains("404"), "");
            Check("remote: too long request is dropped", Raw("GET / HTTP/1.1\r\nX: " + new string('a', 20000) + "\r\n\r\n") == "", "");
            var silent = new TcpClient[3]; for (int i = 0; i < 3; i++) silent[i] = new TcpClient("127.0.0.1", port);
            var w = Stopwatch.StartNew(); bool ok = Ask("GET /state", key).Contains("200"); Check("remote: silent visitors do not block it", ok && w.ElapsedMilliseconds < 1000, w.ElapsedMilliseconds + " ms");
            Thread.Sleep(4600); bool closed = true; foreach (var c in silent) { try { c.ReceiveTimeout = 500; closed &= c.GetStream().ReadByte() == -1; } catch (IOException) { closed = false; } c.Close(); }
            Check("remote: silent visitors are closed", closed, "");
        }
        bool gone = false; try { new TcpClient("127.0.0.1", port).Close(); } catch (SocketException) { gone = true; } Check("remote: turning it off closes the door", gone, "");
        Check("remote: home addresses only", RemoteServer.IsHome(IPAddress.Parse("192.168.1.5")) && RemoteServer.IsHome(IPAddress.Parse("172.20.0.1")) && !RemoteServer.IsHome(IPAddress.Parse("8.8.8.8")) && !RemoteServer.IsHome(IPAddress.Parse("172.32.0.1")), "");
        Check("remote: longest link fits the code", ("http://192.168.100.100:47800/#" + key).Length <= Qr.MaxText, "");
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }
}
