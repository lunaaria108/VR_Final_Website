using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Desk-testing stand-in for the headset.
    ///   C (hold)  crouch / duck        J / L (hold)  lean head left / right (dodge)
    ///   U (hold)  raise both hands     G (hold)      close both hands (grab)
    ///   T         left hand taps left hip (press twice quickly for the power-up wheel)
    ///   Arrow keys move the right hand (to reach for pick-ups / wheel items)
    ///   1 solo | 2 LAN | 3 online | Tab bridge slot | K calibrate | Esc menu | Y yes | N no
    /// </summary>
    public class SimulatedRig : PlayerRig
    {
        public float standingHeight = 1.65f;

        Transform _origin, _head, _left, _right;
        float _crouch, _dodge, _hipTapUntil;
        Vector2 _rightReach;

        public override Transform Head => _head;
        public override Transform Origin => _origin;
        public override Transform Hand(int i) => i == 0 ? _left : _right;
        public override bool HandTracked(int i) => true;
        public override float Grab(int i) => KeyInput.Held(KeyCode.G) ? 1f : 0f;
        public override string ControlsHelp =>
            "Desk test: 1 solo, 2 LAN, 3 online, Tab slot, K calibrate, Esc menu | C duck, J/L dodge, U hands up, G grab, T hip tap, arrows move right hand";

        void Awake()
        {
            _origin = new GameObject("SimOrigin").transform;
            _origin.SetParent(transform, false);
            _head = new GameObject("SimHead").transform;
            _head.SetParent(_origin, false);
            var cam = _head.gameObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.tag = "MainCamera";
            _head.gameObject.AddComponent<AudioListener>();
            _left = new GameObject("SimLeftHand").transform;
            _left.SetParent(_origin, false);
            _right = new GameObject("SimRightHand").transform;
            _right.SetParent(_origin, false);
        }

        public override bool ActionDown(RigAction a)
        {
            switch (a)
            {
                case RigAction.Solo: return KeyInput.Down(KeyCode.Alpha1);
                case RigAction.Lan: return KeyInput.Down(KeyCode.Alpha2);
                case RigAction.Online: return KeyInput.Down(KeyCode.Alpha3);
                case RigAction.ToggleSlot: return KeyInput.Down(KeyCode.Tab);
                case RigAction.Calibrate: return KeyInput.Down(KeyCode.K);
                case RigAction.Menu: return KeyInput.Down(KeyCode.Escape);
                case RigAction.Confirm: return KeyInput.Down(KeyCode.Y);
                case RigAction.Cancel: return KeyInput.Down(KeyCode.N);
            }
            return false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _crouch = Mathf.MoveTowards(_crouch, KeyInput.Held(KeyCode.C) ? 0.55f : 0f, dt * 3f);
            float dodgeTarget = (KeyInput.Held(KeyCode.L) ? 0.35f : 0f) - (KeyInput.Held(KeyCode.J) ? 0.35f : 0f);
            _dodge = Mathf.MoveTowards(_dodge, dodgeTarget, dt * 2.5f);
            if (KeyInput.Down(KeyCode.T)) _hipTapUntil = Time.time + 0.12f;

            float hop = KeyInput.Held(KeyCode.Space) ? 0.12f : 0f; // head rises when you hop
            float headY = standingHeight - _crouch + hop;
            _head.localPosition = new Vector3(_dodge, headY, 0f);
            _head.localRotation = Quaternion.Euler(12f, 0f, 0f); // look slightly down the track

            bool up = KeyInput.Held(KeyCode.U);
            float shoulderY = headY - 0.25f;

            // left hand: hangs by the side, taps the left hip on T
            Vector3 hipL = new Vector3(_dodge * 0.3f - 0.16f, standingHeight * 0.55f - _crouch * 0.6f, 0f);
            Vector3 restL = new Vector3(_dodge - 0.3f, shoulderY - 0.35f, 0.25f);
            _left.localPosition = up ? new Vector3(_dodge - 0.2f, headY + 0.35f, 0.05f)
                                    : (Time.time < _hipTapUntil ? hipL : restL);

            // right hand: arrow keys reach around
            if (KeyInput.Held(KeyCode.LeftArrow)) _rightReach.x -= dt * 0.8f;
            if (KeyInput.Held(KeyCode.RightArrow)) _rightReach.x += dt * 0.8f;
            if (KeyInput.Held(KeyCode.UpArrow)) _rightReach.y += dt * 0.8f;
            if (KeyInput.Held(KeyCode.DownArrow)) _rightReach.y -= dt * 0.8f;
            _rightReach = Vector2.ClampMagnitude(_rightReach, 0.7f);
            _right.localPosition = up ? new Vector3(_dodge + 0.2f, headY + 0.35f, 0.05f)
                                     : new Vector3(_dodge + 0.3f + _rightReach.x, shoulderY - 0.35f + _rightReach.y, 0.3f);
            _left.localRotation = _right.localRotation = Quaternion.identity;
        }
    }
}
