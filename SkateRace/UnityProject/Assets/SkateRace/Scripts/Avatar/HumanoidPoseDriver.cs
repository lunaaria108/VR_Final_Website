using System.Collections.Generic;
using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Lightweight full-body pose for ANY Unity humanoid (VRoid/VRM, Mixamo, …) from just
    /// head + two hands + grab amount:
    ///   • feet stay planted on the board, knees bend when you duck (two-bone IK)
    ///   • spine bends so the avatar's head follows your real head (dodging / leaning)
    ///   • arms reach your real hands (two-bone IK), hand rotation follows your hands
    ///   • fingers curl together with your grab
    /// Works from the T-pose the model was imported in, so no animation clips are needed.
    /// For higher fidelity later, Meta's Movement SDK body tracking can replace this.
    /// </summary>
    public class HumanoidPoseDriver
    {
        readonly Transform _skater;     // board origin; avatar faces its +Z
        readonly Transform _model;      // instantiated avatar root
        readonly Animator _anim;
        readonly Dictionary<HumanBodyBones, Transform> _b = new Dictionary<HumanBodyBones, Transform>();
        readonly Dictionary<Transform, Quaternion> _restLocal = new Dictionary<Transform, Quaternion>();
        Vector3 _restHipsLocalPos;

        public bool hideHead;
        public Vector3 leftHandEuler, rightHandEuler; // extra tweak if hands look twisted
        /// <summary>How much the Kinect fills in (0 = headset only, 1 = full). The headset always keeps the head and hands.</summary>
        public float kinectWeight = 0.85f;

        float _scaledFor = -1f;
        Vector3 _restHips;                       // skater-local
        Vector3 _restHead;                       // skater-local
        Quaternion _restHeadRel;
        readonly Vector3[] _restFoot = new Vector3[2];
        readonly Quaternion[] _restFootRel = new Quaternion[2];
        readonly Quaternion[] _restHandRel = new Quaternion[2];
        // fingers: [hand][finger][phalanx]
        readonly Transform[,,] _fingers = new Transform[2, 5, 3];
        readonly Vector3[,,] _fingerAxisLocal = new Vector3[2, 5, 3];

        static readonly HumanBodyBones[,,] FingerBones =
        {
            {
                { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
                { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
                { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
                { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
                { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
            },
            {
                { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
                { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
                { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
                { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
                { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
            }
        };
        static readonly float[] CurlDeg = { 70f, 90f, 60f };
        static readonly float[] ThumbCurlDeg = { 25f, 35f, 40f };

        // controller/hand anchor convention: fingers along +Z, palm facing the body's centre line
        static readonly Quaternion[] AnchorFix =
        {
            Quaternion.AngleAxis(90f, Vector3.forward) * Quaternion.AngleAxis(90f, Vector3.up),    // left
            Quaternion.AngleAxis(-90f, Vector3.forward) * Quaternion.AngleAxis(-90f, Vector3.up),  // right
        };

        public HumanoidPoseDriver(Animator anim, Transform skater)
        {
            _anim = anim;
            _skater = skater;
            _model = anim.transform;
            for (var hb = HumanBodyBones.Hips; hb < HumanBodyBones.LastBone; hb++)
            {
                var t = anim.GetBoneTransform(hb);
                if (t == null) continue;
                _b[hb] = t;
                _restLocal[t] = t.localRotation;
            }
            _restHipsLocalPos = B(HumanBodyBones.Hips).localPosition;
        }

        Transform B(HumanBodyBones hb) => _b.TryGetValue(hb, out var t) ? t : null;

        void ResetPose()
        {
            foreach (var kv in _restLocal) kv.Key.localRotation = kv.Value;
            B(HumanBodyBones.Hips).localPosition = _restHipsLocalPos;
            var head = B(HumanBodyBones.Head);
            if (head != null) head.localScale = Vector3.one;
        }

        void Rescale(float playerEyeHeight)
        {
            _scaledFor = playerEyeHeight;
            ResetPose();
            _model.localScale = Vector3.one;
            float eye = _skater.InverseTransformPoint(B(HumanBodyBones.Head).position).y + 0.07f;
            float s = Mathf.Clamp(playerEyeHeight / Mathf.Max(eye, 0.5f), 0.6f, 1.6f);
            _model.localScale = Vector3.one * s;

            Quaternion inv = Quaternion.Inverse(_skater.rotation);
            var head = B(HumanBodyBones.Head);
            _restHips = _skater.InverseTransformPoint(B(HumanBodyBones.Hips).position);
            _restHead = _skater.InverseTransformPoint(head.position);
            _restHeadRel = inv * head.rotation;
            var feet = new[] { B(HumanBodyBones.LeftFoot), B(HumanBodyBones.RightFoot) };
            var hands = new[] { B(HumanBodyBones.LeftHand), B(HumanBodyBones.RightHand) };
            for (int i = 0; i < 2; i++)
            {
                _restFoot[i] = _skater.InverseTransformPoint(feet[i].position);
                _restFootRel[i] = inv * feet[i].rotation;
                _restHandRel[i] = inv * hands[i].rotation;
                SetupFingers(i, hands[i]);
            }
        }

        void SetupFingers(int h, Transform hand)
        {
            var idx = B(FingerBones[h, 1, 0]);
            var lit = B(FingerBones[h, 4, 0]);
            if (idx == null || lit == null) return;
            Vector3 a = idx.position - hand.position, b = lit.position - hand.position;
            Vector3 palm = (h == 0 ? Vector3.Cross(a, b) : Vector3.Cross(b, a)).normalized; // points out of the palm
            for (int f = 0; f < 5; f++)
                for (int p = 0; p < 3; p++)
                {
                    var bone = B(FingerBones[h, f, p]);
                    _fingers[h, f, p] = bone;
                    if (bone == null) continue;
                    Transform next = p < 2 ? B(FingerBones[h, f, p + 1]) : (bone.childCount > 0 ? bone.GetChild(0) : null);
                    Vector3 dir = next != null ? (next.position - bone.position).normalized
                                               : (bone.position - bone.parent.position).normalized;
                    Vector3 axis = Vector3.Cross(dir, palm).normalized;
                    if (f == 0) axis = Vector3.Cross(dir, palm + a.normalized * 0.5f).normalized; // thumb folds across the palm
                    _fingerAxisLocal[h, f, p] = Quaternion.Inverse(bone.rotation) * axis;
                }
        }

        public void Apply(SkaterPose p)
        {
            if (Mathf.Abs(p.Height - _scaledFor) > 0.02f) Rescale(p.Height);
            ResetPose();
            Quaternion rootRot = _skater.rotation;

            // 1) hips drop when you duck, shift a little when you lean
            Vector3 d = p.Head - _restHead;
            float drop = Mathf.Clamp(-d.y, 0f, 0.7f * _model.localScale.y);
            Vector3 shift = new Vector3(Mathf.Clamp(d.x * 0.35f, -0.2f, 0.2f), -drop, Mathf.Clamp(d.z * 0.35f, -0.2f, 0.2f));
            B(HumanBodyBones.Hips).position += _skater.TransformVector(shift);

            // 1b) Kinect fills in where the hips really are (a squat drops the hips, bending at the
            //     waist doesn't – the headset alone can't tell those apart)
            float kw = Mathf.Clamp01(kinectWeight) * p.BodyW / 255f;
            Vector3 hc = KinectBodyFill.HeadCenter(p.Head, p.HeadRot);
            if (kw > 0f)
            {
                var hips = B(HumanBodyBones.Hips);
                Vector3 cur = _skater.InverseTransformPoint(hips.position);
                Vector3 k = hc + p.KPelvis;
                k.y = Mathf.Clamp(k.y, _restHips.y * 0.35f, _restHips.y + 0.02f);
                k.x = Mathf.Clamp(k.x, _restHips.x - 0.35f, _restHips.x + 0.35f);
                k.z = Mathf.Clamp(k.z, _restHips.z - 0.35f, _restHips.z + 0.35f);
                hips.position = _skater.TransformPoint(Vector3.Lerp(cur, k, kw));
            }

            // 2) legs: feet stay on the board
            var legs = new[]
            {
                (B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.LeftFoot)),
                (B(HumanBodyBones.RightUpperLeg), B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.RightFoot)),
            };
            for (int i = 0; i < 2; i++)
            {
                var (up, low, foot) = legs[i];
                if (up == null || low == null || foot == null) continue;
                Vector3 target = _skater.TransformPoint(_restFoot[i]);
                Vector3 pole = low.position + _skater.forward * 0.5f;
                if (kw > 0f) pole = KinectPole(pole, up.position, target, hc + (i == 0 ? p.KKneeL : p.KKneeR), kw); // knees point where yours do
                TwoBoneIK(up, low, foot, target, pole);
                foot.rotation = rootRot * _restFootRel[i];
            }

            var head = B(HumanBodyBones.Head);

            // 2b) Kinect: chest leans toward your real chest and twists with your shoulders
            if (kw > 0f)
            {
                var spine = B(HumanBodyBones.Spine);
                var neck = B(HumanBodyBones.Neck) != null ? B(HumanBodyBones.Neck) : head;
                if (spine != null)
                {
                    Vector3 chestT = _skater.TransformPoint(hc + p.KChest);
                    var q = Quaternion.FromToRotation(neck.position - spine.position, chestT - spine.position);
                    q.ToAngleAxis(out float ang, out Vector3 ax);
                    if (ang > 180f) ang -= 360f;
                    if (ax.sqrMagnitude > 1e-6f) spine.rotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -70f, 70f) * kw, ax) * spine.rotation;

                    var chest = B(HumanBodyBones.UpperChest) != null ? B(HumanBodyBones.UpperChest)
                              : B(HumanBodyBones.Chest) != null ? B(HumanBodyBones.Chest) : spine;
                    var la = B(HumanBodyBones.LeftUpperArm); var ra = B(HumanBodyBones.RightUpperArm);
                    if (la != null && ra != null)
                    {
                        Vector3 axis = (neck.position - spine.position).normalized;
                        Vector3 now = Vector3.ProjectOnPlane(ra.position - la.position, axis);
                        Vector3 want = Vector3.ProjectOnPlane(_skater.TransformVector(p.KShoulderR - p.KShoulderL), axis);
                        if (now.sqrMagnitude > 1e-6f && want.sqrMagnitude > 1e-6f)
                        {
                            float twist = Mathf.Clamp(Vector3.SignedAngle(now, want, axis), -50f, 50f) * kw;
                            chest.rotation = Quaternion.AngleAxis(twist, axis) * chest.rotation;
                        }
                    }
                }
            }

            // 3) spine bends toward the real head (the headset has the final say on the head)
            Vector3 headTarget = _skater.TransformPoint(p.Head + p.HeadRot * new Vector3(0f, -0.07f, -0.06f));
            var chain = new List<Transform>();
            foreach (var hb in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
                if (B(hb) != null) chain.Add(B(hb));
            for (int i = 0; i < chain.Count; i++)
            {
                var bone = chain[i];
                Vector3 v0 = head.position - bone.position, v1 = headTarget - bone.position;
                var q = Quaternion.FromToRotation(v0, v1);
                q.ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                ang = Mathf.Clamp(ang, -35f, 35f) / (chain.Count - i);
                bone.rotation = Quaternion.AngleAxis(ang, ax) * bone.rotation;
            }

            // 4) head looks where you look
            head.rotation = rootRot * p.HeadRot * _restHeadRel;
            head.localScale = hideHead ? Vector3.one * 0.0001f : Vector3.one; // first person: don't see inside your own head

            // 5) arms reach your hands, 6) fingers curl with grab
            for (int i = 0; i < 2; i++)
            {
                var upper = B(i == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = B(i == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = B(i == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                Vector3 anchorLocal = i == 0 ? p.LHand : p.RHand;
                Quaternion anchorRot = i == 0 ? p.LHandRot : p.RHandRot;
                Vector3 wrist = _skater.TransformPoint(anchorLocal - anchorRot * Vector3.forward * 0.07f);
                float side = i == 0 ? -1f : 1f;
                Vector3 pole = upper.position + _skater.TransformVector(new Vector3(side * 0.4f, -0.5f, -0.3f));
                if (kw > 0f) pole = KinectPole(pole, upper.position, wrist, hc + (i == 0 ? p.KElbowL : p.KElbowR), kw); // elbows point where yours do
                TwoBoneIK(upper, lower, hand, wrist, pole);
                var extra = Quaternion.Euler(i == 0 ? leftHandEuler : rightHandEuler);
                hand.rotation = rootRot * anchorRot * extra * AnchorFix[i] * _restHandRel[i];

                float curl = (i == 0 ? p.GrabL : p.GrabR) / 255f;
                for (int f = 0; f < 5; f++)
                    for (int ph = 0; ph < 3; ph++)
                    {
                        var bone = _fingers[i, f, ph];
                        if (bone == null) continue;
                        float deg = curl * (f == 0 ? ThumbCurlDeg[ph] : CurlDeg[ph]);
                        Vector3 axisW = bone.rotation * _fingerAxisLocal[i, f, ph];
                        bone.rotation = Quaternion.AngleAxis(deg, axisW) * bone.rotation;
                    }
            }
        }

        /// <summary>
        /// Bend direction for a knee/elbow from the Kinect joint (skater-local): which side of the
        /// root→end line the real joint sits on. Only the direction is used, so differences between
        /// your body and the avatar's proportions don't matter. Straight limbs keep the default.
        /// </summary>
        Vector3 KinectPole(Vector3 defaultPole, Vector3 rootW, Vector3 endW, Vector3 jointLocal, float kw)
        {
            Vector3 jointW = _skater.TransformPoint(jointLocal);
            Vector3 line = endW - rootW;
            if (line.sqrMagnitude < 1e-6f) return defaultPole;
            Vector3 bend = Vector3.ProjectOnPlane(jointW - (rootW + endW) * 0.5f, line.normalized);
            if (bend.sqrMagnitude < 0.03f * 0.03f) return defaultPole;
            Vector3 mid = (rootW + endW) * 0.5f;
            return Vector3.Lerp(defaultPole, mid + bend.normalized * 0.5f, kw);
        }

        /// <summary>Analytic two-bone IK (shoulder-elbow-wrist or hip-knee-ankle) with a pole hint.</summary>
        static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            Vector3 aP = a.position, bP = b.position, cP = c.position;
            float lab = (bP - aP).magnitude, lcb = (cP - bP).magnitude;
            float lat = Mathf.Clamp((target - aP).magnitude, 0.01f, lab + lcb - 0.001f);

            float acab0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((cP - aP).normalized, (bP - aP).normalized), -1f, 1f));
            float bacb0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((aP - bP).normalized, (cP - bP).normalized), -1f, 1f));
            float acab1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
            float bacb1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f));

            Vector3 axis0 = Vector3.Cross(cP - aP, bP - aP);
            if (axis0.sqrMagnitude < 1e-8f) axis0 = Vector3.Cross(cP - aP, pole - aP); // straight limb: bend toward pole
            if (axis0.sqrMagnitude < 1e-8f) axis0 = Vector3.right;
            axis0.Normalize();

            Quaternion aG = a.rotation, bG = b.rotation;
            a.localRotation = a.localRotation * Quaternion.AngleAxis((acab1 - acab0) * Mathf.Rad2Deg, Quaternion.Inverse(aG) * axis0);
            b.localRotation = b.localRotation * Quaternion.AngleAxis((bacb1 - bacb0) * Mathf.Rad2Deg, Quaternion.Inverse(bG) * axis0);

            a.rotation = Quaternion.FromToRotation(c.position - a.position, target - a.position) * a.rotation;

            Vector3 at = (target - a.position).normalized;
            Vector3 bDir = Vector3.ProjectOnPlane(b.position - a.position, at);
            Vector3 pDir = Vector3.ProjectOnPlane(pole - a.position, at);
            if (bDir.sqrMagnitude > 1e-6f && pDir.sqrMagnitude > 1e-6f)
                a.rotation = Quaternion.FromToRotation(bDir, pDir) * a.rotation;
        }
    }
}
