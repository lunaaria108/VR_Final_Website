using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// One racer (spawned per connected player). The owner simulates its own movement from
    /// the gestures and publishes a <see cref="SkaterPose"/>; everyone else just draws it.
    /// Throws are checked by the host so both players agree on hits.
    /// </summary>
    public class Skater : NetworkBehaviour
    {
        public static readonly List<Skater> All = new List<Skater>();
        public static Skater Local { get; private set; }

        public NetworkVariable<byte> Side = new NetworkVariable<byte>(0);
        public NetworkVariable<SkaterPose> Pose = new NetworkVariable<SkaterPose>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public SkaterAvatar avatar;

        // ---- owner simulation ----
        float _distance, _x, _speed, _lift;
        int _lane = 1;
        float _instantBoostUntil, _storedBoostUntil, _gooUntil, _zapUntil, _stumbleUntil, _jumpStart = -10f;
        bool _finishReported;
        int _nextItem;
        float _offBoardSince = -1f;
        PowerUpWheel _wheel;
        MouthDriver _mouth;
        readonly KinectBodyFill _bodyFill = new KinectBodyFill();

        public int StoredBoosts { get; private set; }
        public PowerUpWheel Wheel => _wheel;
        public float Distance => IsOwner ? _distance : Pose.Value.Distance;
        public float Speed => IsOwner ? _speed : Pose.Value.Speed;
        public int LocalLane => IsOwner ? _lane : LaneFromX(Side.Value, Pose.Value.X);

        // ---- remote smoothing ----
        float _shownDistance, _shownX;

        public static int LaneFromX(int side, float x)
        {
            int best = 1; float bestD = float.MaxValue;
            for (int l = 0; l < TrackLayout.LanesPerPlayer; l++)
            {
                float d = Mathf.Abs(TrackLayout.LaneX(side, l) - x);
                if (d < bestD) { bestD = d; best = l; }
            }
            return best;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer)
            {
                bool zeroTaken = false;
                foreach (var s in All) if (s != this && s.Side.Value == 0) zeroTaken = true;
                Side.Value = (byte)(zeroTaken ? 1 : 0);
                RaceManager.Instance?.ServerOnSkaterSpawned(this);
            }
            if (avatar != null)
            {
                avatar.Setup(IsOwner, Side.Value);
                Side.OnValueChanged += (_, s) => avatar.Setup(IsOwner, s); // other player = other avatar
            }

            if (IsOwner)
            {
                Local = this;
                ResetRaceState();
                _wheel = gameObject.AddComponent<PowerUpWheel>();
                _mouth = gameObject.AddComponent<MouthDriver>();
                _mouth.useMicrophone = true;
                GameFlow.Instance.AttachLocalSkater(this);
                _wheel.rig = GameFlow.Instance.Rig;
                _wheel.gestures = GameFlow.Instance.Gestures;
                _wheel.skaterRoot = transform;
                _wheel.OnThrow = t => { ThrowRpc(t); GameFlow.Instance.Hud.Flash($"Threw {PowerUpInfo.NameOf(t)}!"); };
            }
            else
            {
                _shownDistance = Pose.Value.Distance;
                _shownX = Pose.Value.X;
            }
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (IsOwner)
            {
                if (Local == this) Local = null;
                GameFlow.Instance?.DetachLocalSkater(this);
            }
        }

        public void ResetRaceState()
        {
            _distance = 0f; _speed = 0f; _lift = 0f; _lane = 1;
            _x = TrackLayout.LaneX(Side.Value, _lane);
            _instantBoostUntil = _storedBoostUntil = _gooUntil = _zapUntil = _stumbleUntil = 0f;
            _jumpStart = -10f; _finishReported = false; _nextItem = 0; StoredBoosts = 0;
            transform.position = new Vector3(_x, 0f, 0f);
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) OwnerUpdate(); else RemoteUpdate();
        }

        // =====================================================================
        //  Owner
        // =====================================================================
        void OwnerUpdate()
        {
            var gf = GameFlow.Instance;
            var g = gf.Gestures;
            var rm = RaceManager.Instance;
            float t = Time.time, dt = Time.deltaTime;
            int side = Side.Value;
            bool racing = rm != null && rm.Phase.Value == RacePhase.Racing;
            bool jumping = t - _jumpStart < Tuning.JumpTime;

            if (racing && !jumping && g.LaneChange != 0)
                _lane = Mathf.Clamp(_lane + g.LaneChange, 0, TrackLayout.LanesPerPlayer - 1); // never into the partner's lanes

            if (racing && !jumping && g.JumpTriggered) { _jumpStart = t; jumping = true; }

            if (racing && g.StoredBoostTriggered)
            {
                if (StoredBoosts > 0) { StoredBoosts--; _storedBoostUntil = t + Tuning.StoredBoostTime; gf.Hud.Flash("STORED BOOST!"); }
                else gf.Hud.Flash("No stored speed yet");
            }

            if (g.HipDoubleTapTriggered && !gf.MenuOpen)
            {
                if (_wheel.Items.Count > 0) _wheel.Toggle();
                else gf.Hud.Flash("No power-ups to throw yet");
            }

            // ---- speed ----
            bool offBoard = g.OffBoard;
            float mult = 1f;
            if (t < _instantBoostUntil) mult = Mathf.Max(mult, Tuning.InstantBoostMult);
            if (t < _storedBoostUntil) mult = Mathf.Max(mult, Tuning.StoredBoostMult);
            bool boosting = mult > 1f;
            if (t < _gooUntil) mult *= Tuning.GooMult;
            float target = racing ? Tuning.BaseSpeed * mult : 0f;
            if (offBoard || t < _zapUntil) target = 0f;              // brakes on
            if (t < _stumbleUntil) target = Mathf.Min(target, _speed); // no speeding up while stumbling
            float rate = target > _speed ? Tuning.Accel * (boosting ? 2.5f : 1f) : Tuning.Decel;
            _speed = Mathf.MoveTowards(_speed, target, rate * dt);

            float prevZ = _distance;
            _distance += _speed * dt;
            _x = Mathf.MoveTowards(_x, TrackLayout.LaneX(side, _lane), Tuning.LaneSwitchSpeed * dt);
            float jt = (t - _jumpStart) / Tuning.JumpTime;
            _lift = jt >= 0f && jt < 1f ? 4f * Tuning.JumpHeight * jt * (1f - jt) : 0f;
            transform.position = new Vector3(_x, _lift, _distance);

            if (racing) CheckItems(prevZ, _distance, side, g, jumping);

            if (racing && !_finishReported && _distance >= TrackLayout.RaceLength)
            {
                _finishReported = true;
                ReportFinishRpc();
            }

            // optional: stepping off the board for too long forfeits (0 = never)
            if (racing && offBoard)
            {
                if (_offBoardSince < 0f) _offBoardSince = t;
                if (gf.offBoardForfeitSeconds > 0f && t - _offBoardSince > gf.offBoardForfeitSeconds) { ForfeitRpc(); _offBoardSince = float.MaxValue; }
            }
            else _offBoardSince = -1f;

            // ---- publish pose ----
            var rig = gf.Rig;
            var p = new SkaterPose
            {
                Distance = _distance, X = _x, Lift = _lift, Speed = _speed,
                Height = gf.Calib.standingHeadHeight,
                Head = transform.InverseTransformPoint(rig.Head.position),
                HeadRot = Quaternion.Inverse(transform.rotation) * rig.Head.rotation,
                LHand = transform.InverseTransformPoint(rig.Hand(0).position),
                RHand = transform.InverseTransformPoint(rig.Hand(1).position),
                LHandRot = Quaternion.Inverse(transform.rotation) * rig.Hand(0).rotation,
                RHandRot = Quaternion.Inverse(transform.rotation) * rig.Hand(1).rotation,
                GrabL = (byte)(Mathf.Clamp01(g.GrabStrength(0)) * 255f),
                GrabR = (byte)(Mathf.Clamp01(g.GrabStrength(1)) * 255f),
                Mouth = (byte)(Mathf.Clamp01(_mouth != null ? _mouth.Value : 0f) * 255f),
                Stance = (byte)gf.Calib.stance,
                Flags = (g.Ducking ? PoseFlags.Ducking : 0) | (offBoard ? PoseFlags.OffBoard : 0) |
                        (t < _stumbleUntil ? PoseFlags.Stumbling : 0) | (boosting ? PoseFlags.Boosting : 0) |
                        (jumping ? PoseFlags.Jumping : 0) | (t < _gooUntil ? PoseFlags.Slowed : 0),
            };
            // Kinect fills in hips / knees / elbows / torso (and a hand the Quest lost); it never replaces the Quest.
            _bodyFill.Fill(gf.Sensors != null ? gf.Sensors.Current : null, g.BodyConnected && !offBoard, gf.Calib.kinectUp, ref p, dt);
            bool lOk = rig.HandTracked(0), rOk = rig.HandTracked(1);
            if (p.BodyW > 0 && (!lOk || !rOk))
            {
                var turn = Quaternion.Euler(0f, Calibration.StanceYaw(gf.Calib.stance), 0f);
                Vector3 hc = KinectBodyFill.HeadCenter(p.Head, p.HeadRot);
                if (!lOk) { p.LHand = hc + turn * p.KWristL; p.LHandRot = turn; p.GrabL = 0; lOk = true; }
                if (!rOk) { p.RHand = hc + turn * p.KWristR; p.RHandRot = turn; p.GrabR = 0; rOk = true; }
            }
            if (!lOk) p.Flags |= PoseFlags.LeftHandLost;
            if (!rOk) p.Flags |= PoseFlags.RightHandLost;

            Pose.Value = p;
            if (avatar != null) avatar.Drive(p, lOk, rOk);
        }

        void CheckItems(float prevZ, float curZ, int side, GestureDetector g, bool jumping)
        {
            var track = TrackSpawner.Instance;
            if (track == null) return;
            var items = track.ItemsForSide(side);
            while (_nextItem < items.Count && items[_nextItem].Z < prevZ - 3f) _nextItem++;

            var rig = GameFlow.Instance.Rig;
            float headX = _x + g.Dodge;
            float torsoX = _x + g.Dodge * 0.6f;
            for (int i = _nextItem; i < items.Count && items[i].Z <= curZ + 1.5f; i++)
            {
                var it = items[i];
                if (it.Used) continue;
                bool crossed = it.Z > prevZ && it.Z <= curZ;
                bool boardInLane = Mathf.Abs(_x - it.CenterX) < TrackLayout.LaneWidth * 0.5f;
                switch (it.Kind)
                {
                    case ItemKind.LowBarrier: if (crossed && boardInLane && !jumping) Hit(it, "Jump!"); break;
                    case ItemKind.HighBar: if (crossed && boardInLane && !g.Ducking) Hit(it, "Duck!"); break;
                    case ItemKind.Block: if (crossed && boardInLane) Hit(it, "Change lane!"); break;
                    case ItemKind.SideSwing:
                        // you must lean your body at least 12 cm to the free side of the lane
                        if (crossed && boardInLane && (headX - it.CenterX) * it.HalfSide > -0.12f) Hit(it, "Lean away!");
                        break;
                    case ItemKind.Pickup:
                        Vector3 pos = it.PickupWorldPos;
                        bool body = crossed && (it.HalfSide == 0
                            ? Mathf.Abs(torsoX - pos.x) < 0.55f
                            : Mathf.Abs(headX - pos.x) < 0.3f);
                        bool grabbed = false;
                        if (!body && Mathf.Abs(it.Z - curZ) < 1.2f)
                            for (int h = 0; h < 2 && !grabbed; h++)
                                grabbed = rig.HandTracked(h) && g.GrabStrength(h) > 0.6f &&
                                          Vector3.Distance(rig.Hand(h).position, it.Visual != null ? it.Visual.transform.position : pos) < 0.35f;
                        if (body || grabbed) Collect(it);
                        break;
                }
            }
        }

        void Hit(TrackItem it, string hint)
        {
            it.Used = true;
            _speed *= Tuning.HitSpeedKeep;
            _stumbleUntil = Time.time + Tuning.StumbleTime;
            GameFlow.Instance.Hud.Flash("Ouch! " + hint);
        }

        void Collect(TrackItem it)
        {
            TrackSpawner.Instance.MarkUsed(it.Id);
            PickupTakenRpc(it.Id);
            var hud = GameFlow.Instance.Hud;
            switch (it.Power)
            {
                case PowerUpType.SpeedInstant:
                    _instantBoostUntil = Time.time + Tuning.InstantBoostTime;
                    hud.Flash("SPEED!");
                    break;
                case PowerUpType.SpeedStored:
                    if (StoredBoosts < Tuning.MaxStoredBoosts) { StoredBoosts++; hud.Flash("Stored speed +1 (double-tap left foot)"); }
                    else hud.Flash("Stored speed full");
                    break;
                default:
                    hud.Flash(_wheel.TryAdd(it.Power) ? $"Got {PowerUpInfo.NameOf(it.Power)} (double-tap hip)" : "Power-up bag full");
                    break;
            }
        }

        // =====================================================================
        //  Remote
        // =====================================================================
        void RemoteUpdate()
        {
            var p = Pose.Value;
            float dt = Time.deltaTime;
            _shownDistance += p.Speed * dt;
            _shownDistance = Mathf.Abs(_shownDistance - p.Distance) > 5f ? p.Distance : Mathf.Lerp(_shownDistance, p.Distance, 6f * dt);
            _shownX = Mathf.Lerp(_shownX, p.X, 12f * dt);
            transform.position = new Vector3(_shownX, p.Lift, _shownDistance);
            if (avatar != null) avatar.Drive(p, (p.Flags & PoseFlags.LeftHandLost) == 0, (p.Flags & PoseFlags.RightHandLost) == 0);
        }

        // =====================================================================
        //  RPCs
        // =====================================================================
        [Rpc(SendTo.Everyone)]
        void PickupTakenRpc(int itemId) => TrackSpawner.Instance?.MarkUsed(itemId);

        [Rpc(SendTo.Server)]
        void ReportFinishRpc() => RaceManager.Instance?.ServerFinish(Side.Value);

        [Rpc(SendTo.Server)]
        public void ForfeitRpc() => RaceManager.Instance?.ServerForfeit(Side.Value);

        [Rpc(SendTo.Owner)]
        public void ResumeRpc(float distance)
        {
            _distance = distance;
            GameFlow.Instance.Hud.Flash("Reconnected – keep going!");
        }

        [Rpc(SendTo.Owner)]
        public void ResetForRaceRpc() { ResetRaceState(); _wheel?.Close(); _wheel?.Items.Clear(); }

        [Rpc(SendTo.Server)]
        void ThrowRpc(PowerUpType type)
        {
            Skater target = null;
            foreach (var s in All) if (s != this && s.IsSpawned) target = s;
            int targetSide = 1 - Side.Value;
            int targetLane = 1;
            float targetDist = Pose.Value.Distance + 15f;
            if (target != null)
            {
                targetLane = LaneFromX(target.Side.Value, target.Pose.Value.X);
                targetDist = target.Pose.Value.Distance + target.Pose.Value.Speed * Tuning.ThrowFlightTime;
            }
            ThrowVisualRpc(type, (byte)targetSide, (byte)targetLane, targetDist);
            if (target != null) StartCoroutine(ResolveThrow(target, type, targetLane));
        }

        IEnumerator ResolveThrow(Skater target, PowerUpType type, int lane)
        {
            yield return new WaitForSeconds(Tuning.ThrowFlightTime);
            if (target == null || !target.IsSpawned) yield break;
            bool hit = LaneFromX(target.Side.Value, target.Pose.Value.X) == lane; // they can dodge by changing lane
            if (hit) target.HitByRpc(type);
            ThrowResultRpc(hit);
        }

        [Rpc(SendTo.Everyone)]
        void ThrowVisualRpc(PowerUpType type, byte targetSide, byte targetLane, float targetDist)
        {
            Vector3 from = transform.position + Vector3.up * 1.2f;
            Vector3 to = new Vector3(TrackLayout.LaneX(targetSide, targetLane), 1f, targetDist);
            ProjectileVisual.Launch(type, from, to, Tuning.ThrowFlightTime);
        }

        [Rpc(SendTo.Owner)]
        void ThrowResultRpc(bool hit) => GameFlow.Instance.Hud.Flash(hit ? "Direct hit!" : "They dodged it!");

        [Rpc(SendTo.Owner)]
        public void HitByRpc(PowerUpType type)
        {
            float t = Time.time;
            if (type == PowerUpType.Goo) { _gooUntil = t + Tuning.GooTime; GameFlow.Instance.Hud.Flash("Gooed! Slowed down"); }
            else if (type == PowerUpType.Zap) { _zapUntil = t + Tuning.ZapTime; _stumbleUntil = t + Tuning.ZapTime; GameFlow.Instance.Hud.Flash("Zapped!"); }
        }
    }
}
