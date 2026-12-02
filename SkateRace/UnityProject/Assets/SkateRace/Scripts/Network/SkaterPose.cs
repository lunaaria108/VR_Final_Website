using System;
using Unity.Netcode;
using UnityEngine;

namespace SkateRace
{
    [Flags]
    public enum PoseFlags : byte
    {
        None = 0,
        Ducking = 1,
        OffBoard = 2,   // braking: the avatar freezes standing on the board
        Stumbling = 4,
        Boosting = 8,
        Jumping = 16,
        Slowed = 32,
        LeftHandLost = 64,   // neither the Quest nor the Kinect knows where this hand is
        RightHandLost = 128,
    }

    /// <summary>
    /// Everything the other player needs to draw you, sent ~30 times a second.
    /// Positions/rotations are relative to the skater (board) origin.
    /// </summary>
    public struct SkaterPose : INetworkSerializable, IEquatable<SkaterPose>
    {
        public float Distance, X, Lift, Speed, Height;
        public Vector3 Head, LHand, RHand;
        public Quaternion HeadRot, LHandRot, RHandRot;
        public byte GrabL, GrabR, Mouth;
        public byte Stance; // Calibration.Stance
        public PoseFlags Flags;

        // Kinect fill-in (see KinectBodyFill). Relative to the head centre, in the body's own frame.
        public byte BodyW; // 0 = headset only, 255 = full Kinect help
        public Vector3 KPelvis, KChest, KShoulderL, KShoulderR, KElbowL, KElbowR, KKneeL, KKneeR, KWristL, KWristR;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref BodyW);
            if (BodyW != 0)
            {
                s.SerializeValue(ref KPelvis); s.SerializeValue(ref KChest);
                s.SerializeValue(ref KShoulderL); s.SerializeValue(ref KShoulderR);
                s.SerializeValue(ref KElbowL); s.SerializeValue(ref KElbowR);
                s.SerializeValue(ref KKneeL); s.SerializeValue(ref KKneeR);
                s.SerializeValue(ref KWristL); s.SerializeValue(ref KWristR);
            }
            s.SerializeValue(ref Distance);
            s.SerializeValue(ref X);
            s.SerializeValue(ref Lift);
            s.SerializeValue(ref Speed);
            s.SerializeValue(ref Height);
            s.SerializeValue(ref Head);
            s.SerializeValue(ref LHand);
            s.SerializeValue(ref RHand);
            s.SerializeValue(ref HeadRot);
            s.SerializeValue(ref LHandRot);
            s.SerializeValue(ref RHandRot);
            s.SerializeValue(ref GrabL);
            s.SerializeValue(ref GrabR);
            s.SerializeValue(ref Mouth);
            s.SerializeValue(ref Stance);
            byte f = (byte)Flags;
            s.SerializeValue(ref f);
            Flags = (PoseFlags)f;
        }

        public bool Equals(SkaterPose o) =>
            Distance == o.Distance && X == o.X && Lift == o.Lift && Speed == o.Speed && Height == o.Height &&
            Head == o.Head && LHand == o.LHand && RHand == o.RHand &&
            HeadRot == o.HeadRot && LHandRot == o.LHandRot && RHandRot == o.RHandRot &&
            GrabL == o.GrabL && GrabR == o.GrabR && Mouth == o.Mouth && Stance == o.Stance && Flags == o.Flags &&
            BodyW == o.BodyW && (BodyW == 0 || (KPelvis == o.KPelvis && KChest == o.KChest &&
            KShoulderL == o.KShoulderL && KShoulderR == o.KShoulderR && KElbowL == o.KElbowL && KElbowR == o.KElbowR &&
            KKneeL == o.KKneeL && KKneeR == o.KKneeR && KWristL == o.KWristL && KWristR == o.KWristR));

        public override bool Equals(object obj) => obj is SkaterPose p && Equals(p);
        public override int GetHashCode() => Distance.GetHashCode() ^ X.GetHashCode() ^ Head.GetHashCode();
    }
}
