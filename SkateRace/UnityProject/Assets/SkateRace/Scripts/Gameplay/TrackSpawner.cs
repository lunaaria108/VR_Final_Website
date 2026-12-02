using System.Collections.Generic;
using UnityEngine;

namespace SkateRace
{
    public enum ItemKind : byte
    {
        LowBarrier,   // jump over it
        HighBar,      // duck under it
        Block,        // change lane
        SideSwing,    // fills one half of the lane at body height: lean your body to the other side
        Pickup,       // power-up: ride/lean through it, or grab it with your hand
    }

    public class TrackItem
    {
        public int Id;
        public int Side;        // 0 or 1
        public int Lane;        // 0..2 (local to the side)
        public float Z;
        public ItemKind Kind;
        public int HalfSide;    // SideSwing: -1 = blocks left half, +1 = blocks right half. Pickup: -1/+1 = sits at lane edge (grab), 0 = centre
        public PowerUpType Power;
        public bool Used;       // obstacle already hit / pickup already taken
        public GameObject Visual;

        public float CenterX => TrackLayout.LaneX(Side, Lane);
        public Vector3 PickupWorldPos => new Vector3(CenterX + HalfSide * 0.62f, HalfSide == 0 ? 0.9f : 1.15f, Z);
    }

    /// <summary>
    /// Builds the same track on every device from a shared random seed: both players get an
    /// identical layout on their own three lanes, so the race is fair.
    /// All visuals are simple primitives – the art team swaps them for real models.
    /// </summary>
    public class TrackSpawner : MonoBehaviour
    {
        public static TrackSpawner Instance { get; private set; }

        public int BuiltSeed { get; private set; } = int.MinValue;
        readonly List<TrackItem>[] _bySide = { new List<TrackItem>(), new List<TrackItem>() };
        readonly Dictionary<int, TrackItem> _byId = new Dictionary<int, TrackItem>();
        Transform _root;

        void Awake()
        {
            Instance = this;
            BuildStaticScenery();
        }

        public IReadOnlyList<TrackItem> ItemsForSide(int side) => _bySide[Mathf.Clamp(side, 0, 1)];
        public TrackItem Get(int id) => _byId.TryGetValue(id, out var it) ? it : null;

        public void MarkUsed(int id)
        {
            var it = Get(id);
            if (it == null || it.Used) return;
            it.Used = true;
            if (it.Kind == ItemKind.Pickup && it.Visual != null) it.Visual.SetActive(false);
        }

        public void Build(int seed)
        {
            if (seed == BuiltSeed) return;
            BuiltSeed = seed;
            if (_root != null) Destroy(_root.gameObject);
            _root = new GameObject("TrackItems").transform;
            _root.SetParent(transform, false);
            _bySide[0].Clear(); _bySide[1].Clear(); _byId.Clear();

            var rng = new System.Random(seed);
            int id = 0;
            float z = 35f;
            while (z < TrackLayout.RaceLength - 40f)
            {
                // one obstacle per row, sometimes a power-up in another lane
                ItemKind kind;
                double r = rng.NextDouble();
                if (r < 0.25) kind = ItemKind.LowBarrier;
                else if (r < 0.48) kind = ItemKind.HighBar;
                else if (r < 0.75) kind = ItemKind.Block;
                else kind = ItemKind.SideSwing;
                int lane = rng.Next(0, 3);
                int half = rng.Next(0, 2) == 0 ? -1 : 1;
                bool secondBlock = kind == ItemKind.Block && rng.NextDouble() < 0.35;
                int lane2 = (lane + 1 + rng.Next(0, 2)) % 3;

                bool hasPickup = rng.NextDouble() < 0.6;
                int pLane = (lane + 1 + rng.Next(0, 2)) % 3;
                if (secondBlock) pLane = 3 - lane - lane2; // the free lane
                double pr = rng.NextDouble();
                var ptype = pr < 0.3 ? PowerUpType.SpeedInstant : pr < 0.55 ? PowerUpType.SpeedStored : pr < 0.8 ? PowerUpType.Goo : PowerUpType.Zap;
                int pHalf = rng.NextDouble() < 0.45 ? (rng.Next(0, 2) == 0 ? -1 : 1) : 0;
                float pZ = z + 6f;

                for (int side = 0; side < 2; side++)
                {
                    Add(new TrackItem { Id = id++, Side = side, Lane = lane, Z = z, Kind = kind, HalfSide = half });
                    if (secondBlock) Add(new TrackItem { Id = id++, Side = side, Lane = lane2, Z = z, Kind = ItemKind.Block });
                    if (hasPickup) Add(new TrackItem { Id = id++, Side = side, Lane = pLane, Z = pZ, Kind = ItemKind.Pickup, HalfSide = pHalf, Power = ptype });
                }
                z += 14f + (float)rng.NextDouble() * 9f;
            }
            foreach (var list in _bySide) list.Sort((a, b) => a.Z.CompareTo(b.Z));
        }

