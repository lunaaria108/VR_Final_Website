using UnityEngine;

namespace SkateRace
{
    /// <summary>A thrown power-up flying in an arc across the divider. Purely visual.</summary>
    public class ProjectileVisual : MonoBehaviour
    {
        Vector3 _from, _to;
        float _start, _duration;

        public static void Launch(PowerUpType type, Vector3 from, Vector3 to, float duration)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "Thrown_" + type;
            go.transform.localScale = Vector3.one * 0.25f;
            go.GetComponent<Renderer>().material.color = PowerUpInfo.ColorOf(type);
            var p = go.AddComponent<ProjectileVisual>();
            p._from = from; p._to = to; p._start = Time.time; p._duration = duration;
            go.transform.position = from;
        }

        void Update()
        {
            float k = (Time.time - _start) / _duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            var p = Vector3.Lerp(_from, _to, k);
            p.y += 4f * 1.5f * k * (1f - k); // 1.5 m arc
            transform.position = p;
        }
    }
}
