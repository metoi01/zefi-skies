using System;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Parasutlu hediyenin icerigi. Gem ve Coin Rain'in sahne uygulamasi bonus olaylarina aittir.</summary>
    public enum GiftContent
    {
        /// <summary>Guclendirici: mevcut PowerUpFactory/PowerUpPickup yolu (SkyDropDirector hediye konumunda uretir).</summary>
        PowerUp = 0,

        /// <summary>Gem (bonus olaylari uygular).</summary>
        Gem = 1,

        /// <summary>Coin Rain tetigi (bonus olaylari uygular).</summary>
        CoinRain = 2
    }

    /// <summary>
    /// Hediye icerigi secimi (saf, test edilebilir): guclendirici %50, Gem %25, Coin Rain %25. Secim tohumlu ve
    /// durumsuzdur (seed, index, tuz) -> [0,1); System.Random'in ardil tohumlardaki zayif karisimi yerine tamsayi
    /// karistirici (lowbias32) kullanilir.
    /// </summary>
    public static class GiftLogic
    {
        public const double PowerUpShare = 0.50;
        public const double GemShare = 0.25;
        public const double CoinRainShare = 0.25;

        public static GiftContent Pick(double roll01)
        {
            if (roll01 < PowerUpShare) return GiftContent.PowerUp;
            if (roll01 < PowerUpShare + GemShare) return GiftContent.Gem;
            return GiftContent.CoinRain;
        }

        /// <summary>Tohum + sira + tuz'dan [0,1) sayi (deterministik).</summary>
        public static double Roll(int seed, int index, int salt)
        {
            unchecked
            {
                uint x = (uint)seed * 0x9E3779B9u + (uint)index * 0x85EBCA6Bu + (uint)salt * 0xC2B2AE35u + 0x165667B1u;
                x ^= x >> 16; x *= 0x21F0AAADu;
                x ^= x >> 15; x *= 0x735A2D97u;
                x ^= x >> 15;
                return (x >> 8) / 16777216.0;
            }
        }

        public static GiftContent PickSeeded(int seed, int index)
        {
            return Pick(Roll(seed, index, 0));
        }

        /// <summary>Icerik guclendiriciyse turu: PowerUpSchedule agirliklariyla (Magnet/CoinsDoubled sik, HighJump seyrek).</summary>
        public static PowerUpKind PickPowerUp(int seed, int index)
        {
            return PowerUpSchedule.PickKind(Roll(seed, index, 1));
        }
    }

    /// <summary>
    /// Parasutlu hediye kutusu (dunya cesitliligi): parasutle iner (dikey yay, uc hiz 2 m/sn) ve z 18
    /// yuvasinda 1,0 m yukseklikte durur; oyuncu (CharacterController) girince <see cref="Picked"/> bir kez gelir.
    ///
    /// Model: kritik sonumlu dikey yay (kutle 1, k = w^2, c = 2 w) baslangic yuksekliginden (StartHeight) dinlenme
    /// yuksekligine (HoverHeight) iner. Kritik sonumlu yayin tepe hizi Delta x w / e'dir; "uc hiz 2 m/sn" icin
    /// w = TerminalSpeed x e / Delta (<see cref="Omega"/>). Sure ya da egri yok: inis yaydan cikar.
    /// His: "yumusak, havada asili" (kutle 1, ~0,3 Hz, zeta 1): parasutun yavas ve oturan inisi.
    /// Parasut gorunumu: inis hizina bagli hafif salinim (SwayBody) ve gerilme; ReducedMotion'da yok (inis yine olur).
    /// Kutu ve parasut mesh'i paylasilir (statik). Hediye aliminda icerik secimi SkyDropDirector'indir.
    /// </summary>
    public sealed class GiftCrate : MonoBehaviour
    {
        public const float HoverHeight = 1f;
        public const float DropMeters = 3.6f;
        public const float TerminalSpeed = 2f;
        public const float StartHeight = HoverHeight + DropMeters;
        public const float PickupRadius = 0.7f;
        public const float SwayDegrees = 6f;
        public const float StretchFraction = 0.08f;

        /// <summary>Yayin acisal frekansi (rad/sn): tepe hiz = Delta x w / e = TerminalSpeed.</summary>
        public static readonly float Omega = TerminalSpeed * Mathf.Exp(1f) / DropMeters;

        private static Mesh _mesh;

        private readonly Spring _y = new Spring(1f, Omega * Omega, 2f * Omega, StartHeight);
        private readonly SwayBody _sway = new SwayBody(0.35f, 0.5f, 0.4f, 1f);
        // Birakma olcegi (tasiyicinin altindaki kargo) -> 1: "cevik, hafif" LightSnappy (parasut acilir); ReducedMotion'da 1.
        private readonly Spring _pop = SpringPresets.Create(SpringPreset.LightSnappy, 1f);
        private float _x;
        private float _z;
        private MeshRenderer _renderer;
        private SphereCollider _collider;
        private bool _shown;

        /// <summary>Oyuncu aldi: bir kez gelir.</summary>
        public event Action<GiftCrate> Picked;

        public bool Opened { get; private set; }

        /// <summary>Yuva kullanimda mi (Begin ile acilip Hide ile kapanir).</summary>
        public bool InUse { get; private set; }

        public float Height { get { return _y.Value; } }

        /// <summary>Asagi dogru hiz (m/sn, pozitif = iniyor).</summary>
        public float DescentSpeed { get { return -_y.Velocity; } }

        public bool Hovering { get { return Mathf.Abs(_y.Value - HoverHeight) < 0.02f && Mathf.Abs(_y.Velocity) < 0.02f; } }

        public float X { get { return _x; } }
        public float Z { get { return _z; } }
        public SphereCollider Trigger { get { return _collider; } }
        public bool Visible { get { return _shown; } }

        public static GiftCrate CreateSlot(Transform parent)
        {
            GameObject go = new GameObject("GiftCrate");
            if (parent != null) go.transform.SetParent(parent, false);
            GiftCrate g = go.AddComponent<GiftCrate>();

            go.AddComponent<MeshFilter>().sharedMesh = GetMesh();
            g._renderer = go.AddComponent<MeshRenderer>();
            Configure(g._renderer);

            g._collider = go.AddComponent<SphereCollider>();
            g._collider.isTrigger = true;
            g._collider.radius = PickupRadius;
            go.SetActive(false);
            return g;
        }

        private static void Configure(MeshRenderer r)
        {
            // Tek pasli malzeme (kontur mesh icine pisirilir, OutlineShell): dinamik toplu cizim, ek draw call 1.
            r.sharedMaterial = OutlineShell.Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        /// <summary>Hediyeyi (x, z) yuvasinin ustunde StartHeight'ten indirmeye baslar.</summary>
        public void Begin(float x, float z)
        {
            Begin(x, z, 1f, false);
        }

        /// <summary>Tasiyicidan birakma: kutu startScale olceginde (kargo ile ayni) baslar, olcek yayla 1'e acilir.</summary>
        public void Begin(float x, float z, float startScale, bool reducedMotion)
        {
            _pop.Snap(reducedMotion ? 1f : startScale);
            _x = x;
            _z = z;
            Opened = false;
            InUse = true;
            _y.Snap(StartHeight);
            _sway.Rest(0.25f);
            gameObject.SetActive(true);
            SetShown(true);
            Place(false);
        }

        public void Step(float dt, bool reducedMotion)
        {
            if (!InUse || Opened) return;
            _y.Step(HoverHeight, dt);
            if (reducedMotion) _pop.Snap(1f);
            else _pop.Step(1f, dt);
            if (reducedMotion) _sway.Step(dt, true);
            else _sway.Step(dt, false);
            Place(reducedMotion);
        }

        private void Place(bool reducedMotion)
        {
            Transform t = transform;
            float k = Mathf.Clamp01(DescentSpeed / TerminalSpeed);
            float angle = reducedMotion ? 0f : _sway.Normalized * SwayDegrees * k;
            t.SetPositionAndRotation(new Vector3(_x, _y.Value, _z), Quaternion.Euler(0f, 0f, angle));
            float s = reducedMotion ? 1f : _pop.Value;
            t.localScale = new Vector3(s, s * (reducedMotion ? 1f : 1f + StretchFraction * k), s);
        }

        /// <summary>Alma (fizik, test ya da bonus olaylari): icerigi bildirir; kutu kapanir.</summary>
        public void Open()
        {
            if (!InUse || Opened) return;
            Opened = true;
            SetShown(false);
            Action<GiftCrate> h = Picked;
            if (h != null) h(this);
        }

        /// <summary>Yuvayi bosaltir (gecildi ya da yeni kosu).</summary>
        public void Hide()
        {
            InUse = false;
            Opened = false;
            SetShown(false);
            gameObject.SetActive(false);
        }

        private void SetShown(bool shown)
        {
            _shown = shown;
            _renderer.enabled = shown;
            _collider.enabled = shown;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!InUse || Opened) return;
            if (other.GetComponent<CharacterController>() == null) return;
            Open();
        }

        // ---------------------------------------------------------------- paylasilan mesh

        /// <summary>
        /// Kutu + parasut tek mesh'te (orijin = kutu merkezi; parasut kubbesi 1,5 m yukarida): ahsap govde, altin serit, on yuzde
        /// altin coin amblemi, krem/pembe kubbe, uc ip. Kontur meshe pisirilir (<see cref="OutlineShell"/>).
        /// </summary>
        public static Mesh GetMesh()
        {
            if (_mesh == null)
            {
                MeshKit kit = new MeshKit();
                // Iyi sey sinyali renkten de gelir: altin yuzler (CoinBody), koyu altin kenarlar (CoinDark), yuzun ~%60'ini
                // kaplayan coin amblemi (r 0,38: alan 0,45 / yuz 0,81). Tehlike dilinden (Lavender/Dark) ayrisir.
                kit.RoundedBox(Vector3.zero, new Vector3(0.9f, 0.8f, 0.9f), 0.15f, 2, p =>
                {
                    int edge = (Mathf.Abs(p.x) > 0.36f ? 1 : 0) + (Mathf.Abs(p.y) > 0.31f ? 1 : 0) + (Mathf.Abs(p.z) > 0.36f ? 1 : 0);
                    return edge >= 2 ? Palette.CoinDark : Palette.CoinBody;
                });
                Quaternion faceCam = Quaternion.Euler(-90f, 0f, 0f);
                DecorFactory.Disc(kit, 0.38f, Palette.CoinDark, 12, Matrix4x4.TRS(new Vector3(0f, 0f, -0.455f), faceCam, Vector3.one));
                DecorFactory.Disc(kit, 0.3f, Palette.CoinLight, 12, Matrix4x4.TRS(new Vector3(0f, 0f, -0.462f), faceCam, Vector3.one));

                const float baseY = 1.5f;
                const float radius = 0.95f;
                const float height = 0.62f;
                const int rings = 3;
                const int sides = 8;
                Vector2[] profile = new Vector2[rings + 1];
                for (int i = 0; i <= rings; i++)
                {
                    float phi = Mathf.PI * 0.5f * i / rings;
                    profile[i] = new Vector2(Mathf.Sin(phi) * radius, Mathf.Cos(phi) * height);
                }
                // Kubbe: altin dilim bandi (tepe ve etek CoinBody, orta krem).
                kit.Lathe(profile, new[] { Palette.CoinBody, Palette.RoadCream, Palette.CoinBody }, sides, Matrix4x4.Translate(new Vector3(0f, baseY, 0f)));
                Vector2[] under = { new Vector2(radius, 0f), new Vector2(0f, 0f) };
                kit.Lathe(under, new[] { Palette.CoinDark }, sides, Matrix4x4.Translate(new Vector3(0f, baseY, 0f)));
                int shellVerts = kit.VertexCount;
                // Iplikler kabuksuz ve ince (~1 ic piksel): kutuyu agirlastirmaz.
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f + 0.5f;
                    Vector3 rim = new Vector3(Mathf.Cos(a) * radius * 0.98f, baseY, Mathf.Sin(a) * radius * 0.98f);
                    DecorFactory.Rod(kit, new Vector3(0f, 0.38f, 0f), rim, 0.012f, Palette.CoinDark, 3);
                }
                _mesh = OutlineShell.Add(kit.ToMesh("GiftCrate"), Palette.Ink, shellVerts);
            }
            return _mesh;
        }
    }
}
