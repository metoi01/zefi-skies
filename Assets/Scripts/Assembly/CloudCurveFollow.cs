using Bendrunner.Sky;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Bulutlari yolla ayni egrilmeye sokar (sanat yonu 5.1: yakin katman tam, orta yarim, uzak yok).
    /// CurvedCode.cginc kirpma uzayinda y -= k x d^2, x += kx x d^2 uygular; bolmeden sonra bu, d derinligindeki
    /// bir nokta icin goruntu uzayinda dy = k x d^2 x tan(fov/2), dx = kx x d^2 x tan(fov/2) x en-boy kaymasina
    /// esittir. Bulut quad'lari (Sprites/Default) bu kaymayi CPU'da, CloudField konumlari yazdiktan SONRA alir
    /// (CloudField her Tick'te konumu bastan yazdigi icin kayma birikmez). Bulut basina birkac carpma: ucuz.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CloudCurveFollow : MonoBehaviour
    {
        public CloudField Clouds;
        public Camera Viewer;

        public float NearFactor = 1f;
        public float MidFactor = 0.5f;
        public float FarFactor = 0f;

        private static readonly int CurveStrengthId = Shader.PropertyToID("_CurveStrength");
        private static readonly int CurveXId = Shader.PropertyToID("_CurveX");

        private Transform _root;

        private void LateUpdate()
        {
            Apply();
        }

        public void Apply()
        {
            if (Clouds == null || Viewer == null) return;
            if (_root == null) _root = Clouds.transform.Find("Clouds");
            if (_root == null) return;

            float k = Shader.GetGlobalFloat(CurveStrengthId);
            float kx = Shader.GetGlobalFloat(CurveXId);
            if (k == 0f && kx == 0f) return;

            Transform ct = Viewer.transform;
            Vector3 camPos = ct.position, fwd = ct.forward, up = ct.up, right = ct.right;
            float tanHalf = Mathf.Tan(Viewer.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = Viewer.aspect;

            int n = Mathf.Min(_root.childCount, Clouds.CloudCount);
            for (int i = 0; i < n; i++)
            {
                int layer = Clouds.CloudLayer(i);
                float f = layer == CloudField.LayerNear ? NearFactor : (layer == CloudField.LayerMid ? MidFactor : FarFactor);
                if (f == 0f) continue;
                Transform t = _root.GetChild(i);
                Vector3 pos = t.position;
                float d = Vector3.Dot(pos - camPos, fwd);
                if (d <= 0f) continue;
                float d2 = d * d * tanHalf * f;
                t.position = pos - up * (k * d2) + right * (kx * d2 * aspect);
            }
        }
    }
}
