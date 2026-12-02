using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkateRace
{
    /// <summary>
    /// The throwable power-ups you are carrying. Double-tap your hip to open it: the items
    /// appear in a small arc at WAIST height in front of you (look down to see them – it never
    /// covers the track). Close your hand on one to pick it up, then throw it toward the other
    /// player's lanes and open your hand. Open your hand slowly and it goes back.
    /// Desk test: keys 1-3 throw item 1-3 while the wheel is open.
    /// </summary>
    public class PowerUpWheel : MonoBehaviour
    {
        public PlayerRig rig;
        public GestureDetector gestures;
        public Transform skaterRoot;
        public Action<PowerUpType> OnThrow;

        [Header("Layout")]
        public float forward = 0.42f;
        public float belowHead = 0.62f;
        public float spacing = 0.17f;
        public float itemSize = 0.09f;
        [Header("Grab / throw")]
        public float grabRadius = 0.13f;
        public float grabOn = 0.7f, grabOff = 0.35f;
        public float throwSpeed = 1.2f;   // m/s hand speed (relative to you) that counts as a throw
        public float autoCloseAfter = 5f;

        public readonly List<PowerUpType> Items = new List<PowerUpType>();
        public bool IsOpen { get; private set; }

        readonly List<GameObject> _visuals = new List<GameObject>();
        readonly int[] _held = { -1, -1 };              // item index held by each hand
        readonly Vector3[] _lastHandLocal = new Vector3[2];
        readonly Vector3[] _handVel = new Vector3[2];
        float _lastInteraction;

        public bool TryAdd(PowerUpType t)
        {
            if (Items.Count >= Tuning.MaxThrowables) return false;
            Items.Add(t);
            if (IsOpen) Rebuild();
            return true;
        }

        public void Toggle() { if (IsOpen) Close(); else Open(); }

        public void Open()
        {
            if (Items.Count == 0) return;
            IsOpen = true;
            _lastInteraction = Time.time;
            Rebuild();
        }

        public void Close()
        {
            IsOpen = false;
            _held[0] = _held[1] = -1;
            foreach (var v in _visuals) Destroy(v);
            _visuals.Clear();
        }

        void Rebuild()
        {
            foreach (var v in _visuals) Destroy(v);
            _visuals.Clear();
            foreach (var t in Items)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = "Wheel_" + t;
                go.transform.localScale = Vector3.one * itemSize;
                go.GetComponent<Renderer>().material.color = PowerUpInfo.ColorOf(t);
                _visuals.Add(go);
            }
            _held[0] = _held[1] = -1;
        }

        Vector3 SlotPosition(int i)
        {
            var head = rig.Head;
            Vector3 fwd = head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = skaterRoot.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float offset = (i - (Items.Count - 1) * 0.5f) * spacing;
            // gentle arc: outer items come slightly closer to you
            float back = Mathf.Abs(offset) * 0.35f;
            return head.position + fwd * (forward - back) + right * offset + Vector3.down * belowHead;
        }

        void Update()
        {
            if (rig == null || skaterRoot == null) return;

            // hand velocity relative to the skater (the skater itself is moving at ~9 m/s)
            for (int h = 0; h < 2; h++)
            {
                Vector3 local = skaterRoot.InverseTransformPoint(rig.Hand(h).position);
                _handVel[h] = Vector3.Lerp(_handVel[h], (local - _lastHandLocal[h]) / Mathf.Max(Time.deltaTime, 1e-4f), 0.5f);
                _lastHandLocal[h] = local;
            }

            if (!IsOpen) return;

            // desk shortcuts
            for (int k = 0; k < 3; k++)
                if (k < Items.Count && KeyInput.Down(KeyCode.Alpha1 + k)) { ThrowIndex(k); return; }

            for (int h = 0; h < 2; h++)
            {
                float g = gestures != null ? gestures.GrabStrength(h) : rig.Grab(h);
                Vector3 handPos = rig.Hand(h).position;
                if (_held[h] < 0)
                {
                    if (!rig.HandTracked(h) || g < grabOn) continue;
                    for (int i = 0; i < Items.Count; i++)
                    {
                        if (i == _held[1 - h]) continue;
                        if (Vector3.Distance(handPos, SlotPosition(i)) < grabRadius) { _held[h] = i; _lastInteraction = Time.time; break; }
                    }
                }
                else if (g < grabOff || !rig.HandTracked(h))
                {
                    int idx = _held[h];
                    _held[h] = -1;
                    _lastInteraction = Time.time;
                    if (_handVel[h].magnitude > throwSpeed) { ThrowIndex(idx); return; }
                }
            }

            for (int i = 0; i < _visuals.Count; i++)
            {
                int holder = _held[0] == i ? 0 : _held[1] == i ? 1 : -1;
                _visuals[i].transform.position = holder >= 0 ? rig.Hand(holder).position : SlotPosition(i);
            }

            if (_held[0] < 0 && _held[1] < 0 && Time.time - _lastInteraction > autoCloseAfter) Close();
        }

        void ThrowIndex(int idx)
        {
            if (idx < 0 || idx >= Items.Count) return;
            var t = Items[idx];
            Items.RemoveAt(idx);
            OnThrow?.Invoke(t);
            if (Items.Count == 0) Close(); else Rebuild();
            _lastInteraction = Time.time;
        }

        void OnDestroy() => Close();
    }
}