        void Add(TrackItem it)
        {
            _bySide[it.Side].Add(it);
            _byId[it.Id] = it;
            it.Visual = MakeVisual(it);
        }

        GameObject MakeVisual(TrackItem it)
        {
            float x = it.CenterX;
            GameObject go;
            switch (it.Kind)
            {
                case ItemKind.LowBarrier:
                    go = Box(new Vector3(x, 0.3f, it.Z), new Vector3(TrackLayout.LaneWidth * 0.9f, 0.6f, 0.3f), new Color(0.9f, 0.3f, 0.2f));
                    break;
                case ItemKind.HighBar:
                    go = Box(new Vector3(x, 1.55f, it.Z), new Vector3(TrackLayout.LaneWidth * 0.95f, 0.5f, 0.3f), new Color(0.95f, 0.75f, 0.1f));
                    Box(new Vector3(x - TrackLayout.LaneWidth * 0.47f, 0.9f, it.Z), new Vector3(0.08f, 1.8f, 0.08f), Color.gray).transform.SetParent(go.transform, true);
                    Box(new Vector3(x + TrackLayout.LaneWidth * 0.47f, 0.9f, it.Z), new Vector3(0.08f, 1.8f, 0.08f), Color.gray).transform.SetParent(go.transform, true);
                    break;
                case ItemKind.Block:
                    go = Box(new Vector3(x, 1.2f, it.Z), new Vector3(TrackLayout.LaneWidth * 0.9f, 2.4f, 1.2f), new Color(0.45f, 0.2f, 0.6f));
                    break;
                case ItemKind.SideSwing:
                    float hx = x + it.HalfSide * TrackLayout.LaneWidth * 0.27f;
                    go = Box(new Vector3(hx, 1.45f, it.Z), new Vector3(TrackLayout.LaneWidth * 0.5f, 1.1f, 0.25f), new Color(0.2f, 0.75f, 0.85f));
                    break;
                default:
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(go.GetComponent<Collider>());
                    go.transform.position = it.PickupWorldPos;
                    go.transform.localScale = Vector3.one * 0.32f;
                    go.GetComponent<Renderer>().material.color = PowerUpInfo.ColorOf(it.Power);
                    go.AddComponent<Spin>();
                    break;
            }
            go.name = $"{it.Kind}_{it.Id}";
            go.transform.SetParent(_root, true);
            return go;
        }

        static GameObject Box(Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().material.color = c;
            return go;
        }

        void BuildStaticScenery()
        {
            float len = TrackLayout.RaceLength + 60f;
            float width = 2 * (TrackLayout.LanesPerPlayer * TrackLayout.LaneWidth) + TrackLayout.DividerGap + 4f;
            var ground = Box(new Vector3(0, -0.05f, len * 0.5f - 20f), new Vector3(width + 30f, 0.1f, len + 40f), new Color(0.25f, 0.27f, 0.3f));
            ground.name = "Ground";
            ground.transform.SetParent(transform, true);

            for (int side = 0; side < 2; side++)
                for (int lane = 0; lane <= TrackLayout.LanesPerPlayer; lane++)
                {
                    float x = TrackLayout.LaneX(side, 0) + (lane - 0.5f) * TrackLayout.LaneWidth;
                    var line = Box(new Vector3(x, 0.005f, len * 0.5f - 20f), new Vector3(0.05f, 0.01f, len + 40f), new Color(0.85f, 0.85f, 0.85f));
                    line.name = $"LaneLine_{side}_{lane}";
                    line.transform.SetParent(transform, true);
                }

            // see-through divider between the two players' lanes (you can never cross it)
            var div = Box(new Vector3(0, 0.5f, len * 0.5f - 20f), new Vector3(0.1f, 1f, len + 40f), new Color(1f, 1f, 1f, 0.35f));
            div.name = "Divider";
            div.transform.SetParent(transform, true);

            var start = Box(new Vector3(0, 0.01f, 0f), new Vector3(width, 0.02f, 0.4f), Color.white);
            start.name = "StartLine";
            start.transform.SetParent(transform, true);
            var finish = Box(new Vector3(0, 3.2f, TrackLayout.RaceLength), new Vector3(width, 0.6f, 0.3f), new Color(0.1f, 0.9f, 0.4f));
            finish.name = "FinishBanner";
            finish.transform.SetParent(transform, true);
        }
    }

    public class Spin : MonoBehaviour
    {
        void Update() => transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
    }
}
