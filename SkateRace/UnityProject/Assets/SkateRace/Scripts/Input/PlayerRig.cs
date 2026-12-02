using UnityEngine;

namespace SkateRace
{
    public enum RigAction
    {
        Solo,        // start a solo test race
        Lan,         // LAN race (slot A hosts, slot B joins)
        Online,      // online quick race (Unity Multiplayer Services)
        ToggleSlot,  // switch bridge slot A/B
        Calibrate,   // run board/height calibration
        Menu,        // open the leave-race menu
        Confirm,
        Cancel
    }

    /// <summary>
    /// The local player's head and hands. Two implementations:
    /// MetaXRRig (Quest, hand tracking or controllers) and SimulatedRig (keyboard at a desk).
    /// The rig is parented under the local skater, so moving the skater moves the player's view.
    /// </summary>
    public abstract class PlayerRig : MonoBehaviour
    {
        /// <summary>Camera / head.</summary>
        public abstract Transform Head { get; }
        /// <summary>0 = left, 1 = right.</summary>
        public abstract Transform Hand(int i);
        public abstract bool HandTracked(int i);
        /// <summary>0 = open hand, 1 = fist / full grab.</summary>
        public abstract float Grab(int i);
        /// <summary>The tracking-space origin (floor, centre of the play area).</summary>
        public abstract Transform Origin { get; }
        public abstract bool ActionDown(RigAction a);
        public abstract string ControlsHelp { get; }

        /// <summary>Head position in tracking space (y = height above the floor).</summary>
        public Vector3 HeadLocal => Origin.InverseTransformPoint(Head.position);
        public Vector3 HandLocal(int i) => Origin.InverseTransformPoint(Hand(i).position);

        /// <summary>Parent the whole rig under the skater so it rides along.</summary>
        public virtual void AttachTo(Transform skater)
        {
            transform.SetParent(skater, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Shift and turn the rig so that the calibrated "centred on the board" head position sits
        /// right above the skater's origin, and the direction you looked during calibration is
        /// down the track (a sideways skater still sees the track straight ahead).
        /// </summary>
        public void ApplyCenterOffset(Vector2 headCenter, float headYaw)
        {
            var rot = Quaternion.Euler(0f, -headYaw, 0f);
            Vector3 c = rot * new Vector3(headCenter.x, 0f, headCenter.y);
            Origin.localRotation = rot;
            Origin.localPosition = new Vector3(-c.x, Origin.localPosition.y, -c.z);
        }
    }
}
