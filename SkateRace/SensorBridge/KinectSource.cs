using System;
using System.Collections.Generic;
using System.Linq;
#if KINECT
using Microsoft.Kinect;
#endif

namespace SkateRace.Bridge
{
    /// <summary>
    /// Xbox One Kinect (v2). Tracks up to 6 people; we hand out the two players to slots A and B.
    /// When both are new, the player standing on the LEFT (as you face the Kinect) gets slot A.
    /// Press S in the bridge window to swap them if it guessed wrong.
    /// </summary>
    class KinectSource : IDisposable
    {
        readonly object _lock = new object();
        readonly Dictionary<ulong, int> _slotOf = new Dictionary<ulong, int>();
        List<BodyReading> _bodies = new List<BodyReading>();
        bool _swap;
        public int Players = 2;
        public string Status { get; private set; } = "off";

#if KINECT
        KinectSensor _sensor;
        BodyFrameReader _reader;
        Body[] _raw;

        public void Start()
        {
            try
            {
                _sensor = KinectSensor.GetDefault();
                if (_sensor == null) { Status = "no Kinect SDK sensor"; return; }
                _sensor.Open();
                _reader = _sensor.BodyFrameSource.OpenReader();
                _reader.FrameArrived += OnFrame;
                Status = "waiting for Kinect…";
            }
            catch (Exception e) { Status = "Kinect error: " + e.Message; }
        }

        void OnFrame(object sender, BodyFrameArrivedEventArgs e)
        {
            using (var frame = e.FrameReference.AcquireFrame())
            {
                if (frame == null) return;
                if (_raw == null) _raw = new Body[frame.BodyCount];
                frame.GetAndRefreshBodyData(_raw);
                var list = new List<BodyReading>();
                foreach (var b in _raw)
                {
                    if (b == null || !b.IsTracked) continue;
                    var r = new BodyReading { TrackingId = b.TrackingId };
                    for (int j = 0; j < Protocol.JointCount; j++)
                    {
                        var jt = b.Joints[(JointType)j];
                        r.X[j] = jt.Position.X; r.Y[j] = jt.Position.Y; r.Z[j] = jt.Position.Z;
                        r.State[j] = (byte)jt.TrackingState;
                    }
                    r.HandLeftState = (byte)b.HandLeftState;
                    r.HandRightState = (byte)b.HandRightState;
                    list.Add(r);
                }
                lock (_lock)
                {
                    _bodies = list;
                    Assign();
                }
            }
        }

        public bool SensorAvailable => _sensor != null && _sensor.IsAvailable;

        public void Dispose()
        {
            try { _reader?.Dispose(); _sensor?.Close(); } catch { }
        }
#else
        public void Start() { Status = "Kinect support not built in"; }
        public bool SensorAvailable => false;
        public void Dispose() { }
#endif

        /// <summary>Feed bodies from the fake source.</summary>
        public void Inject(List<BodyReading> bodies)
        {
            lock (_lock) { _bodies = bodies; Assign(); }
        }

        void Assign()
        {
            var ids = new HashSet<ulong>(_bodies.Select(b => b.TrackingId));
            foreach (var gone in _slotOf.Keys.Where(k => !ids.Contains(k)).ToList()) _slotOf.Remove(gone);

            var free = Enumerable.Range(0, Players).Where(s => !_slotOf.ContainsValue(s)).ToList();
            // Kinect +X is the sensor's left = the players' right when they face it.
            // So the player on the players' LEFT has the smallest X.
            var fresh = _bodies.Where(b => !_slotOf.ContainsKey(b.TrackingId)).OrderBy(b => b.SpineX).ToList();
            if (Players == 1 && fresh.Count > 1)
                fresh = fresh.OrderBy(b => Math.Abs(b.SpineX)).ToList(); // single player: the most centred person
            foreach (var b in fresh)
            {
                if (free.Count == 0) break;
                _slotOf[b.TrackingId] = free[0];
                free.RemoveAt(0);
            }
            Status = $"{_bodies.Count} body(ies) tracked";
        }

        public void Swap()
        {
            lock (_lock)
            {
                foreach (var k in _slotOf.Keys.ToList()) _slotOf[k] = _slotOf[k] == 0 ? 1 : 0;
                _swap = !_swap;
            }
        }

        public BodyReading ForSlot(int slot)
        {
            lock (_lock)
            {
                foreach (var b in _bodies)
                    if (_slotOf.TryGetValue(b.TrackingId, out int s) && s == slot) return b;
                return null;
            }
        }
    }
}
