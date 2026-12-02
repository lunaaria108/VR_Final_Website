using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// Shows a skater's body. Player A (left half of the track) uses <see cref="avatarPrefab"/>,
    /// player B uses <see cref="avatarPrefabB"/> (falls back to A's). Any humanoid works:
    /// a VRoid .vrm, or the generated test skaters. With nothing assigned a simple placeholder
    /// body is used.
    /// In a SOLO run a mirror floats ahead-left of you so you can watch your own body follow you.
    /// Runs late so it overrides anything else that touched the bones this frame.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public class SkaterAvatar : MonoBehaviour
    {
        [Tooltip("Player A's avatar (VRoid / VRM or any Unity humanoid prefab). Empty = placeholder body.")]
        public GameObject avatarPrefab;
        [Tooltip("Player B's avatar. Empty = same as player A.")]
        public GameObject avatarPrefabB;
        [Tooltip("Tweak if the avatar's hands look twisted compared to your real hands")]
        public Vector3 leftHandEuler, rightHandEuler;
        [Range(0f, 1f), Tooltip("How much the Kinect fills in hips / knees / elbows / torso. 0 = headset only.")]
        public float kinectWeight = 0.85f;

        [Header("Solo mirror")]
        public bool mirrorInSolo = true;
        [Tooltip("Unlit/Texture material (set by SkateRace > Build Test Scene)")]
        public Material mirrorMaterial;
        [Tooltip("Where the mirror floats, relative to you (x = right, y = up, z = ahead)")]
        public Vector3 mirrorOffset = new Vector3(-1.5f, 1.45f, 3.2f);

        const int FirstPersonLayer = 30; // your own headless body: hidden from the mirror camera
        const int MirrorTwinLayer = 31;  // full body copy: only the mirror camera sees it

        Body _main, _twin;
        MouthTarget _mouth;
        SkaterPose _pose;
        bool _has, _leftTracked, _rightTracked;
        Transform _outline;  // marks the real Wii board
        bool _built, _isLocal;
        int _side = -1;
        Camera _mirrorCam;
        GameObject _mirrorRoot;
        RenderTexture _mirrorRT;
        readonly Camera[] _camBuf = new Camera[8];

        /// <summary>One posed body (the one you see, or the mirror copy).</summary>
        class Body
        {
            public Transform Frame;
            public HumanoidPoseDriver Humanoid;
            public PlaceholderBody Placeholder;
            public GameObject Model;
        }

        public void Setup(bool isLocalPlayer, int side)
        {
            if (_built && side == _side && isLocalPlayer == _isLocal) return;
            Teardown();
            _built = true;
            _isLocal = isLocalPlayer;
            _side = side;
            _outline = transform.Find("Skateboard/RealBoardOutline");

            var prefab = side == 1 && avatarPrefabB != null ? avatarPrefabB : avatarPrefab;
            bool mirror = isLocalPlayer && mirrorInSolo && RaceManager.SoloRequested && mirrorMaterial != null;

            _main = MakeBody(prefab, "AvatarFrame", hideHead: isLocalPlayer);
            if (_main.Model != null) _mouth = MouthTarget.Find(_main.Model);
            if (mirror)
            {
                _twin = MakeBody(prefab, "MirrorTwin", hideHead: false);
                SetLayer(_main.Frame.gameObject, FirstPersonLayer);
                SetLayer(_twin.Frame.gameObject, MirrorTwinLayer);
                BuildMirror();
            }
        }

        Body MakeBody(GameObject prefab, string name, bool hideHead)
        {
            var b = new Body { Frame = new GameObject(name).transform };
            b.Frame.SetParent(transform, false);
            if (prefab != null)
            {
                var go = Instantiate(prefab, b.Frame);
                go.name = "Avatar";
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                var anim = go.GetComponentInChildren<Animator>();
                if (anim != null && anim.isHuman)
                {
                    anim.runtimeAnimatorController = null; // we pose the bones ourselves
                    b.Humanoid = new HumanoidPoseDriver(anim, b.Frame) { hideHead = hideHead };
                    b.Model = go;
                }
                else
                {
                    Debug.LogWarning("[SkaterAvatar] avatar prefab has no humanoid Animator – using placeholder. " +
                                     "Set the model's Rig to Humanoid (VRM imports are humanoid already).");
                    Destroy(go);
                }
            }
            if (b.Humanoid == null) b.Placeholder = new PlaceholderBody(b.Frame, hideHead);
            return b;
        }

        void Teardown()
        {
            if (_main != null && _main.Frame != null) Destroy(_main.Frame.gameObject);
            if (_twin != null && _twin.Frame != null) Destroy(_twin.Frame.gameObject);
            if (_mirrorRoot != null) Destroy(_mirrorRoot);
            if (_mirrorRT != null) { _mirrorRT.Release(); Destroy(_mirrorRT); }
            _main = _twin = null; _mouth = null; _mirrorCam = null;
        }

        void OnDestroy() => Teardown();

        void BuildMirror()
        {
            _mirrorRoot = new GameObject("SoloMirror");
            _mirrorRoot.transform.SetParent(transform, false);
            Vector3 eye = new Vector3(0f, 1.6f, 0f);
            Vector3 at = mirrorOffset;

            _mirrorRT = new RenderTexture(384, 512, 16) { name = "SoloMirrorRT" };
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "MirrorGlass";
            quad.transform.SetParent(_mirrorRoot.transform, false);
            quad.transform.localPosition = at;
            quad.transform.localRotation = Quaternion.LookRotation(at - eye); // faces you
            quad.transform.localScale = new Vector3(1.2f, 1.6f, 1f);
            var mat = new Material(mirrorMaterial) { mainTexture = _mirrorRT };
            mat.mainTextureScale = new Vector2(-1f, 1f); // flip left/right like a real mirror
            mat.mainTextureOffset = new Vector2(1f, 0f);
            quad.GetComponent<Renderer>().sharedMaterial = mat;

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(frame.GetComponent<Collider>());
            frame.name = "MirrorFrame";
            frame.transform.SetParent(quad.transform, false);
            frame.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            frame.transform.localScale = new Vector3(1.08f, 1.06f, 0.02f);

            var camGo = new GameObject("MirrorCamera");
            camGo.transform.SetParent(_mirrorRoot.transform, false);
            camGo.transform.localPosition = at + (at - eye).normalized * -0.05f;
            camGo.transform.LookAt(transform.TransformPoint(new Vector3(0f, 0.95f, 0f)));
            _mirrorCam = camGo.AddComponent<Camera>();
            _mirrorCam.stereoTargetEye = StereoTargetEyeMask.None;
            _mirrorCam.targetTexture = _mirrorRT;
            _mirrorCam.fieldOfView = 42f;
            _mirrorCam.nearClipPlane = 0.1f;
            _mirrorCam.farClipPlane = 60f;
            _mirrorCam.cullingMask = ~(1 << FirstPersonLayer);
        }

        static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        public void Drive(SkaterPose p, bool leftTracked, bool rightTracked)
        {
            _pose = p;
            _leftTracked = leftTracked;
            _rightTracked = rightTracked;
            _has = true;
        }

        void LateUpdate()
        {
            if (!_has || _main == null) return;
            var p = _pose;

            // Turn the body to the rider's stance; the pose arrives relative to the track, so
            // convert it into the body's frame. (Kinect data is already in the body's frame.)
            var stance = (Calibration.Stance)p.Stance;
            var turn = Quaternion.Euler(0f, Calibration.StanceYaw(stance), 0f);
            if (_outline != null) _outline.localRotation = stance == Calibration.Stance.Forward ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
            var inv = Quaternion.Inverse(turn);
            p.Head = inv * p.Head; p.HeadRot = inv * p.HeadRot;
            p.LHand = inv * p.LHand; p.LHandRot = inv * p.LHandRot;
            p.RHand = inv * p.RHand; p.RHandRot = inv * p.RHandRot;

            // Off the board: the avatar stays standing on the board instead of following you.
            if ((p.Flags & PoseFlags.OffBoard) != 0)
            {
                p.Head = new Vector3(0f, p.Height, 0f);
                p.HeadRot = inv; // still looking down the track
                p.BodyW = 0;
                _leftTracked = _rightTracked = false;
            }
            if (!_leftTracked) { p.LHand = new Vector3(-0.25f, p.Head.y * 0.55f, 0.05f); p.LHandRot = Quaternion.identity; p.GrabL = 0; }
            if (!_rightTracked) { p.RHand = new Vector3(0.25f, p.Head.y * 0.55f, 0.05f); p.RHandRot = Quaternion.identity; p.GrabR = 0; }

            Pose(_main, turn, p);
            if (_twin != null)
            {
                Pose(_twin, turn, p);
                // only the mirror camera may see the full-body copy
                int n = Camera.GetAllCameras(_camBuf);
                for (int i = 0; i < n && i < _camBuf.Length; i++)
                    if (_camBuf[i] != _mirrorCam) _camBuf[i].cullingMask &= ~(1 << MirrorTwinLayer);
            }
            _mouth?.Set(p.Mouth / 255f);
        }

        void Pose(Body b, Quaternion turn, SkaterPose p)
        {
            b.Frame.localRotation = turn;
            if (b.Humanoid != null)
            {
                b.Humanoid.leftHandEuler = leftHandEuler;
                b.Humanoid.rightHandEuler = rightHandEuler;
                b.Humanoid.kinectWeight = kinectWeight;
                b.Humanoid.Apply(p);
            }
            b.Placeholder?.Apply(p);
        }
    }

    /// <summary>Capsule-and-spheres body used until the real avatar is assigned.</summary>
    public class PlaceholderBody
    {
        readonly Transform _root, _head, _torso, _lh, _rh;

        public PlaceholderBody(Transform skater, bool hideHead)
        {
            _root = new GameObject("PlaceholderBody").transform;
            _root.SetParent(skater, false);
            _head = Prim(PrimitiveType.Sphere, 0.22f, new Color(1f, 0.85f, 0.7f));
            _head.gameObject.SetActive(!hideHead); // you don't see your own head
            _torso = Prim(PrimitiveType.Capsule, 1f, new Color(0.2f, 0.4f, 0.9f));
            _lh = Prim(PrimitiveType.Sphere, 0.09f, new Color(1f, 0.85f, 0.7f));
            _rh = Prim(PrimitiveType.Sphere, 0.09f, new Color(1f, 0.85f, 0.7f));
        }

        Transform Prim(PrimitiveType t, float s, Color c)
        {
            var go = GameObject.CreatePrimitive(t);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_root, false);
            go.transform.localScale = Vector3.one * s;
            go.GetComponent<Renderer>().material.color = c;
            return go.transform;
        }

        public void Apply(SkaterPose p)
        {
            _head.localPosition = p.Head;
            _head.localRotation = p.HeadRot;
            Vector3 neck = p.Head - Vector3.up * 0.2f;
            Vector3 hip = new Vector3(p.Head.x * 0.4f, Mathf.Max(0.5f, p.Height * 0.52f - (p.Height - p.Head.y) * 0.8f), p.Head.z * 0.4f);
            if (p.BodyW > 0) // Kinect knows where the hips really are
                hip = Vector3.Lerp(hip, KinectBodyFill.HeadCenter(p.Head, p.HeadRot) + p.KPelvis, p.BodyW / 255f);
            Vector3 mid = (neck + hip) * 0.5f;
            float len = Mathf.Max(0.2f, (neck - hip).magnitude);
            _torso.localPosition = mid;
            _torso.localRotation = Quaternion.FromToRotation(Vector3.up, neck - hip);
            _torso.localScale = new Vector3(0.32f, len * 0.5f + 0.15f, 0.22f);
            _lh.localPosition = p.LHand;
            _rh.localPosition = p.RHand;
            _lh.localScale = Vector3.one * Mathf.Lerp(0.1f, 0.07f, p.GrabL / 255f); // fist = smaller ball
            _rh.localScale = Vector3.one * Mathf.Lerp(0.1f, 0.07f, p.GrabR / 255f);
        }
    }
}
