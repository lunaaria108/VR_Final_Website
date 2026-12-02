using UnityEngine;

namespace SkateRace
{
    public enum HipSide { Left, Right, Either }

    /// <summary>
    /// Turns raw body data (headset + hands, Wii board, Kinect) into game actions.
    /// Every threshold is in the Inspector so you can tune it during the test.
    ///
    ///  Lane change   : hold a lean on the board (default 0.25 s)
    ///  Stored boost  : two quick left-foot taps on the board (each shorter than 0.22 s)
    ///  Jump          : real hop (board goes weightless + head rises) OR both hands above head
    ///  Off board     : board weightless longer than 0.8 s -> brake
    ///  Duck          : head lower than 82 % of standing height
    ///  Dodge         : sideways head offset from the board centre (metres)
    ///  Hip double tap: hand touches the (left) hip twice within 0.6 s -> power-up wheel
    /// </summary>
    public class GestureDetector : MonoBehaviour
    {
        public PlayerRig rig;
        public SensorSource sensors;
        public Transform skaterRoot;
        public Calibration calib = new Calibration();

        [Header("Lane change (board lean)")]
        [Tooltip("1.0 = how far you leaned during calibration")] public float laneThreshold = 0.6f;
        public float laneRelease = 0.35f;
        public float laneHoldTime = 0.25f;
        [Tooltip("Keep leaning to move another lane after this long")] public float laneRepeatTime = 0.6f;

        [Header("Stored boost (left-foot double tap)")]
        public float footTapThreshold = 0.6f;
        public float footTapMaxDuration = 0.22f;
        public float footDoubleTapWindow = 0.6f;

        [Header("Jump / off board")]
        [Tooltip("Board reading below this fraction of body weight counts as 'in the air'")] public float airborneFraction = 0.15f;
        public float takeoffConfirm = 0.05f;
        [Tooltip("Head must rise at least this fast (m/s) for a hop to count as a jump")] public float headRiseSpeed = 0.3f;
        [Tooltip("In the air longer than this = you stepped off the board")] public float maxJumpAirTime = 0.8f;
        public float handsUpMargin = 0.1f;

        [Header("Duck")]
        public float duckFraction = 0.82f;

        [Header("Hip double tap (power-up wheel)")]
        public HipSide hip = HipSide.Left;
        public float hipTapRadius = 0.15f;
        public float hipTapRearmRadius = 0.21f;
        public float hipDoubleTapWindow = 0.6f;

        // ---- results, valid for the current frame ----
        public int LaneChange { get; private set; }            // -1 left, +1 right, 0 none
        public bool JumpTriggered { get; private set; }
        public bool StoredBoostTriggered { get; private set; }
        public bool HipDoubleTapTriggered { get; private set; }
        public bool Ducking { get; private set; }
        public bool OffBoard { get; private set; }
        public bool Airborne { get; private set; }
        public float Dodge { get; private set; }
        public float HeadHeight { get; private set; }
        public float Lean { get; private set; }
        public float LeftFoot { get; private set; }
        public bool BoardConnected => sensors != null && sensors.Connected && sensors.Current.HasBoard;
        public bool BodyConnected => sensors != null && sensors.Connected && sensors.Current.HasBody;

        public float GrabStrength(int hand)
        {
            float g = rig != null ? rig.Grab(hand) : 0f;
            if ((rig == null || !rig.HandTracked(hand)) && BodyConnected)
            {
                var st = (KinectHandState)(hand == 0 ? sensors.Current.HandLeftState : sensors.Current.HandRightState);
                if (st == KinectHandState.Closed) g = 1f;
            }
            return g;
        }

        // internal state
        int _leanDir; float _leanTime; float _lastLaneFire; bool _laneFired;
        bool _footPressed; float _footPressStart; float _lastFootTap = -10f;
        float _airStart = -1f; bool _airEvaluated;
        float _lastHeadY; float _headVelMax;
        bool _armsWereUp;
        bool _hipArmed = true; float _lastHipTap = -10f;

