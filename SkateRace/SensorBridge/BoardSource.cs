using System;
using System.Collections.Generic;
using System.Threading;
#if WII
using WiimoteLib;
#endif

namespace SkateRace.Bridge
{
    /// <summary>
    /// Wii Balance Boards over Bluetooth (pair them in Windows first – see README).
    /// Board 1 -> slot A, board 2 -> slot B. Press B in the bridge window to swap, T to re-zero
    /// (tare) while nobody is standing on them.
    /// </summary>
    class BoardSource : IDisposable
    {
        readonly List<float[]> _tare = new List<float[]>();
        bool _swap;
        public string Status { get; private set; } = "off";

#if WII
        readonly List<Wiimote> _boards = new List<Wiimote>();
        readonly HashSet<string> _connectedPaths = new HashSet<string>();

        public void Start() => Scan(true);

        /// <summary>Look for boards that were asleep earlier. Returns how many new ones connected.</summary>
        public int Rescan() => Scan(false);

        int Scan(bool verbose)
        {
            int before = _boards.Count;
            var wc = new WiimoteCollection();
            try { wc.FindAllWiimotes(); }
            catch (WiimoteNotFoundException)
            {
                if (_boards.Count == 0) Status = "no Wii boards found – press the board's front power button to wake it";
                return 0;
            }
            catch (Exception e) { Status = "Wii error: " + e.Message; return 0; }

            foreach (Wiimote wm in wc)
            {
                if (_connectedPaths.Contains(wm.HIDDevicePath)) continue;
                try
                {
                    wm.WiimoteExtensionChanged += (s, a) =>
                    {
                        if (a.Inserted) ((Wiimote)s).SetReportType(InputReport.IRExtensionAccel, true);
                    };
                    wm.Connect();
                    wm.SetReportType(InputReport.IRExtensionAccel, true);
                    Thread.Sleep(400);
                    if (wm.WiimoteState.ExtensionType != ExtensionType.BalanceBoard)
                    {
                        Console.WriteLine("  (found a Wii device that is not a Balance Board – ignoring it)");
                        wm.Disconnect();
                        continue;
                    }
                    int n = _boards.Count;
                    wm.SetLEDs(n == 0, n == 1, n == 2, n == 3);
                    _boards.Add(wm);
                    _tare.Add(new float[4]);
                    _connectedPaths.Add(wm.HIDDevicePath);
                    Console.WriteLine($"  Wii Balance Board {n + 1} connected (slot {(n == 0 ? "A" : "B")}). Step off and press T to zero it.");
                }
                catch (Exception e)
                {
                    try { wm.Disconnect(); } catch { }
                    if (verbose) Console.WriteLine("  a paired board is asleep (" + e.Message.Split('.')[0] + ") – press its front power button; I'll keep looking.");
                }
            }
            Status = _boards.Count > 0 ? _boards.Count + " board(s) connected"
                                       : "no board awake – press the board's front power button";
            return _boards.Count - before;
        }

        public int Count => _boards.Count;

        BoardReading Read(int i)
        {
            var kg = _boards[i].WiimoteState.BalanceBoardState.SensorValuesKg;
            var t = _tare[i];
            return new BoardReading
            {
                TopLeft = Math.Max(0f, kg.TopLeft - t[0]),
                TopRight = Math.Max(0f, kg.TopRight - t[1]),
                BottomLeft = Math.Max(0f, kg.BottomLeft - t[2]),
                BottomRight = Math.Max(0f, kg.BottomRight - t[3]),
            };
        }

        public void Tare()
        {
            for (int i = 0; i < _boards.Count; i++)
            {
                var kg = _boards[i].WiimoteState.BalanceBoardState.SensorValuesKg;
                _tare[i] = new[] { kg.TopLeft, kg.TopRight, kg.BottomLeft, kg.BottomRight };
            }
        }

        public void Dispose()
        {
            foreach (var b in _boards) { try { b.SetLEDs(false, false, false, false); b.Disconnect(); } catch { } }
        }
#else
        public void Start() { Status = "Wii support not built in (build without -p:WithWii=false)"; }
        public int Rescan() => 0;
        public int Count => _fake.Count;
        BoardReading Read(int i) => _fake[i];
        public void Tare() { }
        public void Dispose() { }
#endif

        // fake boards for --fake mode
        readonly List<BoardReading> _fake = new List<BoardReading>();
        public void InjectFake(List<BoardReading> boards)
        {
            _fake.Clear(); _fake.AddRange(boards);
        }

        public void Swap() => _swap = !_swap;

        public BoardReading ForSlot(int slot)
        {
            int idx = _swap ? 1 - slot : slot;
            if (_fakeMode) return idx < _fake.Count ? _fake[idx] : null;
            if (idx < 0 || idx >= Count) return null;
            try { return Read(idx); } catch { return null; }
        }

        bool _fakeMode;
        public void UseFake() => _fakeMode = true;
    }
}
