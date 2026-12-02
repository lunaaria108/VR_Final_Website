using Unity.Netcode;
using UnityEngine;

namespace SkateRace
{
    public enum RacePhase : byte { Waiting, Countdown, Racing, Finished }
    public enum EndReason : byte { None, CrossedFinish, Forfeit, Disconnect }

    /// <summary>
    /// Race rules, run by the host: waits for two players (or one in solo test), counts down,
    /// picks the winner. Leaving the race (menu) = forfeit, the other player wins.
    /// If someone drops off the network they get <see cref="disconnectGrace"/> seconds to come back.
    /// </summary>
    public class RaceManager : NetworkBehaviour
    {
        public static RaceManager Instance { get; private set; }
        /// <summary>Set by GameFlow before starting a solo host.</summary>
        public static bool SoloRequested;

        public float countdownSeconds = 3f;
        public float disconnectGrace = 20f;

        public NetworkVariable<int> Seed = new NetworkVariable<int>(0);
        public NetworkVariable<RacePhase> Phase = new NetworkVariable<RacePhase>(RacePhase.Waiting);
        public NetworkVariable<double> PhaseStart = new NetworkVariable<double>(0);
        public NetworkVariable<sbyte> WinnerSide = new NetworkVariable<sbyte>(-1);
        public NetworkVariable<EndReason> Reason = new NetworkVariable<EndReason>(EndReason.None);
        public NetworkVariable<bool> Solo = new NetworkVariable<bool>(false);
        public NetworkVariable<float> GraceLeft = new NetworkVariable<float>(0f);

        float _graceUntil = -1f;
        readonly float[] _lastDistance = { 0f, 0f };

        double Now => NetworkManager.ServerTime.Time;
        public float CountdownLeft => Mathf.Max(0f, countdownSeconds - (float)(Now - PhaseStart.Value));
        public float RaceTime => Phase.Value == RacePhase.Racing ? (float)(Now - PhaseStart.Value) : 0f;
        int NeededPlayers => Solo.Value ? 1 : 2;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Seed.OnValueChanged += (_, s) => TrackSpawner.Instance?.Build(s);
            if (IsServer)
            {
                Solo.Value = SoloRequested;
                Seed.Value = Random.Range(1, int.MaxValue);
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
            if (Seed.Value != 0) TrackSpawner.Instance?.Build(Seed.Value);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            if (Instance == this) Instance = null;
        }

        void SetPhase(RacePhase p)
        {
            Phase.Value = p;
            PhaseStart.Value = Now;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            int players = Skater.All.Count;
            foreach (var s in Skater.All) _lastDistance[s.Side.Value] = s.Pose.Value.Distance;

            switch (Phase.Value)
            {
                case RacePhase.Waiting:
                    if (players >= NeededPlayers) SetPhase(RacePhase.Countdown);
                    break;
                case RacePhase.Countdown:
                    if (players < NeededPlayers) SetPhase(RacePhase.Waiting);
                    else if (CountdownLeft <= 0f) SetPhase(RacePhase.Racing);
                    break;
                case RacePhase.Racing:
                    if (_graceUntil > 0f)
                    {
                        if (players >= NeededPlayers) { _graceUntil = -1f; GraceLeft.Value = 0f; }
                        else
                        {
                            GraceLeft.Value = Mathf.Max(0f, _graceUntil - Time.time);
                            if (Time.time >= _graceUntil)
                            {
                                _graceUntil = -1f; GraceLeft.Value = 0f;
                                sbyte remaining = players > 0 ? (sbyte)Skater.All[0].Side.Value : (sbyte)-1;
                                End(remaining, EndReason.Disconnect);
                            }
                        }
                    }
                    break;
            }
        }

        void End(sbyte winner, EndReason reason)
        {
            if (Phase.Value == RacePhase.Finished) return;
            WinnerSide.Value = winner;
            Reason.Value = reason;
            SetPhase(RacePhase.Finished);
        }

        public void ServerFinish(int side)
        {
            if (Phase.Value == RacePhase.Racing) End((sbyte)side, EndReason.CrossedFinish);
        }

        public void ServerForfeit(int side)
        {
            if (Phase.Value == RacePhase.Finished) return;
            End(Solo.Value ? (sbyte)-1 : (sbyte)(1 - side), EndReason.Forfeit);
        }

        public void ServerOnSkaterSpawned(Skater s)
        {
            // someone rejoined mid-race: put them back where they were
            if (Phase.Value == RacePhase.Racing && _lastDistance[s.Side.Value] > 1f)
                s.ResumeRpc(_lastDistance[s.Side.Value]);
        }

        public void ServerRematch()
        {
            if (Phase.Value != RacePhase.Finished) return;
            Seed.Value = Random.Range(1, int.MaxValue);
            WinnerSide.Value = -1;
            Reason.Value = EndReason.None;
            _lastDistance[0] = _lastDistance[1] = 0f;
            foreach (var s in Skater.All) s.ResetForRaceRpc();
            SetPhase(RacePhase.Waiting);
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            if ((Phase.Value == RacePhase.Racing || Phase.Value == RacePhase.Countdown) && !Solo.Value)
            {
                if (Phase.Value == RacePhase.Countdown) { SetPhase(RacePhase.Waiting); return; }
                _graceUntil = Time.time + disconnectGrace;
            }
        }

        [Rpc(SendTo.Server)]
        public void RematchRpc() => ServerRematch();
    }
}
