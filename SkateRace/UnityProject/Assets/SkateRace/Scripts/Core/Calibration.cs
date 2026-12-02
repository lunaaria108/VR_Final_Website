using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Per-player numbers measured in the lobby (saved on the headset):
    /// how tall you stand, where "centred" is on the board, which way "lean right" and
    /// "left foot" push the centre of pressure, and your body weight.
    /// Works for any stance and any board rotation because we measure the directions.
    /// </summary>
    [System.Serializable]
    public class Calibration
    {
        public float standingHeadHeight = 1.65f;   // metres, headset height when standing tall
        public Vector2 headCenter = Vector2.zero;   // headset x/z (tracking space) when centred on the board
        public float bodyWeightKg = 60f;
        public Vector2 copCenter = Vector2.zero;    // board centre of pressure when standing centred
        public Vector2 copLeanRight = new Vector2(0.45f, 0f); // offset from centre when leaning right
        public Vector2 copLeftFoot = new Vector2(-0.5f, 0f);  // offset from centre when pressing the left foot
        public float headYaw = 0f;                  // tracking-space yaw (deg) of "down the track", measured while you look ahead
        public Stance stance = Stance.Forward;
        public Vector3 kinectUp = Vector3.up;       // your spine direction as the Kinect sees it while standing tall (corrects a tilted Kinect)

        const string Key = "skate.calibration.v1";

        /// <summary>Which way your body faces on the board, relative to the track.</summary>
        public enum Stance : byte
        {
            Forward = 0, // chest faces down the track (feet side by side across the track)
            Regular = 1, // skateboarder, left foot in front: chest faces the RIGHT side of the track
            Goofy = 2,   // skateboarder, right foot in front: chest faces the LEFT side of the track
        }

        /// <summary>Body yaw relative to the track, in degrees.</summary>
        public static float StanceYaw(Stance s) => s == Stance.Regular ? 90f : s == Stance.Goofy ? -90f : 0f;

        /// <summary>
        /// Works the stance out from the two calibrated board directions:
        /// lean-right and left-foot are parallel when you face forward, perpendicular when you
        /// stand sideways, and the sign of their cross product says which foot is in front.
        /// (Independent of how the board itself is rotated.)
        /// </summary>
        public static Stance DetectStance(Vector2 leanRight, Vector2 leftFoot)
        {
            if (leanRight.sqrMagnitude < 1e-4f || leftFoot.sqrMagnitude < 1e-4f) return Stance.Forward;
            Vector2 r = leanRight.normalized, l = leftFoot.normalized;
            float cross = r.x * l.y - r.y * l.x;
            if (cross > 0.6f) return Stance.Regular;
            if (cross < -0.6f) return Stance.Goofy;
            return Stance.Forward;
        }

        public static Calibration Load()
        {
            var json = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return new Calibration();
            try { return JsonUtility.FromJson<Calibration>(json) ?? new Calibration(); }
            catch { return new Calibration(); }
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        /// <summary>1.0 = as far right as you leaned during calibration, -1.0 = same amount to the left.</summary>
        public float Lateral(Vector2 cop)
        {
            float mag = copLeanRight.magnitude;
            if (mag < 0.05f) return 0f;
            return Vector2.Dot(cop - copCenter, copLeanRight / mag) / mag;
        }

        /// <summary>1.0 = as much weight on the left foot as during calibration.</summary>
        public float LeftFoot(Vector2 cop)
        {
            float mag = copLeftFoot.magnitude;
            if (mag < 0.05f) return 0f;
            return Vector2.Dot(cop - copCenter, copLeftFoot / mag) / mag;
        }
    }

    /// <summary>Six lanes: 0-2 belong to player slot 0, 3-5 to slot 1. Track runs along +Z.</summary>
    public static class TrackLayout
    {
        public const float LaneWidth = 1.4f;
        public const int LanesPerPlayer = 3;
        public const float DividerGap = 0.6f; // extra space + wall between the two players' halves
        public const float RaceLength = 1200f;

        /// <summary>World X of the centre of a lane (localLane 0..2) for a player side (0 or 1).</summary>
        public static float LaneX(int side, int localLane)
        {
            // side 0 is on the left, side 1 on the right
            float halfOffset = (LanesPerPlayer * LaneWidth + DividerGap) * 0.5f;
            float sideCenter = side == 0 ? -halfOffset : halfOffset;
            return sideCenter + (localLane - 1) * LaneWidth;
        }
    }
}
