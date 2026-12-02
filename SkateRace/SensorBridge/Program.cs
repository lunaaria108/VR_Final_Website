using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace SkateRace.Bridge
{
    /// <summary>
    /// SensorBridge – run this on the PC the Kinect and Wii boards are plugged into.
    /// Each Quest finds it automatically (UDP broadcast on port 47800) and receives ~60
    /// frames/second with its own board + body data.
    ///
    ///   SensorBridge.exe              two players (slots A and B)
    ///   SensorBridge.exe --single     one player (slot A only)
    ///   SensorBridge.exe --fake       no hardware: send moving test data (checks the Wi-Fi link)
    ///   (If your Wi-Fi blocks broadcasts, type this PC's IP into BridgeClient > Bridge Address Override in Unity.)
    ///
    /// Keys: S swap Kinect players, B swap boards, T tare boards (step off first), Q quit.
    /// </summary>
    static class Program
    {
        class Slot
        {
            public IPEndPoint Quest;
            public DateTime LastHello = DateTime.MinValue;
            public bool Fixed;
            public uint Seq;
            public bool Alive => Quest != null && (Fixed || (DateTime.UtcNow - LastHello).TotalSeconds < 5);
        }

        static readonly Slot[] Slots = { new Slot(), new Slot() };
        static UdpClient _udp;
        static volatile bool _running = true;

        static int Main(string[] args)
        {
            bool fake = args.Contains("--fake");
            bool single = args.Contains("--single");
            int rate = 60;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--rate") int.TryParse(args[i + 1], out rate);
            }
            if (args.Contains("--help") || args.Contains("-h")) { PrintHelp(); return 0; }
            if (args.Contains("--pair")) return Pairing.Run();

            Console.WriteLine("SkateRace SensorBridge");
            Console.WriteLine("  This PC's addresses: " + string.Join(", ", LocalIPv4()));
            Console.WriteLine($"  Listening for headsets on UDP {Protocol.BridgePort}. Mode: {(single ? "1 player" : "2 players")}{(fake ? ", FAKE DATA" : "")}");
            Console.WriteLine("  Keys: S swap Kinect players | B swap boards | T tare boards (nobody on them) | Q quit");
            Console.WriteLine();

            try
            {
                _udp = new UdpClient(new IPEndPoint(IPAddress.Any, Protocol.BridgePort));
            }
            catch (SocketException e)
            {
                Console.WriteLine($"Cannot open UDP port {Protocol.BridgePort}: {e.Message}. Is another SensorBridge running?");
                return 1;
            }
            var rx = new Thread(ReceiveLoop) { IsBackground = true };
            rx.Start();

            var kinect = new KinectSource { Players = single ? 1 : 2 };
            var boards = new BoardSource();
            if (fake) { boards.UseFake(); }
            else
            {
                Console.WriteLine("Connecting Kinect…"); kinect.Start();
                Console.WriteLine("Searching for Wii Balance Boards…"); boards.Start();
                Console.WriteLine("  Kinect: " + kinect.Status);
                Console.WriteLine("  Boards: " + boards.Status);
                Console.WriteLine();
            }

            var clock = Stopwatch.StartNew();
            long nextStatus = 0, nextRescan = 5000;
            int periodMs = Math.Max(5, 1000 / Math.Max(1, rate));
            int slots = single ? 1 : 2;
            try
            {
                while (_running)
                {
                    float t = (float)clock.Elapsed.TotalSeconds;
                    if (fake) FeedFake(t, kinect, boards, slots);

                    for (int s = 0; s < slots; s++)
                    {
                        var slot = Slots[s];
                        if (!slot.Alive) continue;
                        IPAddress peer = null;
                        if (!single && Slots[1 - s].Alive) peer = Slots[1 - s].Quest.Address;
                        var frame = Protocol.BuildFrame(s, ++slot.Seq, t, boards.ForSlot(s), kinect.ForSlot(s), peer);
                        try { _udp.Send(frame, frame.Length, slot.Quest); }
                        catch (Exception e) { Console.WriteLine($"send to {slot.Quest} failed: {e.Message}"); }
                    }

                    if (clock.ElapsedMilliseconds >= nextStatus)
                    {
                        nextStatus = clock.ElapsedMilliseconds + 1000;
                        PrintStatus(kinect, boards, slots);
                    }

                    // boards fall asleep: keep looking for ones that were woken up
                    if (!fake && boards.Count < slots && clock.ElapsedMilliseconds >= nextRescan)
                    {
                        nextRescan = clock.ElapsedMilliseconds + 5000;
                        boards.Rescan();
                    }

                    while (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        var k = Console.ReadKey(true).Key;
                        if (k == ConsoleKey.Q) _running = false;
                        else if (k == ConsoleKey.S) { kinect.Swap(); Console.WriteLine("Swapped Kinect players A <-> B"); }
                        else if (k == ConsoleKey.B) { boards.Swap(); Console.WriteLine("Swapped boards A <-> B"); }
                        else if (k == ConsoleKey.T) { boards.Tare(); Console.WriteLine("Boards zeroed"); }
                    }
                    Thread.Sleep(periodMs);
                }
            }
            finally
            {
                _running = false;
                kinect.Dispose();
                boards.Dispose();
                _udp.Close();
            }
            return 0;
        }

        static void ReceiveLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _udp.Receive(ref any);
                    if (!Protocol.TryParseHello(data, out int slot)) continue;
                    var s = Slots[slot];
                    if (s.Fixed) continue;
                    bool changed = s.Quest == null || !s.Quest.Equals(any) || !s.Alive;
                    s.Quest = new IPEndPoint(any.Address, any.Port);
                    s.LastHello = DateTime.UtcNow;
                    if (changed) Console.WriteLine($"Headset for slot {(slot == 0 ? "A" : "B")} connected from {any}");
                }
                catch (SocketException) { if (!_running) return; }
                catch (ObjectDisposedException) { return; }
            }
        }

        static void PrintStatus(KinectSource kinect, BoardSource boards, int slots)
        {
            var parts = new List<string>();
            for (int s = 0; s < slots; s++)
            {
                var b = boards.ForSlot(s);
                var body = kinect.ForSlot(s);
                parts.Add($"{(s == 0 ? "A" : "B")}: quest {(Slots[s].Alive ? Slots[s].Quest.Address.ToString() : "-")}, " +
                          $"board {(b != null ? b.Total.ToString("0.0") + "kg" : "-")}, body {(body != null ? "yes" : "-")}");
            }
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {string.Join("  |  ", parts)}  ({kinect.Status})");
        }

        // ---- fake data: a person gently leaning left/right, hopping every 6 s ----
        static void FeedFake(float t, KinectSource kinect, BoardSource boards, int slots)
        {
            var bl = new List<BoardReading>();
            var bodies = new List<BodyReading>();
            for (int s = 0; s < slots; s++)
            {
                float lean = 0.35f * (float)Math.Sin(t * 0.8 + s);
                bool hop = (t % 6f) < 0.3f;
                float w = hop ? 0f : 60f;
                float r = 0.5f + lean * 0.5f;
                bl.Add(new BoardReading { TopLeft = w * (1 - r) / 2, BottomLeft = w * (1 - r) / 2, TopRight = w * r / 2, BottomRight = w * r / 2 });

                var body = new BodyReading { TrackingId = (ulong)(1000 + s), HandLeftState = 2, HandRightState = 2 };
                float x0 = s == 0 ? -0.6f : 0.6f;
                float[] y = { 0.95f, 1.2f, 1.5f, 1.62f, 1.42f, 1.15f, 0.98f, 0.95f, 1.42f, 1.15f, 0.98f, 0.95f, 0.92f, 0.5f, 0.1f, 0.05f, 0.92f, 0.5f, 0.1f, 0.05f, 1.42f, 0.9f, 0.95f, 0.9f, 0.95f };
                float[] dx = { 0, 0, 0, 0, -0.2f, -0.28f, -0.3f, -0.32f, 0.2f, 0.28f, 0.3f, 0.32f, -0.12f, -0.12f, -0.12f, -0.12f, 0.12f, 0.12f, 0.12f, 0.12f, 0, -0.32f, -0.29f, 0.32f, 0.29f };
                for (int j = 0; j < Protocol.JointCount; j++)
                {
                    // Kinect space: +X = sensor's left = player's right
                    body.X[j] = x0 + dx[j]; body.Y[j] = y[j]; body.Z[j] = 2.5f; body.State[j] = 2;
                }
                bodies.Add(body);
            }
            boards.InjectFake(bl);
            kinect.Inject(bodies);
        }

        static IEnumerable<string> LocalIPv4()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString());
        }

        static void PrintHelp()
        {
            Console.WriteLine("SensorBridge [--single] [--fake] [--rate 60]   |   SensorBridge --pair  (pair Wii Balance Boards)");
        }
    }
}
