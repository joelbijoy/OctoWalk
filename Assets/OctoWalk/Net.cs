// Networking and game rules. Plain C# with no Unity code, so it can be tested on its own.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace OctoWalk
{
    public static class Rules
    {
        public const int Port = 7777, Coins = 8, TeamGoal = 2000, MaxPlayers = 8;
        public const float Width = 1400, Height = 900, Speed = 320, StepLength = 20, PickupRange = 48;
        public const int TickMs = 50, TimeoutMs = 5000, CoinPoints = 10, GoalBonus = 100;

        public static string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        public static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        // The address other computers on the same network type to join.
        public static string LocalAddress()
        {
            try
            {
                // Picks the network card in use. No data is sent.
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Connect("10.255.255.255", 1);
                    return ((IPEndPoint)socket.LocalEndPoint).Address.ToString();
                }
            }
            catch (SocketException) { return "not found"; }
        }

        // Names travel inside our text messages, so separators are not allowed.
        public static string CleanName(string n)
        {
            var clean = new string((n ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Trim();
            return clean.Length > 12 ? clean.Substring(0, 12) : clean;
        }
    }

    public class PlayerState
    {
        public string Name;
        public int Color, Steps, Points;
        public float X, Y;
        public bool Online;
    }

    public class WorldState
    {
        public int TeamSteps;
        public readonly List<float[]> Coins = new List<float[]>();
        public readonly List<PlayerState> Players = new List<PlayerState>();

        // Format: S|teamSteps|x,y;x,y|name,color,x,y,steps,points,online;...
        public static WorldState Parse(string line)
        {
            var part = line.Split('|');
            var w = new WorldState { TeamSteps = int.Parse(part[1]) };
            foreach (var c in part[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = c.Split(',');
                w.Coins.Add(new[] { Rules.P(f[0]), Rules.P(f[1]) });
            }
            foreach (var p in part[3].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = p.Split(',');
                w.Players.Add(new PlayerState
                {
                    Name = f[0], Color = int.Parse(f[1]), X = Rules.P(f[2]), Y = Rules.P(f[3]),
                    Steps = int.Parse(f[4]), Points = int.Parse(f[5]), Online = f[6] == "1"
                });
            }
            return w;
        }
    }

    // One TCP connection that sends and receives text lines without blocking the game.
    public class Link
    {
        readonly TcpClient tcp;
        readonly StreamWriter writer;
        readonly BlockingCollection<string> outbox = new BlockingCollection<string>(200);
        public readonly ConcurrentQueue<string> Inbox = new ConcurrentQueue<string>();
        public volatile bool Closed;
        long lastReceived = DateTime.UtcNow.Ticks;

        public double SilentMs => (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastReceived)) / (double)TimeSpan.TicksPerMillisecond;

        public Link(TcpClient client)
        {
            tcp = client;
            tcp.NoDelay = true;
            tcp.SendTimeout = Rules.TimeoutMs;
            var stream = tcp.GetStream();
            var utf8 = new UTF8Encoding(false);
            writer = new StreamWriter(stream, utf8) { NewLine = "\n" };
            var reader = new StreamReader(stream, utf8);

            Start(() =>
            {
                string line;
                while (!Closed && (line = reader.ReadLine()) != null)
                {
                    Interlocked.Exchange(ref lastReceived, DateTime.UtcNow.Ticks);
                    Inbox.Enqueue(line);
                }
            });
            Start(() =>
            {
                foreach (var line in outbox.GetConsumingEnumerable())
                {
                    writer.WriteLine(line);
                    writer.Flush();
                }
                tcp.Close();
            });
        }

        void Start(Action work)
        {
            new Thread(() =>
            {
                try { work(); } catch (Exception) { /* a broken connection ends the thread */ }
                Close();
            }) { IsBackground = true }.Start();
        }

        public void Send(string line)
        {
            if (Closed) return;
            try { if (!outbox.TryAdd(line)) Close(); }
            catch (InvalidOperationException) { }
        }

        public void Close()
        {
            if (Closed) return;
            Closed = true;
            outbox.CompleteAdding();
            // Give queued messages a moment to leave, then free the socket.
            new Timer(_ => tcp.Close(), null, 200, Timeout.Infinite);
        }
    }

    // The server owns all shared state. Clients only send what keys they are pressing.
    public class Server
    {
        class Session
        {
            public Link Link;
            public string Name;
            public float Dx, Dy;
            public bool Watching; // left the game, still sees the leaderboard
        }

        TcpListener listener;
        Thread loop;
        volatile bool running;
        readonly ConcurrentQueue<TcpClient> arrivals = new ConcurrentQueue<TcpClient>();
        readonly List<Session> sessions = new List<Session>();
        readonly Dictionary<string, PlayerState> players = new Dictionary<string, PlayerState>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, float> walked = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        readonly List<float[]> coins = new List<float[]>();
        readonly Random random = new Random();
        int teamSteps;
        bool goalPaid;

        public void Start(int port = Rules.Port)
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            running = true;
            for (int i = 0; i < Rules.Coins; i++) coins.Add(NewCoin());

            new Thread(() =>
            {
                try { while (running) arrivals.Enqueue(listener.AcceptTcpClient()); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true }.Start();

            loop = new Thread(Run) { IsBackground = true };
            loop.Start();
        }

        public void Stop()
        {
            if (!running) return;
            running = false;
            listener.Stop();
            loop.Join(500);
            foreach (var s in sessions) s.Link.Close();
        }

        float[] NewCoin() => new[] { random.Next(60, (int)Rules.Width - 60), (float)random.Next(60, (int)Rules.Height - 60) };

        void Run()
        {
            var last = DateTime.UtcNow;
            while (running)
            {
                Thread.Sleep(Rules.TickMs);
                var now = DateTime.UtcNow;
                float dt = Math.Min((float)(now - last).TotalSeconds, .2f);
                last = now;

                while (arrivals.TryDequeue(out var client)) sessions.Add(new Session { Link = new Link(client) });
                foreach (var s in sessions.ToList()) Read(s);
                Drop();
                foreach (var s in sessions) Move(s, dt);

                var snapshot = Snapshot();
                foreach (var s in sessions) if (s.Name != null || s.Watching) s.Link.Send(snapshot);
            }
        }

        void Read(Session s)
        {
            while (s.Link.Inbox.TryDequeue(out var line))
            {
                var part = line.Split('|');
                try
                {
                    if (part[0] == "J") Join(s, Rules.CleanName(part[1]));
                    else if (part[0] == "V") s.Watching = true;
                    else if (s.Name == null) continue;
                    else if (part[0] == "L")
                    {
                        players[s.Name].Online = false;
                        s.Name = null;
                        s.Watching = true;
                    }
                    else if (part[0] == "I")
                    {
                        s.Dx = Math.Max(-1, Math.Min(1, Rules.P(part[1])));
                        s.Dy = Math.Max(-1, Math.Min(1, Rules.P(part[2])));
                    }
                    else if (part[0] == "S") AddSteps(players[s.Name], 10); // simulated steps
                }
                catch (Exception) { s.Link.Close(); } // bad message
            }
        }

        void Join(Session s, string name)
        {
            if (s.Name != null) return;
            string error = null;
            if (name.Length == 0) error = "Enter a name using letters or numbers";
            else if (players.TryGetValue(name, out var existing) && existing.Online) error = "The name '" + name + "' is already online";
            else if (players.Values.Count(p => p.Online) >= Rules.MaxPlayers) error = "The session is full (" + Rules.MaxPlayers + " players)";

            if (error != null)
            {
                s.Link.Send("E|" + error);
                s.Link.Close();
                return;
            }
            // A returning name gets its old position, steps and points back.
            if (!players.TryGetValue(name, out var player))
            {
                player = new PlayerState { Name = name, Color = players.Count % Rules.MaxPlayers, X = 200 + players.Count % 8 * 140, Y = Rules.Height / 2 };
                players[name] = player;
                walked[name] = 0;
            }
            player.Online = true;
            s.Name = player.Name;
            s.Watching = false;
        }

        void Drop()
        {
            for (int i = sessions.Count - 1; i >= 0; i--)
            {
                var s = sessions[i];
                if (!s.Link.Closed && s.Link.SilentMs < Rules.TimeoutMs) continue;
                s.Link.Close();
                if (s.Name != null) players[s.Name].Online = false;
                sessions.RemoveAt(i);
            }
        }

        void Move(Session s, float dt)
        {
            if (s.Name == null || (s.Dx == 0 && s.Dy == 0)) return;
            var p = players[s.Name];
            float length = (float)Math.Sqrt(s.Dx * s.Dx + s.Dy * s.Dy);
            float x = Math.Max(30, Math.Min(Rules.Width - 30, p.X + s.Dx / length * Rules.Speed * dt));
            float y = Math.Max(30, Math.Min(Rules.Height - 30, p.Y + s.Dy / length * Rules.Speed * dt));
            walked[s.Name] += (float)Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));
            p.X = x;
            p.Y = y;

            int steps = (int)(walked[s.Name] / Rules.StepLength);
            if (steps > 0)
            {
                walked[s.Name] -= steps * Rules.StepLength;
                AddSteps(p, steps);
            }
            for (int i = 0; i < coins.Count; i++)
            {
                float cx = coins[i][0] - x, cy = coins[i][1] - y;
                if (cx * cx + cy * cy > Rules.PickupRange * Rules.PickupRange) continue;
                p.Points += Rules.CoinPoints;
                coins[i] = NewCoin();
            }
        }

        void AddSteps(PlayerState p, int count)
        {
            p.Steps += count;
            teamSteps += count;
            if (goalPaid || teamSteps < Rules.TeamGoal) return;
            goalPaid = true;
            foreach (var each in players.Values) if (each.Online) each.Points += Rules.GoalBonus;
        }

        string Snapshot()
        {
            var c = string.Join(";", coins.Select(v => Rules.F(v[0]) + "," + Rules.F(v[1])).ToArray());
            var p = string.Join(";", players.Values.Select(v => string.Join(",", new[] {
                v.Name, v.Color.ToString(), Rules.F(v.X), Rules.F(v.Y), v.Steps.ToString(), v.Points.ToString(), v.Online ? "1" : "0" })).ToArray());
            return "S|" + teamSteps + "|" + c + "|" + p;
        }
    }

    // Connects to a server and reconnects by itself if the connection drops.
    public class Client
    {
        Link link;
        volatile TcpClient pending;
        volatile bool connecting;
        DateTime retryAt;
        string host, name;
        int port;
        public WorldState World { get; private set; }
        public bool Connected => link != null && !link.Closed && World != null;
        public bool Active { get; private set; }
        public bool Watching { get; private set; }

        // Stop playing but keep receiving live updates.
        public void Watch()
        {
            Watching = true;
            link?.Send("L");
        }

        public void Rejoin()
        {
            Watching = false;
            link?.Send("J|" + name);
        }
        public string Error { get; private set; } = "";

        public void Join(string hostAddress, string playerName, int hostPort = Rules.Port)
        {
            Leave();
            host = hostAddress.Trim();
            name = Rules.CleanName(playerName);
            port = hostPort;
            Error = "";
            Watching = false;
            Active = true;
            retryAt = DateTime.UtcNow;
        }

        public void Leave()
        {
            Active = false;
            link?.Close();
            link = null;
            World = null;
        }

        public void SendInput(float dx, float dy) => link?.Send("I|" + Rules.F(dx) + "|" + Rules.F(dy));
        public void SendSimulatedSteps() => link?.Send("S");

        // Call this every frame.
        public void Update()
        {
            var ready = pending;
            if (ready != null)
            {
                pending = null;
                connecting = false;
                if (Active && link == null)
                {
                    link = new Link(ready);
                    link.Send(Watching ? "V" : "J|" + name);
                }
                else ready.Close();
            }
            if (!Active) return;

            if (link != null)
            {
                while (link.Inbox.TryDequeue(out var line))
                {
                    if (line.StartsWith("S|")) { World = WorldState.Parse(line); Error = ""; }
                    else if (line.StartsWith("E|"))
                    {
                        var message = line.Substring(2);
                        // After a silent drop the server may still think we are online: keep retrying.
                        if (World == null) { Leave(); Error = message; return; }
                        Error = message;
                    }
                }
                if (link.Closed || link.SilentMs > Rules.TimeoutMs)
                {
                    link.Close();
                    link = null;
                    retryAt = DateTime.UtcNow.AddSeconds(2);
                }
            }
            else if (!connecting && DateTime.UtcNow >= retryAt) Connect();
        }

        void Connect()
        {
            connecting = true;
            var tcp = new TcpClient();
            new Thread(() =>
            {
                try { tcp.Connect(host, port); pending = tcp; }
                catch (Exception e)
                {
                    tcp.Close();
                    Error = "Cannot reach " + host + ":" + port + " (" + e.Message + ")";
                    retryAt = DateTime.UtcNow.AddSeconds(2);
                    connecting = false;
                }
            }) { IsBackground = true }.Start();
        }
    }
}
