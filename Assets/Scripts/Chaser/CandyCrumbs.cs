using Bendrunner.Core.Chase;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Chaser
{
    /// <summary>
    /// Seker kirintisi (haksizlik guvencesi gorseli): temizlenen engelin yerinden kucuk quad'lar sekip kuculerek kaybolur.
    /// Toplanabilir esya gibi okunmasin: kucuk (Size ~0,1 m: telefonda ~6-8 px), tek renk, lavanta ailesi (CloudMid/CloudShade;
    /// coin sarisindan uzak), omru olcek yayiyla (SoftSlowHeavy "soft, slow, heavy": asmasiz kuculme, ~0,4 sn) kisa.
    /// En cok ChaseTuning.MaxCrumbQuads (12) quad, havuzlu (bir kez kurulur, GC yok), tek paylasilan malzeme
    /// (PixelToonPlain dunya dekoru; dinamik toplu cizim). Hareket balistik: yercekimi + yere inis; sure/zamanlayici yok.
    /// Engel basina CrumbsPerObstacle quad, firlatma yonleri esit acili (rastgele yok). ReducedMotion: kirinti ucmaz
    /// (engel yalniz kaybolur).
    /// </summary>
    public sealed class CandyCrumbs
    {
        public const int CrumbsPerObstacle = 4;
        public const float Size = 0.1f;
        /// <summary>Firlatma: dikey (m/sn) ve yatay yelpaze hizi (m/sn).</summary>
        public const float LaunchUp = 2.4f;
        public const float LaunchSpread = 1.2f;
        /// <summary>Olcek bunun altina inince kirinti havuza doner.</summary>
        public const float GoneScale = 0.05f;
        public const float Gravity = 9.81f;

        private readonly Transform[] _quads = new Transform[ChaseTuning.MaxCrumbQuads];
        private readonly Vector3[] _vel = new Vector3[ChaseTuning.MaxCrumbQuads];
        private readonly bool[] _live = new bool[ChaseTuning.MaxCrumbQuads];
        private readonly Spring[] _scale = new Spring[ChaseTuning.MaxCrumbQuads];
        private float _groundY;
        private int _next;

        private static Mesh _pink, _cream;

        public int ActiveCount { get; private set; }

        public bool ReducedMotion { get; set; }

        public CandyCrumbs(Transform parent, float groundY)
        {
            _groundY = groundY;
            if (_pink == null)
            {
                _pink = QuadMesh("Crumb_Mid", Palette.CloudMid);
                _cream = QuadMesh("Crumb_Shade", Palette.CloudShade);
            }
            Material mat = DecorFactory.WorldDecorMaterial;
            for (int i = 0; i < _quads.Length; i++)
            {
                var go = new GameObject("Crumb" + i);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = (i & 1) == 0 ? _pink : _cream;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _quads[i] = go.transform;
                _scale[i] = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 1f);
            }
        }

        private static Mesh QuadMesh(string name, Color32 color)
        {
            var kit = new MeshKit();
            float h = Size * 0.5f;
            kit.FlatQuad(new Vector3(-h, -h, 0f), new Vector3(h, -h, 0f), new Vector3(h, h, 0f), new Vector3(-h, h, 0f), Vector3.back, color);
            return kit.ToMesh(name);
        }

        /// <summary>Temizlenen engelin merkezinden kirinti sacar (havuz bossa en eskisinin yerine gecer).</summary>
        public void Spawn(Vector3 center)
        {
            if (ReducedMotion) return;
            for (int k = 0; k < CrumbsPerObstacle; k++)
            {
                int i = _next;
                _next = (_next + 1) % _quads.Length;
                float a = (k + 0.5f) / CrumbsPerObstacle * Mathf.PI; // 0..pi yelpaze (sol-sag)
                _vel[i] = new Vector3(Mathf.Cos(a) * LaunchSpread, LaunchUp * (0.8f + 0.2f * Mathf.Sin(a)), 0f);
                _quads[i].position = new Vector3(center.x, Mathf.Max(center.y, _groundY + Size), center.z);
                _quads[i].localScale = Vector3.one;
                _scale[i].Snap(1f);
                if (!_live[i]) ActiveCount++;
                _live[i] = true;
                _quads[i].gameObject.SetActive(true);
            }
        }

        /// <summary>Balistik adim; yola inen kirinti havuza doner. rotation: kameraya bakis (quad duz gorunur).</summary>
        public void Tick(float dt, Quaternion facing)
        {
            if (ActiveCount == 0 || !(dt > 0f)) return;
            for (int i = 0; i < _quads.Length; i++)
            {
                if (!_live[i]) continue;
                _vel[i].y -= Gravity * dt;
                Vector3 p = _quads[i].position + _vel[i] * dt;
                float k = _scale[i].Step(0f, dt);
                if ((p.y <= _groundY && _vel[i].y < 0f) || k < GoneScale)
                {
                    _live[i] = false;
                    ActiveCount--;
                    _quads[i].gameObject.SetActive(false);
                    continue;
                }
                _quads[i].position = p;
                _quads[i].rotation = facing;
                _quads[i].localScale = new Vector3(k, k, k);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _quads.Length; i++)
            {
                _live[i] = false;
                if (_quads[i] != null) _quads[i].gameObject.SetActive(false);
            }
            ActiveCount = 0;
        }
    }
}
