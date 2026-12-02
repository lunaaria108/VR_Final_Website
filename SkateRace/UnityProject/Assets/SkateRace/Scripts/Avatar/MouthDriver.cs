using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace SkateRace
{
    /// <summary>
    /// OPTIONAL feature: opens the avatar's mouth while you talk. Neither Quest 2 nor Quest 3
    /// tracks your face, so we use microphone loudness instead. Your value is sent to the other
    /// player, who sees your avatar's mouth move. (Actual voice chat is a later step.)
    /// If this causes trouble, untick "useMicrophone" – nothing else depends on it.
    /// </summary>
    public class MouthDriver : MonoBehaviour
    {
        public bool useMicrophone = true;
        [Tooltip("Higher = mouth opens more for quiet speech")] public float gain = 14f;
        public float noiseFloor = 0.01f;

        public float Value { get; private set; }

        AudioClip _clip;
        string _device;
        float _nextTry;
        readonly float[] _buf = new float[256];

        void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (useMicrophone && !Permission.HasUserAuthorizedPermission(Permission.Microphone))
                Permission.RequestUserPermission(Permission.Microphone);
#endif
        }

        void Update()
        {
            if (!useMicrophone) { Value = 0f; return; }
            if (_clip == null)
            {
                if (Time.time < _nextTry) return;
                _nextTry = Time.time + 2f;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!Permission.HasUserAuthorizedPermission(Permission.Microphone)) return;
#endif
                if (Microphone.devices.Length == 0) return;
                _device = Microphone.devices[0];
                _clip = Microphone.Start(_device, true, 1, 16000);
                return;
            }
            int pos = Microphone.GetPosition(_device) - _buf.Length;
            if (pos < 0) return;
            _clip.GetData(_buf, pos);
            float sum = 0f;
            for (int i = 0; i < _buf.Length; i++) sum += _buf[i] * _buf[i];
            float rms = Mathf.Sqrt(sum / _buf.Length);
            float target = Mathf.Clamp01((rms - noiseFloor) * gain);
            Value = Mathf.Lerp(Value, target, 1f - Mathf.Exp(-20f * Time.deltaTime));
        }

        void OnDestroy()
        {
            if (_clip != null) Microphone.End(_device);
        }
    }

    /// <summary>Finds something on the avatar that opens the mouth (VRM "aa" expression, or a blendshape).</summary>
    public class MouthTarget
    {
#if SKATE_VRM
        UniVRM10.Vrm10Instance _vrm;
#endif
        SkinnedMeshRenderer _smr;
        int _index = -1;

        static readonly string[] Names = { "Fcl_MTH_A", "vrc.v_aa", "jawOpen", "MTH_A", "mouthOpen", "aa", "A" };

        public static MouthTarget Find(GameObject avatar)
        {
            var t = new MouthTarget();
#if SKATE_VRM
            t._vrm = avatar.GetComponentInChildren<UniVRM10.Vrm10Instance>();
            if (t._vrm != null) return t;
#endif
            foreach (var name in Names)
                foreach (var smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = smr.sharedMesh;
                    if (mesh == null) continue;
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                    {
                        var n = mesh.GetBlendShapeName(i);
                        if (n == name || n.EndsWith("_" + name) || n.EndsWith("." + name))
                        {
                            t._smr = smr; t._index = i;
                            return t;
                        }
                    }
                }
            return t._smr != null ? t : null;
        }

        public void Set(float open)
        {
#if SKATE_VRM
            if (_vrm != null)
            {
                if (_vrm.Runtime != null) _vrm.Runtime.Expression.SetWeight(UniVRM10.ExpressionKey.Aa, open);
                return;
            }
#endif
            if (_smr != null) _smr.SetBlendShapeWeight(_index, open * 100f);
        }
    }
}
