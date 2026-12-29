using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace QuestChess
{
    /// <summary>
    /// Connects two copies of the game directly over the same Wi-Fi. One player hosts, the other finds them and joins.
    /// Messages are short lines of text. Moves and other things that matter are numbered and sent again after a dropped
    /// connection, so taking a headset off for a while loses nothing. No server or account is involved.
    /// </summary>
    public sealed class FriendLink
    {
        public enum Stage { Off, Hosting, Searching, Joining, Playing }

        public sealed class Host { public string Name, Address; public bool Busy, SameVersion; internal float Seen; }

        const string Version = "1";
        const float Silence = 6, ProbeTime = 1.2f, Greeting = 4;
        const int Probes = 96, LongestLine = 1024;
        /// <summary>Tests stay inside this computer, on their own port.</summary>
        public static bool Local;
        static int Port { get { return Local ? 47652 : 47651; } }

        public Stage Now { get; private set; }
        public bool Linked { get { return wire != null; } }
        public bool IsHost { get; private set; }
        /// <summary>Set when something went wrong that the player should read.</summary>
        public string Problem { get; private set; }
        public int World { get; private set; }
        public bool HostWhite { get; private set; }
        public string FriendName { get; private set; }
        public readonly List<Host> Hosts = new List<Host>();
        /// <summary>What the friend did, in order: moves, resigning, wanting another game, leaving.</summary>
        public readonly Queue<string> Events = new Queue<string>();
        /// <summary>Where the friend's head and hands are. Old ones are worthless, so these are never repeated.</summary>
        public Action<string> Live;

        readonly List<string> log = new List<string>();
        readonly List<Wire> guests = new List<Wire>();
        readonly List<Probe> probes = new List<Probe>();
        readonly Queue<string> toProbe = new Queue<string>();
        TcpListener door; UdpClient bell; Wire wire; Probe call;
        string session = "", hostAddress; int heardUpTo; float nextTry, nextShout;

        static float Clock { get { return Time.realtimeSinceStartup; } }

        // ---------------------------------------------------------------- what the player does
        public void HostGame(int world, bool white)
        {
            Close();
            World = world; HostWhite = white; IsHost = true;
            session = Guid.NewGuid().ToString("N").Substring(0, 12);
            try
            {
                door = new TcpListener(Local ? IPAddress.Loopback : IPAddress.Any, Port);
                door.Start(16);
            }
            catch (SocketException) { Close(); Problem = "Could not start hosting. Is another copy of the game open?"; return; }
            try { bell = new UdpClient(new IPEndPoint(Local ? IPAddress.Loopback : IPAddress.Any, Port)); } catch (SocketException) { bell = null; } // only a shortcut
            Now = Stage.Hosting;
        }

        public void Search()
        {
            Close();
            if (MyAddress() == null) { Problem = "This device is not connected to Wi-Fi."; return; }
            try { bell = new UdpClient(new IPEndPoint(Local ? IPAddress.Loopback : IPAddress.Any, 0)) { EnableBroadcast = true }; } catch (SocketException) { bell = null; }
            Now = Stage.Searching;
        }

        public void Join(Host h)
        {
            string address = h.Address;
            Close();
            hostAddress = address; Now = Stage.Joining; nextTry = Clock + 10;
            call = new Probe(address, Port, 5);
        }

        /// <summary>Tells the friend something that must arrive.</summary>
        public void Tell(string message)
        {
            if (Now != Stage.Playing) return;
            log.Add(message);
            if (wire != null) wire.Send("#" + log.Count + " " + message);
        }

        public void Show(string live) { if (wire != null) wire.Send("~" + live); }

        /// <summary>True as soon as the friend has said goodbye, even if earlier messages are still waiting.</summary>
        public bool FriendLeft { get { return Events.Contains("X"); } }

        public void Leave() { Tell("X"); Close(); }

        public void Close()
        {
            Now = Stage.Off; Problem = null; IsHost = false; session = ""; heardUpTo = 0; hostAddress = null; FriendName = "Your friend"; nextTry = nextShout = 0;
            foreach (Probe p in probes) p.Close();
            foreach (Wire g in guests) g.Close();
            probes.Clear(); guests.Clear(); toProbe.Clear(); Hosts.Clear(); log.Clear(); Events.Clear();
            if (call != null) call.Close(); call = null;
            if (wire != null) wire.Close(); wire = null;
            if (door != null) door.Stop(); door = null;
            if (bell != null) bell.Close(); bell = null;
        }

        /// <summary>For the tests: loses the connection the way a sleeping headset does.</summary>
        internal void Drop() { if (wire != null) wire.Close(); wire = null; }

        // ---------------------------------------------------------------- every frame
        public void Tick()
        {
            if (Now == Stage.Off) return;
            if (door != null) Answer();
            if (Now == Stage.Searching) Look();
            if (Now == Stage.Joining || (Now == Stage.Playing && !IsHost && wire == null)) Call();
            if (wire == null) return;
            string line;
            while (wire != null && wire.Read(out line)) Hear(line);
            if (wire != null && (wire.Dead || Clock - wire.Heard > Silence)) Drop();
        }

        void Hear(string line)
        {
            if (line.Length == 0) return;
            if (line[0] == '~') { if (Live != null) Live(line.Substring(1)); return; }
            int gap = line.IndexOf(' '), n;
            if (line[0] != '#' || gap < 2 || !int.TryParse(line.Substring(1, gap - 1), out n) || n != heardUpTo + 1) return; // heard before
            heardUpTo = n;
            Events.Enqueue(line.Substring(gap + 1));
        }

        void Connected(Wire w)
        {
            if (wire != null) wire.Close();
            wire = w; Now = Stage.Playing; nextTry = Clock + 0.5f;
            for (int i = 0; i < log.Count; i++) wire.Send("#" + (i + 1) + " " + log[i]);
        }

        // ---------------------------------------------------------------- the host's side
        void Answer()
        {
            try
            {
                while (door.Pending() && guests.Count < 32)
                {
                    var g = new Wire(door.AcceptTcpClient());
                    g.Send("HOST " + Version + " " + (Now == Stage.Playing ? "1" : "0") + " " + DeviceName);
                    guests.Add(g);
                }
            }
            catch (SocketException) { }
            catch (InvalidOperationException) { }
            Ring(null);
            for (int i = guests.Count - 1; i >= 0; i--)
            {
                Wire g = guests[i]; string line;
                bool got = g.Read(out line);
                if (!got && !g.Dead && Clock - g.Born < Greeting) continue;
                guests.RemoveAt(i);
                string[] a = got ? line.Split(new[] { ' ' }, 4) : new string[0];
                // Someone new may join while we wait, and the same friend may always come back.
                bool fresh = a.Length == 4 && a[2] == "-" && (Now == Stage.Hosting || (wire == null && heardUpTo == 0 && log.Count == 0));
                if (a.Length != 4 || a[0] != "JOIN" || a[1] != Version || !(fresh || (Now == Stage.Playing && a[2] == session))) { g.Close(); continue; }
                FriendName = Clean(a[3]);
                g.Send("GO " + session + " " + World + " " + (HostWhite ? "1" : "0"));
                Connected(g);
            }
        }

        /// <summary>Answers a searching player's shout (host), or listens for the answers (searcher).</summary>
        void Ring(Action<string> found)
        {
            if (bell == null) return;
            try
            {
                for (int i = 0; i < 16 && bell.Available > 0; i++)
                {
                    IPEndPoint from = null;
                    string s = Encoding.ASCII.GetString(bell.Receive(ref from));
                    if (found != null) { if (s == "QUESTCHESS HERE") found(from.Address.ToString()); }
                    else if (s == "QUESTCHESS WHO") { byte[] b = Encoding.ASCII.GetBytes("QUESTCHESS HERE"); bell.Send(b, b.Length, from); }
                }
            }
            catch (SocketException) { }
        }

        // ---------------------------------------------------------------- finding a host
        void Look()
        {
            if (Clock > nextShout && bell != null)
            {
                nextShout = Clock + 1;
                byte[] b = Encoding.ASCII.GetBytes("QUESTCHESS WHO");
                try { bell.Send(b, b.Length, new IPEndPoint(Local ? IPAddress.Loopback : IPAddress.Broadcast, Port)); } catch (SocketException) { }
            }
            Ring(Try);
            // Some routers swallow shouts, so also knock on every door of the home network, nearest first.
            if (toProbe.Count == 0 && probes.Count == 0 && Clock > nextTry)
            {
                nextTry = Clock + 2;
                IPAddress me = MyAddress();
                if (me != null)
                {
                    byte[] a = me.GetAddressBytes();
                    int block = a[2] & 0xfc;
                    for (int k = 0; k < (Local ? 1 : 4); k++)
                        for (int i = 1; i < 255; i++)
                        {
                            int c = k == 0 ? a[2] : block + (k <= (a[2] & 3) ? k - 1 : k);
                            if (Local || i != a[3] || c != a[2]) toProbe.Enqueue(a[0] + "." + a[1] + "." + c + "." + i);
                        }
                }
                foreach (Host h in Hosts) Try(h.Address);
            }
            while (toProbe.Count > 0 && probes.Count < Probes) probes.Add(new Probe(toProbe.Dequeue(), Port, ProbeTime));
            for (int i = probes.Count - 1; i >= 0; i--)
            {
                Probe p = probes[i]; string line;
                bool got = p.Read(out line);
                if (!got && !p.Failed) continue;
                if (got) Found(p.Address, line);
                p.Close(); probes.RemoveAt(i);
            }
            Hosts.RemoveAll(h => Clock - h.Seen > 25);
        }

        void Try(string address)
        {
            foreach (Probe p in probes) if (p.Address == address) return;
            probes.Add(new Probe(address, Port, ProbeTime));
        }

        void Found(string address, string line)
        {
            string[] a = line.Split(new[] { ' ' }, 4);
            if (a.Length != 4 || a[0] != "HOST") return;
            Host h = Hosts.Find(x => x.Address == address);
            if (h == null) { if (Hosts.Count >= 4) return; h = new Host { Address = address }; Hosts.Add(h); }
            h.SameVersion = a[1] == Version; h.Busy = a[2] == "1"; h.Name = Clean(a[3]); h.Seen = Clock;
        }

        // ---------------------------------------------------------------- joining, and coming back after a drop
        void Call()
        {
            if (call == null)
            {
                if (Clock < nextTry) return;
                nextTry = Clock + 1;
                call = new Probe(hostAddress, Port, 4);
            }
            string line;
            while (call != null && call.Read(out line))
            {
                string[] a = line.Split(new[] { ' ' }, 4);
                if (a.Length == 4 && a[0] == "HOST")
                {
                    FriendName = Clean(a[3]);
                    call.Send("JOIN " + Version + " " + (session == "" ? "-" : session) + " " + DeviceName);
                }
                else if (a.Length == 4 && a[0] == "GO")
                {
                    int w;
                    if (!int.TryParse(a[2], out w) || w < 0 || w >= WorldDef.All.Length || (session != "" && session != a[1])) { call.Close(); call = null; break; }
                    session = a[1]; World = w; HostWhite = a[3] == "1";
                    Wire ready = call.Release(); call = null;
                    Connected(ready);
                    return;
                }
            }
            if (call != null && call.Failed) { call.Close(); call = null; }
            if (call == null && Now == Stage.Joining) { Close(); Problem = "Could not join that game. Please try again."; }
        }

        // ---------------------------------------------------------------- helpers
        /// <summary>This device's address on the Wi-Fi. "Connecting" a UDP socket sends nothing; it only picks the route.</summary>
        static IPAddress MyAddress()
        {
            if (Local) return IPAddress.Loopback;
            foreach (string target in new[] { "192.168.255.254", "8.8.8.8" })
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.Connect(target, 9);
                        var a = ((IPEndPoint)s.LocalEndPoint).Address;
                        if (!IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any)) return a;
                    }
                }
                catch (SocketException) { }
            return null;
        }

        /// <summary>The kind of device, never its owner's name for it.</summary>
        static string DeviceName
        {
            get
            {
                if (Application.platform != RuntimePlatform.Android) return "PC";
                string gpu = SystemInfo.graphicsDeviceName;
                return gpu.Contains("740") ? "Quest 3" : gpu.Contains("650") ? "Quest 2" : "Quest";
            }
        }

        static string Clean(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s) if (b.Length < 20 && (char.IsLetterOrDigit(c) || c == ' ')) b.Append(c);
            return b.Length == 0 ? "Friend" : b.ToString();
        }

        /// <summary>An open connection that is read a line at a time without ever waiting.</summary>
        sealed class Wire
        {
            readonly TcpClient tcp; readonly byte[] chunk = new byte[4096]; readonly StringBuilder part = new StringBuilder(); readonly Queue<string> lines = new Queue<string>();
            public readonly float Born = Clock;
            public float Heard { get; private set; }
            public bool Dead { get; private set; }

            public Wire(TcpClient tcp) { this.tcp = tcp; tcp.NoDelay = true; tcp.SendTimeout = 500; Heard = Clock; }

            public bool Read(out string line)
            {
                try
                {
                    while (!Dead && tcp.Available > 0)
                    {
                        int n = tcp.GetStream().Read(chunk, 0, Mathf.Min(chunk.Length, tcp.Available));
                        Heard = Clock;
                        for (int i = 0; i < n; i++)
                        {
                            if (chunk[i] == '\n') { lines.Enqueue(part.ToString()); part.Length = 0; }
                            else if (part.Length < LongestLine) part.Append((char)chunk[i]);
                            else { Dead = true; break; }
                        }
                        if (lines.Count > 512) break;
                    }
                    if (!Dead && lines.Count == 0 && tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Available == 0) Dead = true; // closed at the far end
                }
                catch (Exception e) { if (!Broken(e)) throw; Dead = true; }
                line = lines.Count > 0 ? lines.Dequeue() : null;
                return line != null;
            }

            public void Send(string s)
            {
                if (Dead) return;
                try { byte[] b = Encoding.ASCII.GetBytes(s + "\n"); tcp.GetStream().Write(b, 0, b.Length); }
                catch (Exception e) { if (!Broken(e)) throw; Dead = true; }
            }

            public void Close() { Dead = true; tcp.Close(); }

            static bool Broken(Exception e) { return e is SocketException || e is System.IO.IOException || e is ObjectDisposedException || e is InvalidOperationException || e is NullReferenceException; }
        }

        /// <summary>An attempt to reach one address.</summary>
        sealed class Probe
        {
            public readonly string Address;
            readonly TcpClient tcp = new TcpClient(AddressFamily.InterNetwork); readonly Task task; readonly float until;
            Wire wire;

            public Probe(string address, int port, float patience)
            {
                Address = address; until = Clock + patience;
                task = tcp.ConnectAsync(IPAddress.Parse(address), port);
                task.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted); // most addresses do not answer
            }

            public bool Failed { get { return task.IsFaulted || task.IsCanceled || Clock > until || (wire != null && wire.Dead); } }

            public bool Read(out string line)
            {
                line = null;
                if (wire == null) { if (task.Status != TaskStatus.RanToCompletion) return false; wire = new Wire(tcp); }
                return wire.Read(out line);
            }

            public void Send(string s) { if (wire != null) wire.Send(s); }
            public Wire Release() { Wire w = wire; wire = null; return w; }
            public void Close() { if (wire != null) wire.Close(); else tcp.Close(); }
        }
    }
}