        void Update()
        {
            LaneChange = 0; JumpTriggered = false; StoredBoostTriggered = false; HipDoubleTapTriggered = false;
            if (rig == null) return;
            float t = Time.time, dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var f = sensors != null ? sensors.Current : null;
            bool board = BoardConnected;
            bool body = BodyConnected;

            // ---- head ----
            Vector3 headLocal = rig.HeadLocal;
            HeadHeight = headLocal.y;
            float vel = (headLocal.y - _lastHeadY) / dt;
            _lastHeadY = headLocal.y;
            _headVelMax = Mathf.Max(vel, _headVelMax - dt * 4f); // remembers a recent upward burst for ~0.25 s
            Ducking = HeadHeight < calib.standingHeadHeight * duckFraction;
            Dodge = skaterRoot != null
                ? skaterRoot.InverseTransformPoint(rig.Head.position).x
                : headLocal.x - calib.headCenter.x;

            // ---- board: lean, left foot, airborne ----
            Vector2 cop = board ? f.CenterOfPressure : Vector2.zero;
            bool weightless = board && f.TotalKg < calib.bodyWeightKg * airborneFraction;
            Lean = board && !weightless ? calib.Lateral(cop) : 0f;
            LeftFoot = board && !weightless ? calib.LeftFoot(cop) : 0f;

            // Lane change with hysteresis and auto-repeat
            int dir = Lean > laneThreshold ? 1 : Lean < -laneThreshold ? -1 : 0;
            bool stillHeld = _leanDir != 0 && Mathf.Sign(Lean) == _leanDir && Mathf.Abs(Lean) > laneRelease;
            if (stillHeld) _leanTime += dt;
            else if (dir != 0) { _leanDir = dir; _leanTime = 0f; _laneFired = false; }
            else { _leanDir = 0; _leanTime = 0f; _laneFired = false; }
            if (_leanDir != 0 && !weightless)
            {
                if (!_laneFired && _leanTime >= laneHoldTime) { LaneChange = _leanDir; _laneFired = true; _lastLaneFire = t; }
                else if (_laneFired && t - _lastLaneFire >= laneRepeatTime) { LaneChange = _leanDir; _lastLaneFire = t; }
            }

            // Left-foot double tap (quick presses only, so a held lean never counts)
            bool pressed = LeftFoot > footTapThreshold;
            if (pressed && !_footPressed) _footPressStart = t;
            if (!pressed && _footPressed && t - _footPressStart <= footTapMaxDuration)
            {
                if (t - _lastFootTap <= footDoubleTapWindow) { StoredBoostTriggered = true; _lastFootTap = -10f; }
                else _lastFootTap = t;
            }
            _footPressed = pressed;

            // Airborne -> jump or off-board
            if (weightless) { if (_airStart < 0f) _airStart = t; }
            else { _airStart = -1f; _airEvaluated = false; }
            float air = _airStart < 0f ? 0f : t - _airStart;
            Airborne = weightless;
            if (weightless && !_airEvaluated && air >= takeoffConfirm)
            {
                _airEvaluated = true;
                if (_headVelMax > headRiseSpeed) JumpTriggered = true; // stepping off doesn't lift the head fast
            }
            OffBoard = weightless && air > maxJumpAirTime;

            // ---- hands up = jump ----
            bool armsUp = false;
            if (rig.HandTracked(0) && rig.HandTracked(1))
                armsUp = rig.HandLocal(0).y > headLocal.y + handsUpMargin && rig.HandLocal(1).y > headLocal.y + handsUpMargin;
            if (!armsUp && body)
            {
                float hy = f.Joint(KJ.Head).y;
                armsUp = f.Joint(KJ.HandLeft).y > hy + handsUpMargin && f.Joint(KJ.HandRight).y > hy + handsUpMargin;
            }
            if (armsUp && !_armsWereUp) JumpTriggered = true;
            _armsWereUp = armsUp;

            // ---- hip double tap ----
            float nearest = NearestHandToHip(headLocal, body ? f : null);
            if (_hipArmed && nearest < hipTapRadius)
            {
                _hipArmed = false;
                if (t - _lastHipTap <= hipDoubleTapWindow) { HipDoubleTapTriggered = true; _lastHipTap = -10f; }
                else _lastHipTap = t;
            }
            else if (!_hipArmed && nearest > hipTapRearmRadius) _hipArmed = true;
        }

        float NearestHandToHip(Vector3 headLocal, SensorFrame kinect)
        {
            float best = float.MaxValue;

            // Kinect is the most reliable: it actually sees your hip.
            if (kinect != null)
            {
                if (hip != HipSide.Right) best = Mathf.Min(best, KinectHip(kinect, KJ.HipLeft));
                if (hip != HipSide.Left) best = Mathf.Min(best, KinectHip(kinect, KJ.HipRight));
            }

            // Headset estimate: hip ~45 % of standing height below the head, 16 cm to the side of
            // the BODY (not the head – a sideways skater looks down the track over a shoulder).
            Vector3 fwd;
            if (calib.stance == Calibration.Stance.Forward)
            {
                fwd = rig.Head.forward; fwd.y = 0f;
            }
            else
            {
                var frame = skaterRoot != null ? skaterRoot : (rig.transform.parent != null ? rig.transform.parent : rig.transform);
                fwd = Quaternion.AngleAxis(Calibration.StanceYaw(calib.stance), Vector3.up) * frame.forward;
            }
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 hipCenter = rig.Head.position - Vector3.up * (calib.standingHeadHeight * 0.45f);
            for (int h = 0; h < 2; h++)
            {
                if (!rig.HandTracked(h)) continue;
                Vector3 hand = rig.Hand(h).position;
                if (hip != HipSide.Right) best = Mathf.Min(best, Vector3.Distance(hand, hipCenter - right * 0.16f));
                if (hip != HipSide.Left) best = Mathf.Min(best, Vector3.Distance(hand, hipCenter + right * 0.16f));
            }
            return best;
        }

        static float KinectHip(SensorFrame k, KJ hipJoint)
        {
            if (!k.JointTracked(hipJoint)) return float.MaxValue;
            var hp = k.Joint(hipJoint);
            float d = float.MaxValue;
            if (k.JointTracked(KJ.HandLeft)) d = Mathf.Min(d, Vector3.Distance(k.Joint(KJ.HandLeft), hp));
            if (k.JointTracked(KJ.HandRight)) d = Mathf.Min(d, Vector3.Distance(k.Joint(KJ.HandRight), hp));
            return d;
        }
    }
}
