using System;
using System.IO;
using System.Net;

namespace SkateRace.Bridge
{
    /// <summary>Must match UnityProject/Assets/SkateRace/Scripts/Core/SensorProtocol.cs.</summary>
    static class Protocol
    {
        public const int BridgePort = 47800;
        public const uint HelloMagic = 0x31484B53; // "SKH1"
        public const uint FrameMagic = 0x31464B53; // "SKF1"
        public const byte Version = 1;
        public const int JointCount = 25;
        public const int FrameSize = 4 + 1 + 1 + 4 + 4 + 1 + 16 + 1 + JointCount * 13 + 2 + 4;

        public static bool TryParseHello(byte[] data, out int slot)
        {
            slot = -1;
            if (data.Length < 6 || BitConverter.ToUInt32(data, 0) != HelloMagic) return false;
            slot = data[4] > 1 ? 1 : data[4];
            return true;
        }

        public static byte[] BuildFrame(int slot, uint seq, float time, BoardReading board, BodyReading body, IPAddress peer)
        {
            using (var ms = new MemoryStream(FrameSize))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(FrameMagic);
                w.Write(Version);
                w.Write((byte)slot);
                w.Write(seq);
                w.Write(time);
                byte flags = 0;
                if (board != null) flags |= 1;
                if (body != null) flags |= 2;
                if (peer != null) flags |= 4;
                w.Write(flags);
                w.Write(board != null ? board.TopLeft : 0f);
                w.Write(board != null ? board.TopRight : 0f);
                w.Write(board != null ? board.BottomLeft : 0f);
                w.Write(board != null ? board.BottomRight : 0f);
                w.Write((byte)JointCount);
                for (int i = 0; i < JointCount; i++)
                {
                    if (body != null) { w.Write(body.X[i]); w.Write(body.Y[i]); w.Write(body.Z[i]); w.Write(body.State[i]); }
                    else { w.Write(0f); w.Write(0f); w.Write(0f); w.Write((byte)0); }
                }
                w.Write(body != null ? body.HandLeftState : (byte)0);
                w.Write(body != null ? body.HandRightState : (byte)0);
                var ip = peer != null ? peer.GetAddressBytes() : new byte[4];
                w.Write(ip, 0, 4);
                return ms.ToArray();
            }
        }
    }

    class BoardReading
    {
        public float TopLeft, TopRight, BottomLeft, BottomRight;
        public float Total => TopLeft + TopRight + BottomLeft + BottomRight;
    }

    /// <summary>One tracked person, Kinect camera space (metres), Kinect v2 JointType order.</summary>
    class BodyReading
    {
        public ulong TrackingId;
        public readonly float[] X = new float[Protocol.JointCount];
        public readonly float[] Y = new float[Protocol.JointCount];
        public readonly float[] Z = new float[Protocol.JointCount];
        public readonly byte[] State = new byte[Protocol.JointCount];
        public byte HandLeftState, HandRightState;
        public float SpineX => X[0];
    }
}
