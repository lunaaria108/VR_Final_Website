using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Quest headset rig (Meta XR Core SDK). Works with hand tracking AND controllers;
    /// the Quest switches automatically when you put the controllers down.
    ///
    /// Controller buttons (lobby): A = solo test, B = LAN race, right-stick click = online race,
    /// X = switch bridge slot, Y = calibrate, Menu (left) = leave-race menu.
    /// With hand tracking, the left-hand system pinch (palm up, pinch) also opens the menu.
    /// </summary>
    public class MetaXRRig : PlayerRig
    {
#if SKATE_META_XR
        public OVRCameraRig cameraRig;
        public OVRHand leftHand;
        public OVRHand rightHand;

        public override Transform Head => cameraRig.centerEyeAnchor;
        public override Transform Origin => cameraRig.trackingSpace;
        public override Transform Hand(int i) => i == 0 ? cameraRig.leftHandAnchor : cameraRig.rightHandAnchor;

        public override bool HandTracked(int i)
        {
            var h = i == 0 ? leftHand : rightHand;
            if (h != null && h.IsTracked) return true;
            var c = i == 0 ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
            return OVRInput.IsControllerConnected(c) && OVRInput.GetControllerPositionTracked(c);
        }

        public override float Grab(int i)
        {
            var h = i == 0 ? leftHand : rightHand;
            if (h != null && h.IsTracked)
            {
                // Folded fingers = grab. Pinch strength rises as each fingertip meets the thumb,
                // which also happens when you close your hand into a fist around an object.
                float a = h.GetFingerPinchStrength(OVRHand.HandFinger.Index);
                float b = h.GetFingerPinchStrength(OVRHand.HandFinger.Middle);
                float c = h.GetFingerPinchStrength(OVRHand.HandFinger.Ring);
                return Mathf.Max(a, Mathf.Max(b, c));
            }
            var ctrl = i == 0 ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
            return Mathf.Max(OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, ctrl),
                             OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, ctrl));
        }

        public override bool ActionDown(RigAction a)
        {
            switch (a)
            {
                case RigAction.Solo: return OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch);
                case RigAction.Lan: return OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch);
                case RigAction.Online: return OVRInput.GetDown(OVRInput.Button.PrimaryThumbstick, OVRInput.Controller.RTouch);
                case RigAction.ToggleSlot: return OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.LTouch);
                case RigAction.Calibrate: return OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.LTouch);
                case RigAction.Menu: return OVRInput.GetDown(OVRInput.Button.Start);
                case RigAction.Confirm: return OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch)
                                            || PinchDown(1);
                case RigAction.Cancel: return OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch)
                                           || PinchDown(0);
            }
            return false;
        }

        // Hands-only confirm/cancel in the menu: right index pinch = yes, left index pinch = no.
        readonly bool[] _wasPinching = new bool[2];
        readonly bool[] _pinchDown = new bool[2];
        int _pinchFrame = -1;
        bool PinchDown(int i)
        {
            if (_pinchFrame != Time.frameCount)
            {
                _pinchFrame = Time.frameCount;
                for (int k = 0; k < 2; k++)
                {
                    var h = k == 0 ? leftHand : rightHand;
                    bool p = h != null && h.IsTracked && h.GetFingerIsPinching(OVRHand.HandFinger.Index);
                    _pinchDown[k] = p && !_wasPinching[k];
                    _wasPinching[k] = p;
                }
            }
            return _pinchDown[i];
        }

        public override string ControlsHelp =>
            "Controllers: A solo test, B LAN race, right-stick click online race, X bridge slot, Y calibrate, Menu = leave race";

        void Awake()
        {
            if (cameraRig == null) cameraRig = GetComponentInChildren<OVRCameraRig>(true);
        }
#else
        // Meta XR SDK not installed: this component does nothing. Use SimulatedRig.
        public override Transform Head => transform;
        public override Transform Origin => transform;
        public override Transform Hand(int i) => transform;
        public override bool HandTracked(int i) => false;
        public override float Grab(int i) => 0f;
        public override bool ActionDown(RigAction a) => false;
        public override string ControlsHelp => "Meta XR SDK missing";
#endif
    }
}
