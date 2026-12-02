using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SkateRace.EditorTools
{
    /// <summary>
    /// Generates two simple but fully rigged test skaters (Unity Humanoid, with all five fingers),
    /// so body / hand tracking can be tested before the real VRoid avatars exist.
    /// They're built from basic shapes hung on the bones – no skinning – and are meant to be
    /// replaced: drop a .vrm in and use SkateRace > Use Selected Avatar (player A / B).
    /// </summary>
    public static class TestAvatarBuilder
    {
        public const string Dir = "Assets/SkateRace/TestAvatars";

        public class Look
        {
            public string name;
            public Color skin, hair, top, pants, shoes, hat, accent;
            public bool cap; // false = beanie
        }

        public static readonly Look A = new Look
        {
            name = "TestSkaterA",
            skin = new Color(0.96f, 0.80f, 0.66f), hair = new Color(0.25f, 0.15f, 0.08f),
            top = new Color(0.10f, 0.62f, 0.62f), pants = new Color(0.18f, 0.20f, 0.28f),
            shoes = new Color(0.95f, 0.95f, 0.95f), hat = new Color(0.85f, 0.20f, 0.20f),
            accent = new Color(1f, 0.85f, 0.2f), cap = false,
        };

        public static readonly Look B = new Look
        {
            name = "TestSkaterB",
            skin = new Color(0.55f, 0.37f, 0.25f), hair = new Color(0.08f, 0.06f, 0.05f),
            top = new Color(0.95f, 0.55f, 0.12f), pants = new Color(0.35f, 0.22f, 0.45f),
            shoes = new Color(0.12f, 0.12f, 0.12f), hat = new Color(0.15f, 0.35f, 0.85f),
            accent = new Color(0.95f, 0.95f, 0.95f), cap = true,
        };

        [MenuItem("SkateRace/Rebuild Test Avatars", priority = 30)]
        public static void RebuildMenu()
        {
            Build(A);
            Build(B);
            AssetDatabase.SaveAssets();
            Debug.Log("[SkateRace] Test avatars rebuilt in " + Dir);
        }

        public static GameObject GetOrBuild(Look look)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{look.name}.prefab");
            return existing != null ? existing : Build(look);
        }

        static readonly HumanBodyBones[,] Fingers =
        {
            { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
            { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
            { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
            { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        // finger joint x positions (distance from body centre) and z (front/back) per finger:
        // proximal, intermediate, distal, tip. Thumb also moves forward and slightly down.
        static readonly float[,] FingerX = { { 0.735f, 0.765f, 0.79f, 0.81f }, { 0.80f, 0.84f, 0.865f, 0.885f }, { 0.805f, 0.85f, 0.877f, 0.90f }, { 0.80f, 0.84f, 0.865f, 0.885f }, { 0.79f, 0.82f, 0.84f, 0.855f } };
        static readonly float[] FingerZ = { 0f, 0.03f, 0.01f, -0.01f, -0.03f };
        static readonly float[] ThumbZ = { 0.035f, 0.06f, 0.08f, 0.095f };
        static readonly float[] ThumbY = { 1.39f, 1.385f, 1.38f, 1.378f };

        public static GameObject Build(Look look)
        {
            Directory.CreateDirectory(Dir + "/Materials");
            var root = new GameObject(look.name);
            var bones = new Dictionary<HumanBodyBones, Transform>();
            var skeleton = new List<Transform> { root.transform };

            Transform Bone(HumanBodyBones hb, Transform parent, Vector3 pos)
            {
                var t = new GameObject(hb.ToString()).transform;
                t.SetParent(parent, false);
                t.position = pos;
                bones[hb] = t;
                skeleton.Add(t);
                return t;
            }

            // ---- skeleton (T-pose, facing +Z, feet at y = 0, ~1.72 m tall) ----
            var hips = Bone(HumanBodyBones.Hips, root.transform, new Vector3(0f, 0.95f, 0f));
            var spine = Bone(HumanBodyBones.Spine, hips, new Vector3(0f, 1.06f, 0f));
            var chest = Bone(HumanBodyBones.Chest, spine, new Vector3(0f, 1.22f, 0f));
            var neck = Bone(HumanBodyBones.Neck, chest, new Vector3(0f, 1.45f, 0f));
            var head = Bone(HumanBodyBones.Head, neck, new Vector3(0f, 1.54f, 0f));

            var sides = new[] { -1f, 1f };
            for (int si = 0; si < 2; si++)
            {
                float s = sides[si];
                bool left = si == 0;
                var sh = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder, chest, new Vector3(s * 0.05f, 1.40f, 0f));
                var ua = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, sh, new Vector3(s * 0.18f, 1.40f, 0f));
                var la = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, ua, new Vector3(s * 0.45f, 1.40f, 0f));
                var hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, la, new Vector3(s * 0.71f, 1.40f, 0f));
                for (int f = 0; f < 5; f++)
                {
                    Transform parent = hand;
                    for (int ph = 0; ph < 3; ph++)
                        parent = Bone(Fingers[si * 5 + f, ph], parent, FingerPos(s, f, ph));
                    var tip = new GameObject(parent.name + "_End").transform; // first child = finger direction
                    tip.SetParent(parent, false);
                    tip.position = FingerPos(s, f, 3);
                    skeleton.Add(tip);
                }
                var ul = Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, hips, new Vector3(s * 0.1f, 0.90f, 0f));
                var ll = Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, ul, new Vector3(s * 0.1f, 0.49f, 0f));
                var ft = Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, ll, new Vector3(s * 0.1f, 0.08f, 0f));
                Bone(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes, ft, new Vector3(s * 0.1f, 0.02f, 0.12f));
            }

            // ---- body shapes ----
            int n = 0;
            Material skin = Mat(look.skin), top = Mat(look.top), pants = Mat(look.pants), shoes = Mat(look.shoes),
                     hair = Mat(look.hair), hat = Mat(look.hat), accent = Mat(look.accent), dark = Mat(new Color(0.05f, 0.05f, 0.07f));

            GameObject Shape(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
            {
                var go = GameObject.CreatePrimitive(t);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.name = $"{parent.name}_Shape{n++}";
                go.transform.SetParent(parent, true);
                go.transform.position = pos;
                go.transform.rotation = rot ?? Quaternion.identity;
                go.transform.localScale = scale;
                go.GetComponent<Renderer>().sharedMaterial = m;
                return go;
            }
            void Seg(Transform parent, Vector3 a, Vector3 b, float r, Material m) =>
                Shape(PrimitiveType.Capsule, parent, (a + b) * 0.5f, new Vector3(r * 2f, (b - a).magnitude * 0.5f, r * 2f), m,
                      Quaternion.FromToRotation(Vector3.up, b - a));

            Shape(PrimitiveType.Cube, hips, new Vector3(0f, 0.93f, 0f), new Vector3(0.30f, 0.16f, 0.19f), pants);
            Seg(spine, new Vector3(0f, 1.0f, 0f), new Vector3(0f, 1.2f, 0f), 0.13f, top);
            Shape(PrimitiveType.Cube, chest, new Vector3(0f, 1.32f, 0f), new Vector3(0.36f, 0.24f, 0.21f), top);
            Shape(PrimitiveType.Cube, chest, new Vector3(0f, 1.33f, 0.108f), new Vector3(0.12f, 0.08f, 0.01f), accent); // front badge
            Seg(neck, new Vector3(0f, 1.43f, 0f), new Vector3(0f, 1.56f, 0f), 0.05f, skin);

            Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.65f, 0.01f), new Vector3(0.19f, 0.23f, 0.21f), skin);
            Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.69f, -0.025f), new Vector3(0.20f, 0.20f, 0.20f), hair);
            foreach (var s in sides) Shape(PrimitiveType.Sphere, head, new Vector3(s * 0.042f, 1.665f, 0.105f), Vector3.one * 0.032f, dark);
            Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.635f, 0.118f), new Vector3(0.025f, 0.035f, 0.03f), skin);
            if (look.cap)
            {
                Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.735f, 0f), new Vector3(0.212f, 0.13f, 0.222f), hat);
                Shape(PrimitiveType.Cube, head, new Vector3(0f, 1.72f, 0.12f), new Vector3(0.17f, 0.012f, 0.11f), hat);
            }
            else
            {
                Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.73f, -0.005f), new Vector3(0.215f, 0.15f, 0.225f), hat);
                Shape(PrimitiveType.Sphere, head, new Vector3(0f, 1.81f, 0f), Vector3.one * 0.05f, accent);
            }

            for (int si = 0; si < 2; si++)
            {
                float s = sides[si];
                bool left = si == 0;
                var sh = bones[left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder];
                var ua = bones[left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm];
                var la = bones[left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm];
                var hand = bones[left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand];
                Shape(PrimitiveType.Sphere, sh, new Vector3(s * 0.17f, 1.40f, 0f), Vector3.one * 0.13f, top);
                Seg(ua, ua.position, la.position, 0.055f, top);
                Seg(la, la.position, hand.position, 0.043f, skin);
                Shape(PrimitiveType.Cube, hand, new Vector3(s * 0.755f, 1.40f, 0f), new Vector3(0.09f, 0.028f, 0.085f), skin);
                for (int f = 0; f < 5; f++)
                    for (int ph = 0; ph < 3; ph++)
                        Seg(bones[Fingers[si * 5 + f, ph]], FingerPos(s, f, ph), FingerPos(s, f, ph + 1), f == 0 ? 0.011f : 0.0095f, skin);

                var ul = bones[left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg];
                var ll = bones[left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg];
                var ft = bones[left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot];
                Seg(ul, ul.position, ll.position, 0.07f, pants);
                Seg(ll, ll.position, ft.position + Vector3.up * 0.03f, 0.055f, pants);
                Shape(PrimitiveType.Cube, ft, new Vector3(s * 0.1f, 0.045f, 0.05f), new Vector3(0.11f, 0.09f, 0.27f), shoes);
                Shape(PrimitiveType.Cube, ft, new Vector3(s * 0.1f, 0.008f, 0.05f), new Vector3(0.115f, 0.016f, 0.275f), accent);
            }

            // ---- Unity Humanoid avatar ----
            var human = new List<HumanBone>();
            foreach (var kv in bones)
                human.Add(new HumanBone { boneName = kv.Value.name, humanName = HumanTrait.BoneName[(int)kv.Key], limit = new HumanLimit { useDefaultValues = true } });
            var skel = new List<SkeletonBone>();
            foreach (var t in skeleton)
                skel.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
            var desc = new HumanDescription
            {
                human = human.ToArray(), skeleton = skel.ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(root, desc);
            avatar.name = look.name + "Avatar";
            if (!avatar.isValid || !avatar.isHuman)
                Debug.LogError($"[SkateRace] Could not build a humanoid avatar for {look.name}");

            var avatarPath = $"{Dir}/{look.name}Avatar.asset";
            AssetDatabase.DeleteAsset(avatarPath);
            AssetDatabase.CreateAsset(avatar, avatarPath);
            root.AddComponent<Animator>().avatar = avatar;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/{look.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Vector3 FingerPos(float s, int f, int joint)
        {
            if (f == 0) return new Vector3(s * FingerX[0, joint], ThumbY[joint], ThumbZ[joint]);
            return new Vector3(s * FingerX[f, joint], 1.40f, FingerZ[f]);
        }

        static Material Mat(Color c)
        {
            var path = $"{Dir}/Materials/M_{ColorUtility.ToHtmlStringRGB(c)}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Standard")) { color = c };
            m.SetFloat("_Glossiness", 0.25f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Unlit material for the solo mirror's screen.</summary>
        public static Material MirrorMaterial()
        {
            Directory.CreateDirectory(Dir + "/Materials");
            var path = $"{Dir}/Materials/M_Mirror.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Unlit/Texture"));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
