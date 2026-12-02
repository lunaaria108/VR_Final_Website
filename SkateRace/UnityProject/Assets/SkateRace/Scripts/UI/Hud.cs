using UnityEngine;
using UnityEngine.UI;

namespace SkateRace
{
    public static class WorldText
    {
        /// <summary>A world-space text panel. sizeMeters is the panel size; 1 font point = 1 mm.</summary>
        public static Text Create(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector2 sizeMeters,
                                  int fontSize, TextAnchor anchor, bool background)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = sizeMeters * 1000f;
            rt.localScale = Vector3.one * 0.001f;
            rt.localPosition = localPos;
            rt.localRotation = localRot;

            if (background)
            {
                var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
                var brt = (RectTransform)bg.transform;
                brt.SetParent(rt, false);
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = brt.offsetMax = Vector2.zero;
                bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            }

            var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var trt = (RectTransform)tgo.transform;
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(20, 20); trt.offsetMax = new Vector2(-20, -20);
            var text = tgo.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            return text;
        }
    }

    /// <summary>
    /// Heads-up text that follows your head. Kept small and LOW in your view so it never
    /// blocks the track: a big centre message only during countdown / results / menus.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        Text _big, _flash, _stats;
        float _flashUntil;

        public void AttachTo(Transform head)
        {
            if (_big != null) Destroy(_big.canvas.gameObject);
            if (_flash != null) Destroy(_flash.canvas.gameObject);
            if (_stats != null) Destroy(_stats.canvas.gameObject);
            _big = WorldText.Create("HudBig", head, new Vector3(0f, 0.05f, 1.6f), Quaternion.identity, new Vector2(1.4f, 0.6f), 70, TextAnchor.MiddleCenter, false);
            _flash = WorldText.Create("HudFlash", head, new Vector3(0f, -0.2f, 1.4f), Quaternion.identity, new Vector2(1.2f, 0.15f), 45, TextAnchor.MiddleCenter, false);
            _stats = WorldText.Create("HudStats", head, new Vector3(0f, -0.45f, 0.95f), Quaternion.Euler(28f, 0f, 0f), new Vector2(0.75f, 0.14f), 26, TextAnchor.MiddleCenter, true);
            _big.text = _flash.text = _stats.text = "";
        }

        public void SetBig(string s) { if (_big != null && _big.text != s) _big.text = s; }
        public void SetStats(string s)
        {
            if (_stats == null) return;
            _stats.canvas.gameObject.SetActive(!string.IsNullOrEmpty(s));
            if (_stats.text != s) _stats.text = s;
        }

        public void Flash(string s, float seconds = 1.6f)
        {
            if (_flash == null) return;
            _flash.text = s;
            _flashUntil = Time.time + seconds;
        }

        void Update()
        {
            if (_flash != null && _flash.text.Length > 0 && Time.time > _flashUntil) _flash.text = "";
        }
    }
}
