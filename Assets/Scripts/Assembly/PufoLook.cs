using Bendrunner.Pufo;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Montajda gorunum ayari (sahne baglayicilari Start'ta cagirir):
    /// (1) Pufo govdesi "alta genis yumurta": PufoRig'in kurdugu Torso kuresinin mesh'i, yatay yaricapi
    ///     yukseklige gore degisen (alt genis, ust dar) bir yumurta mesh'iyle degistirilir. Normaller kapali
    ///     yuzeyin gradyanindan analitik hesaplanir (dikis cizgisi yok). Gobek biraz one alinir (gomulmesin).
    /// (2) Toon isik yonu: kamera tarafindan ve sol ustten (on yuzler aydinlik, golge sag-alt kenarda).
    /// </summary>
    public static class PufoLook
    {
        /// <summary>Yumurta katsayisi: yatay olcek s(y) = 1 - 2 x Egg x y (kure yerelinde y in [-0,5, 0,5]).</summary>
        public const float Egg = 0.14f;
        public const float BellyForward = 0.05f;

        /// <summary>Isik yonu (dunya, isiga dogru). Oyun ve menu kamerasi -Z tarafinda.</summary>
        public static readonly Vector3 LightDir = new Vector3(-0.4f, 0.8f, -0.55f);

        private static readonly int LightId = Shader.PropertyToID("_ToonLightDir");
        private static Mesh _egg;

        /// <summary>Pufo'nun gorsel olcegi (PufoTuning.VisualScale / MenuVisualScale). Fizik boyutlari degismez.</summary>
        public static void ApplyScale(PufoRig rig, float scale)
        {
            if (rig != null) rig.transform.localScale = Vector3.one * scale;
        }

        public static void ApplyLight()
        {
            Shader.SetGlobalVector(LightId, LightDir.normalized);
        }

        public static void ApplyEgg(PufoRig rig)
        {
            if (rig == null || !rig.IsBuilt || rig.Body == null) return;
            Transform torso = rig.Body.Find("Torso");
            if (torso == null) return;
            MeshFilter mf = torso.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            if (_egg == null) _egg = BuildEgg(mf.sharedMesh, Egg);
            if (mf.sharedMesh == _egg) return;
            mf.sharedMesh = _egg;

            Transform belly = rig.Body.Find("Belly");
            if (belly != null) belly.localPosition += new Vector3(0f, 0f, BellyForward);
        }

        /// <summary>Kure mesh'inden yumurta: x,z *= s(y), s(y) = 1 - 2k y. Normal = yuzey gradyani.</summary>
        public static Mesh BuildEgg(Mesh sphere, float k)
        {
            Vector3[] v = sphere.vertices;
            var nv = new Vector3[v.Length];
            var nn = new Vector3[v.Length];
            float ds = -2f * k; // s'(y)
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = v[i];
                float s = 1f - 2f * k * p.y;
                nv[i] = new Vector3(p.x * s, p.y, p.z * s);
                // F(x',y',z') = (x'/s)^2 + y^2 + (z'/s)^2 - r^2 ; gradyan (x/s, y - (x^2+z^2) s'/s, z/s)
                Vector3 g = new Vector3(p.x / s, p.y - (p.x * p.x + p.z * p.z) * ds / s, p.z / s);
                nn[i] = g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.up;
            }
            var m = new Mesh { name = "PufoEgg" };
            m.vertices = nv;
            m.normals = nn;
            m.uv = sphere.uv;
            m.triangles = sphere.triangles;
            m.RecalculateBounds();
            return m;
        }
    }
}
