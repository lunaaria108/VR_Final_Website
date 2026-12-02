using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace SkateRace
{
    /// <summary>Where the Wii board + Kinect data for the local player comes from.</summary>
    public abstract class SensorSource : MonoBehaviour
    {
        /// <summary>Latest frame (never null). Check <see cref="Connected"/> before trusting it.</summary>
        public abstract SensorFrame Current { get; }
        /// <summary>True when a frame arrived recently.</summary>
        public abstract bool Connected { get; }
        public abstract string StatusText { get; }

        /// <summary>Which bridge slot this headset uses (A = 0, B = 1). Saved on the device.</summary>
        public int BridgeSlot
        {
            get => PlayerPrefs.GetInt("skate.bridgeSlot", 0);
            set { PlayerPrefs.SetInt("skate.bridgeSlot", Mathf.Clamp(value, 0, 1)); PlayerPrefs.Save(); }
        }
    }

    /// <summary>
    /// Talks to the SensorBridge program on the PC over Wi-Fi.
    /// Broadcasts a HELLO every second (so you never type an IP), and the bridge answers
    /// with ~60 frames per second sent straight back to this headset.
    /// </summary>
    public class BridgeClient : SensorSource
    {
        [Tooltip("Optional: the PC's IP address. Leave empty to find it automatically by broadcast.")]
        public string bridgeAddressOverride = "";
        [Tooltip("Seconds without a frame before we call the bridge disconnected.")]
        public float timeout = 0.5f;

        readonly SensorFrame _current = new SensorFrame();
        readonly SensorFrame _incoming = new SensorFrame();
        readonly object _lock = new object();
        bool _hasNew;
        UdpClient _udp;
        Thread _thread;
        volatile bool _running;
        float _lastHello = -10f;
        float _lastFrameTime = -10f;
        string _bridgeEndpoint = "searching…";

        public override SensorFrame Current => _current;
        public override bool Connected => Time.time - _lastFrameTime < timeout;
        public override string StatusText => Connected
            ? $"Bridge {_bridgeEndpoint} slot {(BridgeSlot == 0 ? "A" : "B")} | board {(_current.HasBoard ? _current.TotalKg.ToString("0.0") + " kg" : "none")} | body {(_current.HasBody ? "tracked" : "none")}"
            : $"Bridge not connected (slot {(BridgeSlot == 0 ? "A" : "B")}) – is SensorBridge running on the PC, same Wi-Fi?";

        void OnEnable()
        {
            try
            {
                _udp = new UdpClient(0) { EnableBroadcast = true };
                _running = true;
                _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "SkateBridgeRx" };
                _thread.Start();
            }
            catch (Exception e)
            {
                Debug.LogError($"[BridgeClient] could not open UDP socket: {e.Message}");
            }
        }

        void OnDisable()
        {
            _running = false;
            try { _udp?.Close(); } catch { }
            _udp = null;
        }

        void ReceiveLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _udp.Receive(ref any);
                    lock (_lock)
                    {
                        if (SensorProtocol.TryParse(data, data.Length, _incoming))
                        {
                            _hasNew = true;
                            _bridgeEndpoint = any.Address.ToString();
                        }
                    }
                }
                catch (SocketException) { if (!_running) return; }
                catch (ObjectDisposedException) { return; }
                catch (Exception e) { Debug.LogWarning($"[BridgeClient] {e.Message}"); }
            }
        }

        void Update()
        {
            if (_udp == null) return;

            if (Time.time - _lastHello > 1f)
            {
                _lastHello = Time.time;
                try
                {
                    var hello = SensorProtocol.BuildHello(BridgeSlot);
                    var target = string.IsNullOrWhiteSpace(bridgeAddressOverride)
                        ? new IPEndPoint(IPAddress.Broadcast, SensorProtocol.BridgePort)
                        : new IPEndPoint(IPAddress.Parse(bridgeAddressOverride.Trim()), SensorProtocol.BridgePort);
                    _udp.Send(hello, hello.Length, target);
                }
                catch (Exception e) { Debug.LogWarning($"[BridgeClient] hello failed: {e.Message}"); }
            }

            lock (_lock)
            {
                if (_hasNew)
                {
                    _hasNew = false;
                    _incoming.ReceivedAt = Time.time;
                    _current.CopyFrom(_incoming);
                    _lastFrameTime = Time.time;
                }
            }
        }
    }
}
