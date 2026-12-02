using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Kutle-yay-sonumleme modelinin KAPALI cozumu (m x'' + c x' + k x = 0, hedef 0): x(s), x'(s).
    /// Hareketli engeller zamana degil oyuncu uzakligina baglidir; "model saniyesi" s uzakliktan turer, bu yuzden
    /// yay adim adim degil bu formulle degerlendirilir (ayni s = ayni konum, kare hizindan bagimsiz). Elle sure/ease yok.
    /// </summary>
    public static class SpringPath
    {
        public static void Evaluate(float m, float k, float c, float x0, float v0, float s, out float x, out float v)
        {
            if (s <= 0f)
            {
                x = x0;
                v = v0;
                return;
            }
            float w0 = Mathf.Sqrt(k / m);
            float zeta = c / (2f * Mathf.Sqrt(k * m));
            if (zeta < 0.999f)
            {
                float sigma = zeta * w0;
                float wd = w0 * Mathf.Sqrt(1f - zeta * zeta);
                float a = x0;
                float b = (v0 + sigma * x0) / wd;
                float e = Mathf.Exp(-sigma * s);
                float cs = Mathf.Cos(wd * s), sn = Mathf.Sin(wd * s);
                x = e * (a * cs + b * sn);
                v = e * ((wd * b - sigma * a) * cs - (sigma * b + wd * a) * sn);
            }
            else if (zeta <= 1.001f)
            {
                float e = Mathf.Exp(-w0 * s);
                float b = v0 + w0 * x0;
                x = (x0 + b * s) * e;
                v = (b - w0 * (x0 + b * s)) * e;
            }
            else
            {
                float root = w0 * Mathf.Sqrt(zeta * zeta - 1f);
                float r1 = -zeta * w0 + root, r2 = -zeta * w0 - root;
                float c1 = (v0 - r2 * x0) / (r1 - r2), c2 = x0 - c1;
                float e1 = Mathf.Exp(r1 * s), e2 = Mathf.Exp(r2 * s);
                x = c1 * e1 + c2 * e2;
                v = c1 * r1 * e1 + c2 * r2 * e2;
            }
        }

        /// <summary>Bir on ayarin kapali cozumu.</summary>
        public static void Evaluate(SpringPreset preset, float x0, float v0, float s, out float x, out float v)
        {
            Spring p = Preset(preset);
            Evaluate(p.Mass, p.Stiffness, p.Damping, x0, v0, s, out x, out v);
        }

        private static readonly Spring[] Presets = new Spring[16];

        private static Spring Preset(SpringPreset p)
        {
            int i = (int)p;
            return Presets[i] ?? (Presets[i] = SpringPresets.Create(p));
        }

        /// <summary>
        /// Uzakliktan model saniyesi: tetikten sonra (TriggerDistance - d) / vDesign. vDesign, tetik uzakligini veren
        /// hiz (d_trig = v (ReactSeconds + DefaultSwitchSeconds) + TriggerPadMeters, ters cozum); tetik yoksa kosu tavani.
        /// </summary>
        public static float DesignSpeed(float triggerDistance)
        {
            float v = (triggerDistance - PassabilityTuning.TriggerPadMeters)
                      / (PassabilityTuning.ReactSeconds + PassabilityTuning.DefaultSwitchSeconds);
            return v > 1f ? v : PassabilityTuning.MaxRunSpeed;
        }
    }

    /// <summary>
    /// MovingBlock: oyuncu TriggerDistance'a gelince Lane'den ToLane'e kayar. His: "cevik, hafif" = LightSnappy
    /// (m 0,45, k 181, c 13; 3,2 Hz, zeta 0,72, ~0,3 model saniyesinde oturur). Konum yalniz oyuncu uzakligina baglidir
    /// (Pose(d)): ayni uzaklik = ayni konum. Ray (Rail cocugu) dunyada yerinde kalir.
    /// </summary>
    public sealed class MovingBlockMotion : MonoBehaviour
    {
        public float FromX;
        public float ToX;
        public float TriggerDistance;
        public Transform Rail;

        /// <summary>On yuzun dunya z'si (WorldStreamer yazar; uzaklik = WorldZ - oyuncu z).</summary>
        public float WorldZ;

        /// <summary>Son Pose'taki yanal hiz (m/sn, + sag).</summary>
        public float LateralVelocity { get; private set; }

        public void Configure(float fromX, float toX, float triggerDistance)
        {
            FromX = fromX;
            ToX = toX;
            TriggerDistance = triggerDistance;
            if (Rail != null)
            {
                // Ray seritler arasi; yon oku hedefe bakar (ray mesh'i +x'e uzanir, ters yonde 180 derece doner).
                Rail.localRotation = toX >= fromX ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            }
            Pose(float.PositiveInfinity, 0f);
        }

        /// <summary>Kalan yol orani u (1: baslangic seridi, 0: hedef) ve du/ds, oyuncu uzakligi d'den.</summary>
        public static float Remaining(float distance, float triggerDistance, out float duds)
        {
            float s = (triggerDistance - distance) / SpringPath.DesignSpeed(triggerDistance);
            float u, du;
            SpringPath.Evaluate(SpringPreset.LightSnappy, 1f, 0f, s, out u, out du);
            duds = s > 0f ? du : 0f;
            return u;
        }

        /// <param name="distance">Engelin on yuzu ile oyuncu arasi (m, oyuncu onde ise negatif).</param>
        /// <param name="playerSpeed">Oyuncu ileri hizi (m/sn): yalniz yanal hiz raporu icin.</param>
        public void Pose(float distance, float playerSpeed)
        {
            float duds;
            float u = Remaining(distance, TriggerDistance, out duds);
            float x = ToX + (FromX - ToX) * u;
            Vector3 p = transform.localPosition;
            transform.localPosition = new Vector3(x, p.y, p.z);
            if (Rail != null)
            {
                Vector3 r = Rail.localPosition;
                Rail.localPosition = new Vector3(FromX - x, r.y, r.z);
            }
            LateralVelocity = (FromX - ToX) * duds * playerSpeed / SpringPath.DesignSpeed(TriggerDistance);
        }
    }

    /// <summary>
    /// SwingBar: tek tepe direginden (kol ucunda sabit pivot, y PivotY) ipe asili TEK seker cubugu + agirlik topu.
    /// Yaklasirken sarkac gibi salinir (yercekimi yayi: aci = A cos(sqrt(g/L) s), s uzakliktan); TriggerDistance'ta
    /// LightSnappy yayiyla FinalKind konumunda (Low: cubuk y 0,4; High: y 1,6) kilitlenir (ip kisalir/uzar) ve kutusu
    /// acilir. Konum yalniz oyuncu uzakligina baglidir. Hareketi azalt: salinim yok, kilit yine olur (oyun bilgisi).
    /// </summary>
    public sealed class SwingBarMotion : MonoBehaviour
    {
        /// <summary>Kol ucundaki pivotun yuksekligi (m).</summary>
        public const float PivotY = 3.75f;

        /// <summary>Salinim genligi (rad, ~26 derece).</summary>
        public const float SwingAmplitude = 0.45f;

        public const float LowBarY = 0.4f;
        public const float HighBarY = 1.6f;
        public const float FreeBarY = 1.0f;

        public ObstacleKind FinalKind = ObstacleKind.Low;
        public float TriggerDistance;

        /// <summary>On yuzun dunya z'si (WorldStreamer yazar).</summary>
        public float WorldZ;
        public Transform Pivot;
        public Transform Rope;
        public Transform Bar;
        public BoxCollider Box;
        public MeshFilter BarFilter;
        public Mesh FreeMesh;
        public Mesh LockedMesh;

        public bool Locked { get; private set; }

        /// <summary>Cubuk merkezinin (salinim yokken) yuksekligi (m).</summary>
        public float BarY { get; private set; }

        public void Configure(ObstacleKind finalKind, float triggerDistance)
        {
            FinalKind = finalKind == ObstacleKind.High ? ObstacleKind.High : ObstacleKind.Low;
            TriggerDistance = triggerDistance;
            ObstacleFactory.SetSwingBox(Box, FinalKind);
            Pivot.localPosition = new Vector3(0f, PivotY, Box.center.z);
            Locked = true; // Pose kilidi kapatsin (mesh ve kutu esitlensin)
            Pose(float.PositiveInfinity, false);
        }

        public void Pose(float distance, bool reducedMotion)
        {
            float s = (TriggerDistance - distance) / SpringPath.DesignSpeed(TriggerDistance);
            float lockY = FinalKind == ObstacleKind.High ? HighBarY : LowBarY;
            float angle, barY;
            bool locked = s >= 0f;
            if (!locked)
            {
                float w = Mathf.Sqrt(PassabilityTuning.Gravity / (PivotY - FreeBarY));
                angle = reducedMotion || float.IsInfinity(s) ? 0f : SwingAmplitude * Mathf.Cos(w * s);
                barY = FreeBarY;
            }
            else
            {
                float u, du;
                SpringPath.Evaluate(SpringPreset.LightSnappy, 1f, 0f, s, out u, out du);
                angle = reducedMotion ? 0f : SwingAmplitude * u;
                barY = lockY + (FreeBarY - lockY) * u;
            }
            BarY = barY;
            float len = PivotY - barY;
            Bar.localPosition = new Vector3(0f, -len, 0f);
            Rope.localScale = new Vector3(1f, len, 1f);
            Pivot.localRotation = Quaternion.Euler(angle * Mathf.Rad2Deg, 0f, 0f);
            if (locked != Locked)
            {
                Locked = locked;
                Box.enabled = locked;
                BarFilter.sharedMesh = locked ? LockedMesh : FreeMesh;
            }
        }
    }

    /// <summary>
    /// Sabah (bolge 1) Block/Low/High "durus" canliligi: gorsel cocuk (Visual) dinlenen bir jole govde gibi nefes alir.
    /// Model: kutle 1 olan govde, yay k = (2 pi 0,4)^2 = 6,32 (0,4 Hz: dinlenen bir canlinin nefes hizi; feel sozlugundaki
    /// en yavas kelimeler bile 1 Hz ustunde, bu yuzden sayi sozcukten degil bu gerekceden), sonumleme 0: serbest salinim
    /// (enerji sabit, genlik sabit). Konum SpringPath kapali cozumunden (ayni model saniyesi = ayni poz, kare hizindan
    /// bagimsiz; elle sure/ease yok). y olcegi 1 + x, yanlar 1 - x/2 (hacim korunur, taban yerde). Genlik %1,5-2,5:
    /// uzaktan "canli", yakindan dikkat dagitmaz. Faz nesnenin dunya konumundan (komsular senkron degil). Kok ve collider
    /// KIMILDAMAZ (oynanis ayni). Hareketi azalt: dinlenmede. Havuzdan cikis/donus (OnEnable/OnDisable): sifir.
    /// </summary>
    public sealed class ObstacleIdle : MonoBehaviour
    {
        public const float Mass = 1f;
        public const float Stiffness = 6.32f;

        public Transform Visual;
        public float Amplitude = 0.02f;

        /// <summary>Etkinlesmeden beri gecen model saniyesi (havuzdan cikista 0).</summary>
        public float ModelSeconds { get; private set; }

        private float _phase = float.NaN;

        private void OnEnable()
        {
            ModelSeconds = 0f;
            _phase = float.NaN; // konum havuzdan cikistan sonra yazilir: ilk adimda okunur
            Rest();
        }

        private void OnDisable()
        {
            Rest();
        }

        private void Update()
        {
            Step(Time.deltaTime, MotionSettings.ReducedMotion);
        }

        public void Step(float dt, bool reducedMotion)
        {
            if (reducedMotion)
            {
                Rest();
                return;
            }
            if (float.IsNaN(_phase))
            {
                // Faz (model saniyesi): dunya konumundan; bir periyot icinde (2,5 sn).
                Vector3 p = transform.position;
                float period = 2f * Mathf.PI * Mathf.Sqrt(Mass / Stiffness);
                _phase = Mathf.Repeat(p.x * 0.37f + p.z * 0.11f, period);
            }
            ModelSeconds += dt;
            float x, v;
            SpringPath.Evaluate(Mass, Stiffness, 0f, Amplitude, 0f, ModelSeconds + _phase, out x, out v);
            Apply(x);
        }

        private void Rest()
        {
            Apply(0f);
        }

        private void Apply(float x)
        {
            if (Visual != null) Visual.localScale = new Vector3(1f - 0.5f * x, 1f + x, 1f - 0.5f * x);
        }
    }

    /// <summary>
    /// SpringPad ustu basilinca yaylanir (His: "hafif, ziplak" = LightBouncy, m 0,45, k 128, c 7,6). Gorsel cocuk y'de
    /// 1 + yay degeri olceklenir; durtu (Kick) mevcut durumun ustune eklenir (yarida tutma). Hareketi azalt: durtu yok.
    /// </summary>
    public sealed class PadSpring : MonoBehaviour
    {
        /// <summary>Basis durtusu (olcek/sn): yastik ~%25 coker, yayla geri gelir.</summary>
        public const float KickVelocity = -6f;

        public Transform Visual;
        public bool ReducedMotion;
        private readonly Spring _squash = SpringPresets.Create(SpringPreset.LightBouncy);

        public float Squash { get { return _squash.Value; } }

        public void Kick()
        {
            if (ReducedMotion) return;
            _squash.Impulse(KickVelocity);
            enabled = true;
        }

        public void Rest()
        {
            _squash.Snap(0f);
            Apply();
        }

        private void OnDisable()
        {
            Rest();
        }

        private void Update()
        {
            _squash.Step(0f, Time.deltaTime);
            Apply();
            if (Mathf.Abs(_squash.Value) < 1e-4f && Mathf.Abs(_squash.Velocity) < 1e-3f)
            {
                _squash.Snap(0f);
                Apply();
                enabled = false;
            }
        }

        private void Apply()
        {
            if (Visual != null) Visual.localScale = new Vector3(1f, Mathf.Max(0.2f, 1f + _squash.Value), 1f);
        }
    }
}
