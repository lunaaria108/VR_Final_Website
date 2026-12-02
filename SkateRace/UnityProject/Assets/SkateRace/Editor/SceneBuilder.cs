using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkateRace.EditorTools
{
    /// <summary>
    /// Menu: SkateRace > Build Test Scene. Creates everything needed to test the mechanics:
    /// prefabs (skater with skateboard, race manager), the network manager, both rigs
    /// (Quest + desk simulation), the sensor bridge client and the track. Safe to run again –
    /// it rebuilds the scene from scratch (your avatar choice is kept).
    /// </summary>
    public static class SceneBuilder
    {
        const string Root = "Assets/SkateRace";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/SkateRaceTest.unity";
        const string AvatarDir = Root + "/Avatars";

        [MenuItem("SkateRace/Build Test Scene", priority = 0)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(AvatarDir);

            var avatar = FindAvatar() ?? TestAvatarBuilder.GetOrBuild(TestAvatarBuilder.A);
            var avatarB = FindAvatarB() ?? TestAvatarBuilder.GetOrBuild(TestAvatarBuilder.B);
            var skaterPrefab = BuildSkaterPrefab(avatar, avatarB);
            var racePrefab = BuildRaceManagerPrefab();
            var prefabList = BuildPrefabList(skaterPrefab, racePrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.65f);

            new GameObject("Track").AddComponent<TrackSpawner>();

            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var utp = nmGo.AddComponent<UnityTransport>();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.PlayerPrefab = skaterPrefab;
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabList);
            nm.NetworkConfig.ConnectionApproval = true;

            var sensors = new GameObject("Sensors");
            var bridge = sensors.AddComponent<BridgeClient>();
            var keyboard = sensors.AddComponent<KeyboardSensorSimulator>();

            var gestures = new GameObject("Gestures").AddComponent<GestureDetector>();
            var hud = new GameObject("Hud").AddComponent<Hud>();

            var lobby = new GameObject("LobbyAnchor").transform;
            lobby.position = new Vector3(TrackLayout.LaneX(0, 1), 0f, -4f);

            var simRig = new GameObject("DeskSimRig").AddComponent<SimulatedRig>();
            var xrRig = BuildXRRig();

            var flowGo = new GameObject("GameFlow");
            var flow = flowGo.AddComponent<GameFlow>();
            flow.xrRig = xrRig;
            flow.simRig = simRig;
            flow.bridge = bridge;
            flow.keyboardSensors = keyboard;
            flow.gestures = gestures;
            flow.hud = hud;
            flow.lobbyAnchor = lobby;
            flow.raceManagerPrefab = racePrefab;

            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            PlayerSettings.Android.forceInternetPermission = true;
            if (PlayerSettings.productName == "UnityProject" || string.IsNullOrEmpty(PlayerSettings.productName))
                PlayerSettings.productName = "SkateRace";

            AssetDatabase.SaveAssets();
            string names = $"player A: {(avatar != null ? avatar.name : "placeholder")}, player B: {(avatarB != null ? avatarB.name : "placeholder")}";
            Debug.Log($"[SkateRace] Test scene built: {ScenePath}. Avatars – {names}");
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("SkateRace", "Test scene built.\n\nPress Play to try it at your desk (keyboard), or build to the Quest.\n\nAvatars – " + names, "OK");
        }

        [MenuItem("SkateRace/Use Selected Avatar (player A)", priority = 20)]
        public static void UseSelectedAvatar() => UseSelected(false);

        [MenuItem("SkateRace/Use Selected Avatar (player B)", priority = 21)]
        public static void UseSelectedAvatarB() => UseSelected(true);

        static void UseSelected(bool playerB)
        {
            var go = Selection.activeObject as GameObject;
            if (go == null || !IsHumanoid(go))
            {
                EditorUtility.DisplayDialog("SkateRace", "Select a humanoid avatar prefab (an imported .vrm) in the Project window first.", "OK");
                return;
            }
            var skater = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Skater.prefab");
            if (skater == null) { Build(); skater = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Skater.prefab"); }
            using (var scope = new PrefabUtility.EditPrefabContentsScope(PrefabDir + "/Skater.prefab"))
            {
                var sa = scope.prefabContentsRoot.GetComponent<SkaterAvatar>();
                if (playerB) sa.avatarPrefabB = go; else sa.avatarPrefab = go;
            }
            Debug.Log($"[SkateRace] Player {(playerB ? "B" : "A")} now uses avatar {go.name}");
        }

        /// <summary>
        /// Batch helper: puts Avatars/SkaterA.vrm on player A and Avatars/SkaterB.vrm on player B, then
        /// rebuilds the scene. (Same as selecting each and using Use Selected Avatar.)
        /// </summary>
        public static void UseVroidSkaters()
        {
            AssetDatabase.Refresh();
            var a = LoadHumanoid(AvatarDir + "/SkaterA.vrm");
            var b = LoadHumanoid(AvatarDir + "/SkaterB.vrm");
            Debug.Log($"[SkateRace] VRoid import – SkaterA: {(a != null ? "humanoid OK" : "MISSING / not humanoid")}, SkaterB: {(b != null ? "humanoid OK" : "MISSING / not humanoid")}");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Skater.prefab") == null) Build();
            using (var scope = new PrefabUtility.EditPrefabContentsScope(PrefabDir + "/Skater.prefab"))
            {
                var sa = scope.prefabContentsRoot.GetComponent<SkaterAvatar>();
                if (a != null) sa.avatarPrefab = a;
                if (b != null) sa.avatarPrefabB = b;
            }
            Build();
        }

        static GameObject LoadHumanoid(string path)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is GameObject go && go.transform.parent == null && IsHumanoid(go)) return go;
            return null;
        }

        static GameObject FindAvatarB()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Skater.prefab");
            var sa = existing != null ? existing.GetComponent<SkaterAvatar>() : null;
            return sa != null && sa.avatarPrefabB != null ? sa.avatarPrefabB : null;
        }

        static bool IsHumanoid(GameObject go)
        {
            var a = go.GetComponentInChildren<Animator>(true);
            return a != null && a.avatar != null && a.avatar.isHuman;
        }

        static GameObject FindAvatar()
        {
            // keep the current choice if there is one
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Skater.prefab");
            var sa = existing != null ? existing.GetComponent<SkaterAvatar>() : null;
            if (sa != null && sa.avatarPrefab != null) return sa.avatarPrefab;

            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { AvatarDir }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go != null && IsHumanoid(go)) return go;
            }
            return null;
        }

        static GameObject BuildSkaterPrefab(GameObject avatar, GameObject avatarB)
        {
            var root = new GameObject("Skater");
            root.AddComponent<NetworkObject>();
            var skater = root.AddComponent<Skater>();
            var av = root.AddComponent<SkaterAvatar>();
            av.avatarPrefab = avatar;
            av.avatarPrefabB = avatarB;
            av.mirrorMaterial = TestAvatarBuilder.MirrorMaterial();
            skater.avatar = av;

            // Placeholder skateboard: ~80 cm deck centred on the player (= centre of the Wii board).
            var board = new GameObject("Skateboard").transform;
            board.SetParent(root.transform, false);
            Part(PrimitiveType.Cube, board, new Vector3(0f, 0.1f, 0f), new Vector3(0.24f, 0.025f, 0.82f), new Color(0.85f, 0.3f, 0.25f));
            foreach (var x in new[] { -0.09f, 0.09f })
                foreach (var z in new[] { -0.28f, 0.28f })
                    Part(PrimitiveType.Cylinder, board, new Vector3(x, 0.035f, z), new Vector3(0.06f, 0.02f, 0.06f), Color.white, Quaternion.Euler(0f, 0f, 90f));
            // faint outline showing where the REAL Wii board is (51 x 31 cm) so you know where to land
            // (turned automatically to match the rider's stance – see SkaterAvatar)
            Part(PrimitiveType.Cube, board, new Vector3(0f, 0.005f, 0f), new Vector3(0.51f, 0.005f, 0.31f), new Color(1f, 1f, 1f)).name = "RealBoardOutline";

            var path = PrefabDir + "/Skater.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject Part(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Color c, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(t);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.transform.localRotation = rot ?? Quaternion.identity;
            var matPath = $"{PrefabDir}/Mat_{ColorUtility.ToHtmlStringRGB(c)}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(go.GetComponent<Renderer>().sharedMaterial) { color = c };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject BuildRaceManagerPrefab()
        {
            var go = new GameObject("RaceManager");
            go.AddComponent<NetworkObject>();
            go.AddComponent<RaceManager>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/RaceManager.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static NetworkPrefabsList BuildPrefabList(GameObject skater, GameObject race)
        {
            var path = PrefabDir + "/SkateRaceNetworkPrefabs.asset";
            AssetDatabase.DeleteAsset(path);
            var list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            list.Add(new NetworkPrefab { Prefab = skater });
            list.Add(new NetworkPrefab { Prefab = race });
            AssetDatabase.CreateAsset(list, path);
            return list;
        }

        static MetaXRRig BuildXRRig()
        {
            var go = new GameObject("QuestRig");
            var rig = go.AddComponent<MetaXRRig>();
#if SKATE_META_XR
            var guid = AssetDatabase.FindAssets("OVRCameraRig t:Prefab", new[] { "Packages/com.meta.xr.sdk.core" })
                .FirstOrDefault(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == "OVRCameraRig");
            if (guid == null)
            {
                Debug.LogError("[SkateRace] OVRCameraRig prefab not found in the Meta XR Core SDK package.");
                return rig;
            }
            var camPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            var cam = (GameObject)PrefabUtility.InstantiatePrefab(camPrefab);
            PrefabUtility.UnpackPrefabInstance(cam, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            cam.transform.SetParent(go.transform, false);
            rig.cameraRig = cam.GetComponent<OVRCameraRig>();

            var mgr = cam.GetComponent<OVRManager>();
            if (mgr == null) mgr = cam.AddComponent<OVRManager>();
            mgr.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;

            rig.leftHand = AddHand(rig.cameraRig, true);
            rig.rightHand = AddHand(rig.cameraRig, false);
#else
            Debug.LogWarning("[SkateRace] Meta XR Core SDK not installed – Quest rig is empty; desk simulation only.");
#endif
            return rig;
        }

#if SKATE_META_XR
        static OVRHand AddHand(OVRCameraRig camRig, bool left)
        {
            var anchor = left ? camRig.leftHandAnchor : camRig.rightHandAnchor;
            if (anchor == null)
            {
                var found = camRig.transform.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == (left ? "LeftHandAnchor" : "RightHandAnchor"));
                anchor = found;
            }
            if (anchor == null) { Debug.LogError("[SkateRace] hand anchor not found on OVRCameraRig"); return null; }
            var go = new GameObject(left ? "LeftOVRHand" : "RightOVRHand");
            go.transform.SetParent(anchor, false);
            var hand = go.AddComponent<OVRHand>();
            var so = new SerializedObject(hand);
            var prop = so.FindProperty("HandType");
            if (prop != null)
            {
                prop.intValue = (int)(left ? OVRHand.Hand.HandLeft : OVRHand.Hand.HandRight);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else Debug.LogWarning("[SkateRace] Could not set OVRHand.HandType – set it in the Inspector on " + go.name);
            return hand;
        }
#endif
    }
}
