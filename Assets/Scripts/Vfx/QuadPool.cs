using System;
using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Kodla havuzlanmis efekt quad'lari (ParticleSystem YOK). Tek paylasilan malzeme (PixelToon, yedek
    /// Sprites/Default), tek paylasilan quad mesh, renk MaterialPropertyBlock ile. Butun quad'lar yapimda
    /// olusturulur; sonrasi Tick'te yeni nesne yok (TotalCreated sabit). Havuz dolarsa Spawn null doner.
    /// Quad'lar kameraya donuk (kare) ya da eksen boyunca uzayan cizgi (streak) olur; boyut ic pikselle olculur.
    /// </summary>
    public sealed class QuadPool : IDisposable
    {
        public const int DefaultCapacity = 80;

        /// <summary>Surecte olusturulan toplam quad sayisi (GC/yeni nesne testi: bu deger sabit kalmali).</summary>
        public static int TotalCreated { get; private set; }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ShadeMidId = Shader.PropertyToID("_ShadeMid");
        private static readonly int ShadeDarkId = Shader.PropertyToID("_ShadeDark");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        private static readonly int DitherId = Shader.PropertyToID("_DitherAmount");

        private readonly VfxParticle[] _quads;
        private readonly SlotPool _slots;
        private readonly int[] _tagCount = new int[VfxTag.Count];
        private readonly GameObject _root;
        private readonly Material _material;
        private readonly Mesh _mesh;

        public QuadPool(Transform parent, int capacity = DefaultCapacity)
        {
            _slots = new SlotPool(capacity);
            _quads = new VfxParticle[capacity];
            _root = new GameObject("VfxQuads");
            if (parent != null) _root.transform.SetParent(parent, false);
            _material = CreateMaterial();
            _mesh = BuildQuadMesh();

            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("q" + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(_root.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = _mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = _material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.enabled = false;
                _quads[i] = new VfxParticle { T = go.transform, R = r, Mpb = new MaterialPropertyBlock() };
                TotalCreated++;
            }
        }

        public int Capacity => _slots.Capacity;
        public int ActiveCount => _slots.ActiveCount;
        public int FreeCount => _slots.FreeCount;
        public int PeakActive => _slots.PeakActive;
        public int ActiveOfTag(int tag) { return _tagCount[tag]; }

        /// <summary>Etkin parcaciga indeksle erisim (test/izleme; 0..ActiveCount-1).</summary>
        public VfxParticle ActiveParticle(int index) { return _quads[_slots.ActiveAt(index)]; }

        /// <summary>Kameraya donuk kare. fadeOmega: ustel sonum frekansi (rad/sn); omur bundan CIKAR.</summary>
        public VfxParticle SpawnSquare(int tag, Vector3 pos, Vector3 vel, Color32 color, float sizePx,
            float fadeOmega, float gravity, float drag)
        {
            VfxParticle p = Rent(tag, pos, vel, color, fadeOmega, gravity, drag);
            if (p == null) return null;
            p.Kind = VfxKind.Square;
            p.SizePx = sizePx;
            return p;
        }

        /// <summary>Eksen boyunca uzanan ince cizgi (kalinlik ic piksel, uzunluk m; uzunluk Fade ile kisalir).</summary>
        public VfxParticle SpawnStreak(int tag, Vector3 center, Vector3 vel, Color32 color, float widthPx,
            float lengthM, Vector3 axis, float fadeOmega, float drag)
        {
            VfxParticle p = Rent(tag, center, vel, color, fadeOmega, 0f, drag);
            if (p == null) return null;
            p.Kind = VfxKind.Streak;
            p.SizePx = widthPx;
            p.LengthM = lengthM;
            p.Axis = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.forward;
            return p;
        }

        private VfxParticle Rent(int tag, Vector3 pos, Vector3 vel, Color32 color, float fadeOmega, float gravity, float drag)
        {
            if (!_slots.TryRent(out int id)) return null;
            VfxParticle p = _quads[id];
            p.Tag = tag;
            p.Pos = pos;
            p.Vel = vel;
            p.Gravity = gravity;
            p.Drag = drag;
            p.Color = color;
            p.LastPx = 0f;

            float w = Mathf.Max(0.1f, fadeOmega);
            var f = p.Fade;
            f.Mass = 1f;
            f.Stiffness = w * w;
            f.Damping = 2f * w;   // kritik sonum: salinim yok
            f.Snap(1f);
            f.Impulse(-w);        // baslangic hizi: hemen ustel kuculme (e^(-w t)), "bekleyip birden yok olma" yok

            Color c = color;
            p.Mpb.SetColor(BaseColorId, c);
            p.Mpb.SetColor(ShadeMidId, c);
            p.Mpb.SetColor(ShadeDarkId, c);
            p.Mpb.SetColor(ColorId, c);
            p.R.SetPropertyBlock(p.Mpb);

            _tagCount[tag]++;
            p.T.position = pos;
            // Gorunur hale ilk Tick'te gelir (boyut hesaplanmadan bir kare tam boy gorunmesin).
            return p;
        }

        /// <summary>Tum etkin parcaciklari dt kadar ilerletir; bitenleri havuza geri verir.</summary>
        public void Tick(float dt, Camera cam)
        {
            if (cam == null || !(dt > 0f)) return;
            Transform ct = cam.transform;
            Vector3 camPos = ct.position;
            Vector3 fwd = ct.forward;
            Quaternion camRot = ct.rotation;
            int internalH = cam.targetTexture != null ? cam.targetTexture.height : VfxMath.DefaultInternalHeight;
            bool ortho = cam.orthographic;

            for (int i = _slots.ActiveCount - 1; i >= 0; i--)
            {
                int id = _slots.ActiveAt(i);
                VfxParticle p = _quads[id];

                p.Vel.y += p.Gravity * dt;
                p.Vel *= Mathf.Exp(-p.Drag * dt);
                p.Pos += p.Vel * dt;
                float fade = p.Fade.Step(0f, dt);

                float depth = Vector3.Dot(p.Pos - camPos, fwd);
                float px = VfxMath.PixelWorldSize(depth, cam.fieldOfView, internalH, ortho, cam.orthographicSize);

                bool done;
                if (p.Kind == VfxKind.Square)
                {
                    float sizePx = Mathf.Round(p.SizePx * fade);
                    p.LastPx = sizePx;
                    done = sizePx < 1f;
                    if (!done)
                    {
                        float s = sizePx * px;
                        p.T.SetPositionAndRotation(p.Pos, camRot);
                        p.T.localScale = new Vector3(s, s, 1f);
                    }
                }
                else
                {
                    Vector3 seg = p.Axis * (p.LengthM * fade);
                    Vector3 perp = seg - fwd * Vector3.Dot(seg, fwd); // ekran duzlemindeki iz dusum
                    float len = perp.magnitude;
                    p.LastPx = len / px;
                    done = len < px;
                    if (!done)
                    {
                        p.T.SetPositionAndRotation(p.Pos, Quaternion.LookRotation(fwd, perp / len));
                        p.T.localScale = new Vector3(p.SizePx * px, len, 1f);
                    }
                }

                if (done) Release(id, p);
                else if (!p.R.enabled) p.R.enabled = true;
            }
        }

        private void Release(int id, VfxParticle p)
        {
            _slots.Return(id);
            _tagCount[p.Tag]--;
            p.R.enabled = false;
        }

        /// <summary>Kutu icindeki kare parcaciklari hemen havuza verir (kayma tutusunda Pufo cevresi: gercekten 0). Sayi doner.</summary>
        public int ReleaseSquaresInBox(Vector3 center, Vector3 half)
        {
            int n = 0;
            for (int i = _slots.ActiveCount - 1; i >= 0; i--)
            {
                int id = _slots.ActiveAt(i);
                VfxParticle p = _quads[id];
                if (p.Kind != VfxKind.Square) continue;
                Vector3 d = p.Pos - center;
                if (Mathf.Abs(d.x) > half.x || Mathf.Abs(d.y) > half.y || Mathf.Abs(d.z) > half.z) continue;
                Release(id, p);
                n++;
            }
            return n;
        }

        /// <summary>Hepsini hemen havuza geri verir (ReducedMotion'a gecis, sahne sifirlama).</summary>
        public void ReleaseAll()
        {
            for (int i = _slots.ActiveCount - 1; i >= 0; i--)
            {
                int id = _slots.ActiveAt(i);
                Release(id, _quads[id]);
            }
        }

        public void Dispose()
        {
            if (_root != null) Destroy(_root);
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }

        private static void Destroy(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        private static Material CreateMaterial()
        {
            Shader s = Shader.Find("Bendrunner/PixelToon");
            if (s == null) s = Shader.Find("Sprites/Default");
            if (s == null) s = Shader.Find("Unlit/Color");
            var m = new Material(s) { name = "VfxQuad" };
            // Duz renk: uc bant ayni (renk MaterialPropertyBlock'tan), kontur ve dither kapali.
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, Color.white);
            if (m.HasProperty(ShadeMidId)) m.SetColor(ShadeMidId, Color.white);
            if (m.HasProperty(ShadeDarkId)) m.SetColor(ShadeDarkId, Color.white);
            if (m.HasProperty(OutlineWidthId)) m.SetFloat(OutlineWidthId, 0f);
            if (m.HasProperty(DitherId)) m.SetFloat(DitherId, 0f);
            return m;
        }

        /// <summary>Birim quad: -Z'ye bakar (Unity Quad ile ayni); kameranin donusuyle kameraya doner.</summary>
        private static Mesh BuildQuadMesh()
        {
            var m = new Mesh { name = "VfxQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }
    }
}
