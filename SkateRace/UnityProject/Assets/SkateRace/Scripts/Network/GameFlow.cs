using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

namespace SkateRace
{
    /// <summary>
    /// The glue: picks headset vs desk simulation, runs the lobby (calibration, solo / LAN /
    /// online race), the leave-race menu, and the heads-up text.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public static GameFlow Instance { get; private set; }

        [Header("Scene references (filled by SkateRace > Build Test Scene)")]
        public MetaXRRig xrRig;
        public SimulatedRig simRig;
        public BridgeClient bridge;
        public KeyboardSensorSimulator keyboardSensors;
        public GestureDetector gestures;
        public Hud hud;
        public Transform lobbyAnchor;
        public GameObject raceManagerPrefab;

        [Header("Testing")]
        [Tooltip("Use keyboard + monitor even if a headset is connected")]
        public bool forceDeskSimulation = false;
        [Tooltip("When no SensorBridge is found, fake the board/Kinect from the keyboard (desk/editor only)")]
        public bool keyboardSensorsWhenNoBridge = true;

        [Header("Network")]
        public ushort port = 7777;
        [Tooltip("LAN join address used when the bridge can't tell us player A's headset IP (e.g. two editors on one PC)")]
        public string lanHostFallback = "127.0.0.1";

        [Header("Rules")]
        [Tooltip("Seconds off the board before you automatically forfeit. 0 = never (you just brake).")]
        public float offBoardForfeitSeconds = 0f;
        [Tooltip("Tick if calibration reports regular when you ride goofy (or the other way round)")]
        public bool flipStanceDetection = false;

        public PlayerRig Rig { get; private set; }
        public SensorSource Sensors { get; private set; }
        public GestureDetector Gestures => gestures;
        public Hud Hud => hud;
        public Calibration Calib { get; private set; }
        public bool MenuOpen { get; private set; }

        bool _xr, _calibrating, _connecting;
        string _calibText = "", _netStatus = "";
        Text _lobbyText;

        void Awake()
        {
            Instance = this;
            _xr = !forceDeskSimulation && UnityEngine.XR.XRSettings.isDeviceActive;
            xrRig.gameObject.SetActive(_xr);
            simRig.gameObject.SetActive(!_xr);
            Rig = _xr ? (PlayerRig)xrRig : simRig;
            Calib = Calibration.Load();
            gestures.calib = Calib;
            gestures.rig = Rig;
            Sensors = bridge;
            gestures.sensors = Sensors;
        }

        void Start()
        {
            Rig.ApplyCenterOffset(Calib.headCenter, Calib.headYaw);
            ReturnRigToLobby();
            hud.AttachTo(Rig.Head);
            _lobbyText = WorldText.Create("LobbyPanel", lobbyAnchor, new Vector3(0f, 1.5f, 2.2f), Quaternion.identity,
                                          new Vector2(1.8f, 1.1f), 40, TextAnchor.UpperLeft, true);

            var nm = NetworkManager.Singleton;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = Approve;
            nm.OnServerStarted += SpawnRaceManager;
            nm.OnClientStopped += OnClientStopped;
        }

