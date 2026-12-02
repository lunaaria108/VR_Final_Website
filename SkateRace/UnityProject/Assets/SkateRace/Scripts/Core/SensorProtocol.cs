using System;
using System.IO;
using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Wire format shared with the PC SensorBridge (SensorBridge/Protocol.cs).
    /// If you change anything here, change it there too.
    ///
    /// HELLO  (Quest -> Bridge, UDP port 47800), 6 bytes:
    ///   uint32 magic "SKH1" | byte slot (0 = A, 1 = B) | byte reserved
    ///
    /// FRAME  (Bridge -> Quest, sent back to the HELLO's source address), fixed 363 bytes, little endian:
    ///   uint32 magic "SKF1" | byte version | byte slot | uint32 seq | float bridgeTime | byte flags
    ///   flags: bit0 hasBoard, bit1 hasBody, bit2 hasPeer
    ///   board: float topLeftKg, topRightKg, bottomLeftKg, bottomRightKg
    ///   body:  byte jointCount (25), then per joint: float x, y, z (Kinect camera space, metres), byte trackingState
    ///          byte handLeftState, byte handRightState  (Kinect HandState: 0 unknown, 1 not tracked, 2 open, 3 closed, 4 lasso)
    ///   peer:  4 bytes IPv4 of the other slot's Quest (lets slot B find slot A for LAN races)
    /// </summary>
    public static class SensorProtocol
    {
        public const int BridgePort = 47800;
        public const uint HelloMagic = 0x31484B53; // "SKH1"
        public const uint FrameMagic = 0x31464B53; // "SKF1"
        public const byte Version = 1;
        public const int JointCount = 25;
        public const int FrameSize = 4 + 1 + 1 + 4 + 4 + 1 + 16 + 1 + JointCount * 13 + 2 + 4;

        public static byte[] BuildHello(int slot)
        {
            var b = new byte[6];
            BitConverter.GetBytes(HelloMagic).CopyTo(b, 0);
            b[4] = (byte)slot;
            return b;
        }

        public static bool TryParse(byte[] data, int length, SensorFrame into)
        {
            if (length < FrameSize) return false;
            using (var ms = new MemoryStream(data, 0, length))
            using (var r = new BinaryReader(ms))
            {
                if (r.ReadUInt32() != FrameMagic) return false;
                if (r.ReadByte() != Version) return false;
                into.Slot = r.ReadByte();
                into.Sequence = r.ReadUInt32();
                into.BridgeTime = r.ReadSingle();
                byte flags = r.ReadByte();
                into.HasBoard = (flags & 1) != 0;
                into.HasBody = (flags & 2) != 0;
                into.HasPeer = (flags & 4) != 0;
                into.TopLeftKg = r.ReadSingle();
                into.TopRightKg = r.ReadSingle();
                into.BottomLeftKg = r.ReadSingle();
                into.BottomRightKg = r.ReadSingle();
                int jc = r.ReadByte();
                for (int i = 0; i < jc; i++)
                {
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                    byte st = r.ReadByte();
                    if (i < JointCount)
                    {
                        // Kinect camera space is right-handed (+X = sensor's left). Flip X so it is
                        // left-handed like Unity. Gestures only use relative positions, so this is
                        // mostly for debug drawing.
                        into.Joints[i] = new Vector3(-x, y, z);
                        into.JointStates[i] = st;
                    }
                }
                into.HandLeftState = r.ReadByte();
                into.HandRightState = r.ReadByte();
                var ip = r.ReadBytes(4);
                into.PeerAddress = into.HasPeer ? $"{ip[0]}.{ip[1]}.{ip[2]}.{ip[3]}" : null;
            }
            return true;
        }
    }

    /// <summary>Kinect v2 JointType order.</summary>
    public enum KJ
    {
        SpineBase, SpineMid, Neck, Head,
        ShoulderLeft, ElbowLeft, WristLeft, HandLeft,
        ShoulderRight, ElbowRight, WristRight, HandRight,
        HipLeft, KneeLeft, AnkleLeft, FootLeft,
        HipRight, KneeRight, AnkleRight, FootRight,
        SpineShoulder, HandTipLeft, ThumbLeft, HandTipRight, ThumbRight
    }

    public enum KinectHandState : byte { Unknown = 0, NotTracked = 1, Open = 2, Closed = 3, Lasso = 4 }

    /// <summary>One snapshot of everything the PC knows about one player.</summary>
    public class SensorFrame
    {
        public int Slot;
        public uint Sequence;
        public float BridgeTime;
        public float ReceivedAt; // Time.time on this device

        public bool HasBoard;
        public float TopLeftKg, TopRightKg, BottomLeftKg, BottomRightKg;

        public bool HasBody;
        public readonly Vector3[] Joints = new Vector3[SensorProtocol.JointCount];
        public readonly byte[] JointStates = new byte[SensorProtocol.JointCount];
        public byte HandLeftState, HandRightState;

        public bool HasPeer;
        public string PeerAddress;

        public float TotalKg => TopLeftKg + TopRightKg + BottomLeftKg + BottomRightKg;

        /// <summary>Centre of pressure, roughly -1..1 on each axis. x = right(+)/left(-), y = toward top(+)/bottom(-) of the board.</summary>
        public Vector2 CenterOfPressure
        {
            get
            {
                float t = TotalKg;
                if (t < 0.5f) return Vector2.zero;
                float x = ((TopRightKg + BottomRightKg) - (TopLeftKg + BottomLeftKg)) / t;
                float y = ((TopLeftKg + TopRightKg) - (BottomLeftKg + BottomRightKg)) / t;
                return new Vector2(x, y);
            }
        }

        public Vector3 Joint(KJ j) => Joints[(int)j];
        public bool JointTracked(KJ j) => JointStates[(int)j] >= 1; // inferred or tracked

        public void CopyFrom(SensorFrame o)
        {
            Slot = o.Slot; Sequence = o.Sequence; BridgeTime = o.BridgeTime; ReceivedAt = o.ReceivedAt;
            HasBoard = o.HasBoard; TopLeftKg = o.TopLeftKg; TopRightKg = o.TopRightKg;
            BottomLeftKg = o.BottomLeftKg; BottomRightKg = o.BottomRightKg;
            HasBody = o.HasBody;
            Array.Copy(o.Joints, Joints, Joints.Length);
            Array.Copy(o.JointStates, JointStates, JointStates.Length);
            HandLeftState = o.HandLeftState; HandRightState = o.HandRightState;
            HasPeer = o.HasPeer; PeerAddress = o.PeerAddress;
        }
    }
}
