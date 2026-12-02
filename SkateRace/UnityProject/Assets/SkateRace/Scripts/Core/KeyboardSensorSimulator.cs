using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Fake Wii board + Kinect for testing at a desk with no hardware.
    ///   A / D (hold)  lean left / right  -> lane change
    ///   Q Q (quick)   double-tap left foot -> stored speed boost
    ///   Space         hop (board goes weightless briefly) -> jump
    ///   X             step off / back on the board -> brake
    ///   T T (quick)   tap left hip with left hand -> power-up wheel (Kinect path)
    ///   U (hold)      both hands up (Kinect path) -> jump
    /// The simulated head (crouch / dodge) lives in SimulatedRig.
    /// </summary>
    public class KeyboardSensorSimulator : SensorSource
    {
        public float bodyWeightKg = 60f;
        public bool simulateKinect = true;

        readonly SensorFrame _frame = new SensorFrame();
        float _hopUntil = -1f;
        float _footTapUntil = -1f;
        float _hipTapUntil = -1f;
        bool _offBoard;
        uint _seq;

        public override SensorFrame Current => _frame;
        public override bool Connected => true;
        public override string StatusText => "Keyboard simulator: A/D lean, QQ boost, Space hop, X off-board, TT hip tap, U hands up";

        void Update()
        {
            if (KeyInput.Down(KeyCode.Space)) _hopUntil = Time.time + 0.35f;
            if (KeyInput.Down(KeyCode.Q)) _footTapUntil = Time.time + 0.12f;
            if (KeyInput.Down(KeyCode.T)) _hipTapUntil = Time.time + 0.12f;
            if (KeyInput.Down(KeyCode.X)) _offBoard = !_offBoard;

            float lean = 0f;
            if (KeyInput.Held(KeyCode.A)) lean -= 0.45f;
            if (KeyInput.Held(KeyCode.D)) lean += 0.45f;
            if (Time.time < _footTapUntil) lean -= 0.5f;

            float w = bodyWeightKg;
            if (_offBoard || Time.time < _hopUntil) w = 0f;

            // split weight: lean moves weight between left and right halves
            float right = Mathf.Clamp01(0.5f + lean * 0.5f);
            float left = 1f - right;
            _frame.Slot = BridgeSlot;
            _frame.Sequence = ++_seq;
            _frame.BridgeTime = Time.time;
            _frame.ReceivedAt = Time.time;
            _frame.HasBoard = true;
            _frame.TopLeftKg = _frame.BottomLeftKg = w * left * 0.5f;
            _frame.TopRightKg = _frame.BottomRightKg = w * right * 0.5f;

            _frame.HasBody = simulateKinect && !_offBoard;
            if (_frame.HasBody) FillBody(Time.time < _hipTapUntil, KeyInput.Held(KeyCode.U));
        }

        void FillBody(bool hipTap, bool handsUp)
        {
            // A rough standing skeleton 2.5 m in front of a Kinect (camera space, Unity-handed).
            void J(KJ j, float x, float y) { _frame.Joints[(int)j] = new Vector3(x, y, 2.5f); _frame.JointStates[(int)j] = 2; }
            J(KJ.SpineBase, 0, 0.95f); J(KJ.SpineMid, 0, 1.2f); J(KJ.SpineShoulder, 0, 1.42f);
            J(KJ.Neck, 0, 1.5f); J(KJ.Head, 0, 1.62f);
            J(KJ.HipLeft, -0.12f, 0.92f); J(KJ.HipRight, 0.12f, 0.92f);
            J(KJ.ShoulderLeft, -0.2f, 1.42f); J(KJ.ShoulderRight, 0.2f, 1.42f);
            J(KJ.ElbowLeft, -0.28f, handsUp ? 1.65f : 1.15f); J(KJ.ElbowRight, 0.28f, handsUp ? 1.65f : 1.15f);
            float lhY = handsUp ? 1.95f : 0.95f, rhY = handsUp ? 1.95f : 0.95f;
            float lhX = hipTap ? -0.14f : -0.32f;
            J(KJ.WristLeft, lhX, lhY + 0.03f); J(KJ.HandLeft, lhX, lhY); J(KJ.HandTipLeft, lhX, lhY - 0.06f); J(KJ.ThumbLeft, lhX + 0.03f, lhY);
            J(KJ.WristRight, 0.32f, rhY + 0.03f); J(KJ.HandRight, 0.32f, rhY); J(KJ.HandTipRight, 0.32f, rhY - 0.06f); J(KJ.ThumbRight, 0.29f, rhY);
            J(KJ.KneeLeft, -0.12f, 0.5f); J(KJ.KneeRight, 0.12f, 0.5f);
            J(KJ.AnkleLeft, -0.12f, 0.1f); J(KJ.AnkleRight, 0.12f, 0.1f);
            J(KJ.FootLeft, -0.12f, 0.05f); J(KJ.FootRight, 0.12f, 0.05f);
            _frame.HandLeftState = (byte)KinectHandState.Open;
            _frame.HandRightState = (byte)KinectHandState.Open;
        }
    }
}
