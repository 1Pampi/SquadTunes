using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SquadTunes
{
    // The phone remote: one page and a few commands for phones in the same home network. Off until the user turns it on.
    // Every command needs the secret key from the QR code. Nothing is ever sent to the internet.
    sealed class RemoteServer : IDisposable
    {
        public const int Port = 47800;
        const int MaxRequest = 8192, MaxClients = 8, Deadline = 4000;

        readonly string page, key;
        readonly Func<string, string, string> act; // (command, value) -> state as JSON, or null when unknown
        readonly TcpListener listener;
        readonly string host;
        int clients;
        volatile bool stopping;

        public readonly IPAddress Address;
        public string Link { get { return "http://" + host + "/#" + key; } }

        // Throws SocketException when the port is taken.
        public RemoteServer(IPAddress address, int port, string key, string page, Func<string, string, string> act)
        {
            this.key = key; this.page = page; this.act = act; Address = address;
            listener = new TcpListener(address, port);
            listener.Start(16);
            host = address + ":" + ((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true, Name = "SquadTunes remote" }.Start();
        }

        public static string NewKey()
        {
            var b = new byte[16];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        // This computer's address in the home network, or null.
        public static IPAddress HomeAddress()
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = n.GetIPProperties();
                bool router = false;
                foreach (var g in p.GatewayAddresses) router |= g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any);
                if (!router) continue;
                foreach (var a in p.UnicastAddresses) if (IsHome(a.Address) && !IPAddress.IsLoopback(a.Address)) return a.Address;
            }
            return null;
        }

        public static bool IsHome(IPAddress a)
        {
            if (a.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = a.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168);
        }

        void Accept()
        {
            while (!stopping)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch (SocketException) { if (stopping) return; Thread.Sleep(200); continue; }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; }
                if (Interlocked.Increment(ref clients) > MaxClients || !IsHome(((IPEndPoint)c.Client.RemoteEndPoint).Address))
                {
                    Interlocked.Decrement(ref clients); c.Close(); continue;
                }
                new Thread(delegate()
                {
                    try { Serve(c); }
                    catch (IOException) { } catch (SocketException) { } catch (ObjectDisposedException) { }
                    finally { c.Close(); Interlocked.Decrement(ref clients); }
                }) { IsBackground = true }.Start();
            }
        }

        void Serve(TcpClient c)
        {
            c.SendTimeout = Deadline;
            var s = c.GetStream();
            var data = new byte[MaxRequest];
            int n = 0, start = Environment.TickCount;
            string text = "";
            while (!text.EndsWith("\r\n\r\n", StringComparison.Ordinal)) // our page never sends a body
            {
                int left = Deadline - (Environment.TickCount - start);
                if (left <= 0 || n == data.Length) return;
                c.ReceiveTimeout = left;
                int got = s.Read(data, n, data.Length - n);
                if (got == 0) return;
                n += got;
                text = Encoding.ASCII.GetString(data, 0, n);
            }
            string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None), first = lines[0].Split(' ');
            if (first.Length != 3) { Send(s, "400 Bad Request", "text/plain", ""); return; }
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++) { int colon = lines[i].IndexOf(':'); if (colon > 0) headers[lines[i].Substring(0, colon)] = lines[i].Substring(colon + 1).Trim(); }
            string v;
            // Another name for this address means that some web site is trying to reach us through the browser.
            if (!headers.TryGetValue("Host", out v) || v != host) { Send(s, "403 Forbidden", "text/plain", ""); return; }
            string path = first[1], query = "";
            int q = path.IndexOf('?');
            if (q >= 0) { query = path.Substring(q + 1); path = path.Substring(0, q); }
            if (first[0] == "GET" && path == "/") { Send(s, "200 OK", "text/html; charset=utf-8", page); return; }
            if (path != "/state" && path != "/do") { Send(s, "404 Not Found", "text/plain", ""); return; }
            if (!headers.TryGetValue("X-Key", out v) || !Same(v, key)) { Thread.Sleep(300); Send(s, "403 Forbidden", "text/plain", ""); return; }
            if (first[0] != (path == "/state" ? "GET" : "POST")) { Send(s, "405 Method Not Allowed", "text/plain", ""); return; }
            string name = "state", value = "";
            foreach (string part in query.Split('&'))
            {
                if (part.StartsWith("a=", StringComparison.Ordinal) && path == "/do") name = Uri.UnescapeDataString(part.Substring(2));
                if (part.StartsWith("v=", StringComparison.Ordinal)) value = Uri.UnescapeDataString(part.Substring(2));
            }
            string state = act(name, value);
            if (state == null) Send(s, "400 Bad Request", "text/plain", ""); else Send(s, "200 OK", "application/json; charset=utf-8", state);
        }

        static bool Same(string a, string b)
        {
            int diff = a.Length ^ b.Length;
            for (int i = 0; i < a.Length && i < b.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        static void Send(Stream s, string status, string type, string body)
        {
            byte[] b = Encoding.UTF8.GetBytes(body);
            byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length +
                "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer" +
                "\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data:\r\n\r\n");
            s.Write(head, 0, head.Length);
            s.Write(b, 0, b.Length);
            s.Flush();
        }

        public static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s ?? "") if (c < ' ' || c == '"' || c == '\\' || c == '<' || c > '~') b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c);
            return b.Append('"').ToString();
        }

        public void Dispose() { stopping = true; listener.Stop(); }
    }
}