        void OnDestroy()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            nm.OnServerStarted -= SpawnRaceManager;
            nm.OnClientStopped -= OnClientStopped;
        }

        // ------------------------------------------------------------------ networking
        UnityTransport Transport => NetworkManager.Singleton.GetComponent<UnityTransport>();

        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse resp)
        {
            bool room = NetworkManager.Singleton.ConnectedClientsIds.Count < 2;
            resp.Approved = room;
            resp.CreatePlayerObject = room;
            if (!room) resp.Reason = "This race already has two players";
        }

        void SpawnRaceManager()
        {
            if (!NetworkManager.Singleton.IsServer || raceManagerPrefab == null) return;
            var go = Instantiate(raceManagerPrefab);
            go.GetComponent<NetworkObject>().Spawn();
        }

        void OnClientStopped(bool wasHost)
        {
            MenuOpen = false;
            ReturnRigToLobby();
            if (string.IsNullOrEmpty(_netStatus) || !_netStatus.StartsWith("Left")) _netStatus = "Disconnected from the race.";
        }

        void StartSolo()
        {
            RaceManager.SoloRequested = true;
            Transport.SetConnectionData("127.0.0.1", port);
            _netStatus = NetworkManager.Singleton.StartHost() ? "Solo test" : "Could not start solo test";
        }

        void StartLan()
        {
            RaceManager.SoloRequested = false;
            if (bridge.BridgeSlot == 0)
            {
                Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
                _netStatus = NetworkManager.Singleton.StartHost() ? "Hosting a LAN race – waiting for player B…" : "Could not host";
            }
            else
            {
                string ip = Sensors.Connected && Sensors.Current.HasPeer ? Sensors.Current.PeerAddress : lanHostFallback;
                Transport.SetConnectionData(ip, port);
                _netStatus = NetworkManager.Singleton.StartClient() ? $"Joining player A at {ip}…" : "Could not join";
            }
        }

        async void StartOnline()
        {
            RaceManager.SoloRequested = false;
            _connecting = true;
            _netStatus = "Finding an online race…";
            bool ok = await OnlineSession.QuickRaceAsync();
            _connecting = false;
            _netStatus = ok ? "Online race found" : "Online race failed: " + OnlineSession.LastError;
        }

        public void LeaveRace()
        {
            _netStatus = "Left the race.";
            OnlineSession.Leave();
            if (NetworkManager.Singleton.IsListening) NetworkManager.Singleton.Shutdown();
        }

        IEnumerator ForfeitThenLeave()
        {
            Skater.Local?.ForfeitRpc();
            yield return new WaitForSeconds(0.3f); // let the forfeit reach the host
            LeaveRace();
        }

        // ------------------------------------------------------------------ local skater
        public void AttachLocalSkater(Skater s)
        {
            Rig.AttachTo(s.transform);
            gestures.skaterRoot = s.transform;
        }

        public void DetachLocalSkater(Skater s)
        {
            gestures.skaterRoot = null;
            ReturnRigToLobby();
        }

        void ReturnRigToLobby()
        {
            if (Rig == null || lobbyAnchor == null) return;
            Rig.transform.SetParent(lobbyAnchor, false);
            Rig.transform.localPosition = Vector3.zero;
            Rig.transform.localRotation = Quaternion.identity;
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            bool useKeyboard = keyboardSensorsWhenNoBridge && !bridge.Connected && (!_xr || Application.isEditor);
            Sensors = useKeyboard ? (SensorSource)keyboardSensors : bridge;
            gestures.sensors = Sensors;

            var nm = NetworkManager.Singleton;
            bool inNet = nm != null && nm.IsListening;

            if (!_calibrating && Rig.ActionDown(RigAction.Menu)) MenuOpen = !MenuOpen;

            if (MenuOpen) HandleMenu(inNet);
            else if (!inNet) HandleLobby();
            else HandleRace();

            UpdateTexts(inNet);
        }

        void HandleLobby()
        {
            if (_calibrating || _connecting) return;
            if (Rig.ActionDown(RigAction.ToggleSlot)) bridge.BridgeSlot = 1 - bridge.BridgeSlot;
            else if (Rig.ActionDown(RigAction.Calibrate)) StartCoroutine(CalibrateRoutine());
            else if (Rig.ActionDown(RigAction.Solo)) StartSolo();
            else if (Rig.ActionDown(RigAction.Lan)) StartLan();
            else if (Rig.ActionDown(RigAction.Online)) StartOnline();
        }

        void HandleRace()
        {
            var rm = RaceManager.Instance;
            if (rm == null || rm.Phase.Value != RacePhase.Finished) return;
            if (Rig.ActionDown(RigAction.Confirm)) rm.RematchRpc();
            else if (Rig.ActionDown(RigAction.Cancel)) LeaveRace();
        }

        void HandleMenu(bool inNet)
        {
            if (Rig.ActionDown(RigAction.Confirm))
            {
                MenuOpen = false;
                if (inNet) StartCoroutine(ForfeitThenLeave());
                else Application.Quit();
            }
            else if (Rig.ActionDown(RigAction.Cancel)) MenuOpen = false;
        }

        // ------------------------------------------------------------------ calibration
        IEnumerator CalibrateRoutine()
        {
            _calibrating = true;
            var c = Calib;

            // 1) stand centred, looking down the track
            Vector3 headSum = Vector3.zero, fwdSum = Vector3.zero, spineSum = Vector3.zero; Vector2 copSum = Vector2.zero; float kgSum = 0f; int n = 0, nb = 0, ns = 0;
            yield return Countdown("Stand on the board the way you ride (sideways like a skater, or facing forward).\n" +
                                   "Stand tall, weight centred, and LOOK DOWN THE TRACK.\nHold still", 3f, () =>
            {
                headSum += Rig.HeadLocal; n++;
                fwdSum += Rig.Origin.InverseTransformDirection(Rig.Head.forward);
                if (gestures.BoardConnected) { copSum += Sensors.Current.CenterOfPressure; kgSum += Sensors.Current.TotalKg; nb++; }
                var k = Sensors.Current;
                if (gestures.BodyConnected && k.JointStates[(int)KJ.SpineBase] >= 2 && k.JointStates[(int)KJ.SpineShoulder] >= 2)
                { spineSum += (k.Joint(KJ.SpineShoulder) - k.Joint(KJ.SpineBase)).normalized; ns++; }
            });
            if (ns > 0 && Vector3.Angle(spineSum, Vector3.up) < 30f) c.kinectUp = spineSum.normalized;
            if (n > 0)
            {
                var h = headSum / n;
                c.standingHeadHeight = h.y;
                c.headCenter = new Vector2(h.x, h.z);
                c.headYaw = Mathf.Atan2(fwdSum.x, fwdSum.z) * Mathf.Rad2Deg;
            }
            bool board = nb > 0 && kgSum / nb > 10f;
            if (board) { c.copCenter = copSum / nb; c.bodyWeightKg = kgSum / nb; }

            if (board)
            {
                Vector2 lean = Vector2.zero; int nl = 0;
                const string leanPrompt = "Lean toward the RIGHT side of the track and hold\n<size=36>(toes or heels – whichever side points right)</size>";
                yield return Countdown(leanPrompt, 1f, null);
                yield return Countdown(leanPrompt, 1.5f, () => { lean += Sensors.Current.CenterOfPressure; nl++; });
                Vector2 right = nl > 0 ? lean / nl - c.copCenter : Vector2.zero;
                if (right.magnitude > 0.08f) c.copLeanRight = right;
                else hud.Flash("Lean was too small – kept the default", 3f);

                Vector2 foot = Vector2.zero; int nf = 0;
                yield return Countdown("Put your weight on your LEFT foot and hold", 1f, null);
                yield return Countdown("Put your weight on your LEFT foot and hold", 1.5f, () => { foot += Sensors.Current.CenterOfPressure; nf++; });
                Vector2 left = nf > 0 ? foot / nf - c.copCenter : Vector2.zero;
                if (left.magnitude > 0.08f) c.copLeftFoot = left;
                else hud.Flash("Left-foot shift was too small – kept the default", 3f);

                c.stance = Calibration.DetectStance(flipStanceDetection ? -c.copLeanRight : c.copLeanRight, c.copLeftFoot);
            }
            else hud.Flash("No board connected – only height was calibrated", 3f);

            c.Save();
            Rig.ApplyCenterOffset(c.headCenter, c.headYaw);
            _calibText = "";
            _calibrating = false;
            hud.Flash($"Calibrated: {StanceName(c.stance)}, height {c.standingHeadHeight:0.00} m, weight {c.bodyWeightKg:0} kg", 4f);
        }

        public static string StanceName(Calibration.Stance s) =>
            s == Calibration.Stance.Regular ? "regular stance (left foot front)" :
            s == Calibration.Stance.Goofy ? "goofy stance (right foot front)" : "facing forward";

        IEnumerator Countdown(string prompt, float seconds, System.Action sample)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                _calibText = $"{prompt}… {Mathf.CeilToInt(end - Time.time)}";
                sample?.Invoke();
                yield return null;
            }
        }

        // ------------------------------------------------------------------ text
        void UpdateTexts(bool inNet)
        {
            if (_lobbyText != null)
            {
                _lobbyText.canvas.gameObject.SetActive(!inNet);
                if (!inNet)
                    _lobbyText.text =
                        "<b>SKATE RACE – mechanics test</b>\n\n" +
                        Sensors.StatusText + "\n" +
                        $"Bridge slot: <b>{(bridge.BridgeSlot == 0 ? "A" : "B")}</b>   {StanceName(Calib.stance)}, height {Calib.standingHeadHeight:0.00} m, weight {Calib.bodyWeightKg:0} kg\n\n" +
                        Rig.ControlsHelp + "\n\n" +
                        "LAN race: the headset on slot A hosts, slot B joins it.\n" +
                        "Online race: finds any open race anywhere.\n\n" +
                        (_netStatus.Length > 0 ? "<color=#ffd050>" + _netStatus + "</color>" : "");
            }

            string big = "";
            var rm = RaceManager.Instance;
            var me = Skater.Local;
            if (MenuOpen)
                big = inNet ? "Leave the race?\nYour opponent wins.\n\n<size=40>Yes: A / right-hand pinch      No: B / left-hand pinch</size>"
                            : "Quit the game?\n\n<size=40>Yes: A / right-hand pinch      No: B / left-hand pinch</size>";
            else if (_calibrating) big = "<size=50>" + _calibText + "</size>";
            else if (inNet)
            {
                if (rm == null || me == null) big = "Connecting…";
                else switch (rm.Phase.Value)
                {
                    case RacePhase.Waiting: big = "Waiting for the other player…"; break;
                    case RacePhase.Countdown: big = Mathf.CeilToInt(rm.CountdownLeft).ToString(); break;
                    case RacePhase.Racing:
                        if (rm.RaceTime < 1f) big = "GO!";
                        else if (gestures.OffBoard) big = "BRAKING\n<size=40>Step back on the board</size>";
                        else if (rm.GraceLeft.Value > 0f) big = $"<size=45>Opponent disconnected – waiting {Mathf.CeilToInt(rm.GraceLeft.Value)} s</size>";
                        break;
                    case RacePhase.Finished:
                        int w = rm.WinnerSide.Value;
                        string head = w < 0 ? "Race over" : w == me.Side.Value ? "YOU WIN!" : "You lose";
                        string why = rm.Reason.Value == EndReason.Forfeit ? (w == me.Side.Value ? "\n<size=40>Your opponent left the race</size>" : "")
                                   : rm.Reason.Value == EndReason.Disconnect ? "\n<size=40>Your opponent disconnected</size>" : "";
                        big = head + why + "\n<size=36>A / right pinch = race again    B / left pinch = lobby</size>";
                        break;
                }
            }
            hud.SetBig(big);

            if (inNet && me != null && rm != null && rm.Phase.Value == RacePhase.Racing)
            {
                string gap = "";
                foreach (var s in Skater.All)
                    if (s != me) { float d = me.Distance - s.Distance; gap = d >= 0 ? $"  |  ahead by {d:0} m" : $"  |  behind by {-d:0} m"; }
                string warn = !gestures.BoardConnected ? "  |  <color=#ff6060>NO BOARD</color>" : "";
                hud.SetStats($"{me.Speed * 3.6f:0} km/h  |  {me.Distance:0}/{TrackLayout.RaceLength:0} m{gap}\n" +
                             $"Stored speed: {me.StoredBoosts}   Throwables: {(me.Wheel != null ? me.Wheel.Items.Count : 0)}{warn}");
            }
            else hud.SetStats("");
        }
    }
}
