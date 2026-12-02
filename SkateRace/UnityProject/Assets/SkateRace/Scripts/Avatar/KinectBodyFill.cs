using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// The Kinect FILLS IN what the headset can't see; it never takes over.
    /// The Quest stays in charge of your head and hands. From the Kinect skeleton we add:
    ///   • hip height and position  (squatting vs bending at the waist look different)
    ///   • which way your knees and elbows point
    ///   • chest direction / torso twist
    ///   • a hand position when Quest hand tracking has lost that hand
    /// Joints are sent relative to your HEAD, in your body's own frame (built from your hips), so
    /// it doesn't matter where the Kinect stands or which stance you ride. If the Kinect loses
    /// you, the help fades out smoothly and the avatar goes back to headset-only posing.
    /// Runs on the owner; the result travels inside <see cref="SkaterPose"/>.
    /// </summary>
    public class KinectBodyFill
    {
        public float smoothing = 14f;   // higher = follows faster, lower = steadier
        public float fadeSpeed = 2f;    // how fast the Kinect help fades in/out (per second)

        float _w;
        bool _init;
        readonly Vector3[] _s = new Vector3[10];

        static readonly KJ[] Needed = { KJ.Head, KJ.SpineBase, KJ.SpineShoulder, KJ.HipLeft, KJ.HipRight };
        static readonly KJ[] Sent =
        {
            KJ.SpineBase, KJ.SpineShoulder, KJ.ShoulderLeft, KJ.ShoulderRight,
            KJ.ElbowLeft, KJ.ElbowRight, KJ.KneeLeft, KJ.KneeRight, KJ.WristLeft, KJ.WristRight,
        };

        /// <summary>True when the Kinect currently helps (even partly).</summary>
        public bool Active => _w > 0f;

        public void Fill(SensorFrame f, bool available, Vector3 kinectUp, ref SkaterPose p, float dt)
        {
            bool ok = available && f != null && f.HasBody;
            if (ok)
                foreach (var j in Needed)
                    if (f.JointStates[(int)j] < 2) { ok = false; break; } // 2 = really tracked, not guessed

            Quaternion body = Quaternion.identity;
            if (ok)
            {
                var tilt = Quaternion.FromToRotation(kinectUp.sqrMagnitude > 0.5f ? kinectUp : Vector3.up, Vector3.up);
                Vector3 right = tilt * (f.Joint(KJ.HipRight) - f.Joint(KJ.HipLeft));
                right.y = 0f;
                if (right.sqrMagnitude < 0.0025f)
                {
                    right = tilt * (f.Joint(KJ.ShoulderRight) - f.Joint(KJ.ShoulderLeft));
                    right.y = 0f;
                }
                if (right.sqrMagnitude < 0.0025f) ok = false;
                else
                {
                    body = Quaternion.LookRotation(Vector3.Cross(right.normalized, Vector3.up), Vector3.up);
                    var inv = Quaternion.Inverse(body) * tilt;
                    Vector3 head = f.Joint(KJ.Head);
                    Vector3 pelvis = inv * (f.Joint(KJ.SpineBase) - head);
                    if (pelvis.y > -0.25f || pelvis.y < -1.1f) ok = false; // nonsense frame – ignore it
                    else
                    {
                        float a = _init ? 1f - Mathf.Exp(-smoothing * dt) : 1f;
                        for (int i = 0; i < Sent.Length; i++)
                        {
                            Vector3 v = inv * (f.Joint(Sent[i]) - head);
                            _s[i] = Vector3.Lerp(_s[i], v, a);
                        }
                        _init = true;
                    }
                }
            }

            _w = Mathf.MoveTowards(_w, ok ? 1f : 0f, fadeSpeed * dt);
            if (!_init) _w = 0f;
            p.BodyW = (byte)Mathf.RoundToInt(_w * 255f);
            if (p.BodyW == 0) return;
            p.KPelvis = _s[0]; p.KChest = _s[1];
            p.KShoulderL = _s[2]; p.KShoulderR = _s[3];
            p.KElbowL = _s[4]; p.KElbowR = _s[5];
            p.KKneeL = _s[6]; p.KKneeR = _s[7];
            p.KWristL = _s[8]; p.KWristR = _s[9];
        }

        /// <summary>Head centre (where the Kinect "Head" joint sits) from the headset eye pose.</summary>
        public static Vector3 HeadCenter(Vector3 eye, Quaternion eyeRot) => eye + eyeRot * new Vector3(0f, -0.03f, -0.08f);
    }
}
