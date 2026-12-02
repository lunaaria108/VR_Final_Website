using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Placeholder power-up set for the mechanics test. Names/looks are temporary –
    /// the art team replaces the visuals; the behaviour lives in Skater.cs.
    /// </summary>
    public enum PowerUpType : byte
    {
        SpeedInstant = 0, // speed type 1: kicks in the moment you collect it
        SpeedStored = 1,  // speed type 2: banked, fire it with a left-foot double tap on the board
        Goo = 2,          // throwable: opponent slows to half speed for a moment
        Zap = 3,          // throwable: opponent stops briefly
    }

    public static class PowerUpInfo
    {
        public static bool IsThrowable(PowerUpType t) => t == PowerUpType.Goo || t == PowerUpType.Zap;

        public static Color ColorOf(PowerUpType t)
        {
            switch (t)
            {
                case PowerUpType.SpeedInstant: return new Color(1f, 0.55f, 0.1f);
                case PowerUpType.SpeedStored: return new Color(0.2f, 0.55f, 1f);
                case PowerUpType.Goo: return new Color(0.3f, 0.9f, 0.3f);
                case PowerUpType.Zap: return new Color(1f, 0.95f, 0.2f);
            }
            return Color.white;
        }

        public static string NameOf(PowerUpType t)
        {
            switch (t)
            {
                case PowerUpType.SpeedInstant: return "Speed (instant)";
                case PowerUpType.SpeedStored: return "Speed (stored)";
                case PowerUpType.Goo: return "Goo";
                case PowerUpType.Zap: return "Zap";
            }
            return t.ToString();
        }
    }

    public static class Tuning
    {
        public const float BaseSpeed = 9f;          // m/s (~32 km/h)
        public const float Accel = 4f;
        public const float Decel = 9f;
        public const float InstantBoostMult = 1.45f, InstantBoostTime = 2f;
        public const float StoredBoostMult = 1.6f, StoredBoostTime = 3f;
        public const int MaxStoredBoosts = 3;
        public const int MaxThrowables = 3;
        public const float GooMult = 0.5f, GooTime = 2.5f;
        public const float ZapTime = 1.0f;
        public const float HitSpeedKeep = 0.35f, StumbleTime = 0.8f;
        public const float JumpTime = 0.65f, JumpHeight = 0.6f;
        public const float LaneSwitchSpeed = 7f;   // m/s sideways
        public const float ThrowFlightTime = 0.9f;
    }
}
