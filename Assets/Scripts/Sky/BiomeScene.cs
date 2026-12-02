using Bendrunner.Theme;
using Bendrunner.Vfx;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Biyoma ozgu cevre ve ambiyansin tek surucusu (dunya cesitliligi): ufuk katmani (BiomeBackdrop), yol kenari
    /// ve gok dekoru (BiomeDecorRing) ve ambiyans parcaciklari (AmbientField). Biyom indeksi ve gecis ThemeDirector'dan
    /// okunur: Track (SoftSlowHeavy yayiyla giden iz) ThemeMap.Resolve ile from/to/blend olur; yani gecis mevcut 90 m
    /// yay karisimiyla surer, yeni karisim kurali yok. Mesafe (ThemeDirector.Distance) dekorun kuruldugu yerin biyomunu
    /// belirler; mesafe geri giderse (yeni kosu) dekor ve ambiyans bastan kurulur.
    /// ReducedMotion: ambiyans durur, ufuk ve dekor salinimlari dinlenmeye oturur (GameWiring MotionSettings'i yayar).
    /// LateUpdate, VfxDirector gibi, kamera yerlestikten sonra kosar (parcaciklar guncel kamerayla hizalanir).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class BiomeScene : MonoBehaviour
    {
        /// <summary>Tema yonetmeni: Track ve Distance buradan okunur. Bos ise SetManual kullanilir.</summary>
        public ThemeDirector Theme;

        /// <summary>Sahneyi cizen kamera. Bos ise Camera.main.</summary>
        public Camera Viewer;

        /// <summary>Oyuncu (dunya z'si dekorun akisini belirler). Bos ise z = 0.</summary>
        public Transform Follow;

        /// <summary>true ise LateUpdate kendi Tick'ini cagirir (testler false yapip Tick'i kendisi surer).</summary>
        public bool AutoTick = true;

        public BiomeBackdrop Backdrop { get; private set; }
        public BiomeDecorRing Ring { get; private set; }
        public AmbientField Ambient { get; private set; }

        /// <summary>Hareketi azalt: ambiyans durur, salinimlar ve dönüsler dinlenmeye oturur.</summary>
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                if (Ambient != null) Ambient.ReducedMotion = value;
            }
        }

        /// <summary>Son Tick'te okunan from/to/blend ve biyom (test/izleme).</summary>
        public int From { get; private set; }
        public int To { get; private set; }
        public float Blend { get; private set; }

        /// <summary>Iz bir tam sayiya bu kadar yakinsa tam sayi sayilir (yay asimptotu).</summary>
        public const float SnapToWhole = 0.002f;

        private bool _reduced;
        private bool _built;
        private bool _manual;
        private float _manualTrack;
        private float _manualDistance;
        private float _lastDistance;
        private bool _needReset = true;

        /// <summary>root altinda "Biome" nesnesi kurar, kaynaklari olusturur.</summary>
        public static BiomeScene Install(GameObject root, ThemeDirector theme, Transform player, Camera cam)
        {
            var go = new GameObject("Biome");
            if (root != null) go.transform.SetParent(root.transform, false);
            var b = go.AddComponent<BiomeScene>();
            b.Theme = theme;
            b.Follow = player;
            b.Viewer = cam;
            b.Build();
            return b;
        }

        /// <summary>Tema yonetmeni olmadan elle: iz (ThemeMap.Track) ve kosu mesafesi (m).</summary>
        public void SetManual(float track, float distance)
        {
            _manual = true;
            _manualTrack = track;
            _manualDistance = distance;
        }

        /// <summary>Kaynaklari kurar (Install ve Tick otomatik cagirir).</summary>
        public void Build()
        {
            if (_built) return;
            Camera cam = Viewer != null ? Viewer : Camera.main;
            DecorFactory.Warm();
            IslandFactory.Warm();
            Backdrop = new BiomeBackdrop(transform, cam);
            Ring = new BiomeDecorRing(transform);
            if (cam != null)
            {
                Ambient = new AmbientField(transform, cam);
                Ambient.ReducedMotion = _reduced;
            }
            _built = true;
        }

        private void LateUpdate()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (!_built) return;
            _built = false;
            if (Ambient != null) Ambient.Dispose();
            if (Ring != null) Ring.Dispose();
            if (Backdrop != null) Backdrop.Dispose();
        }

        /// <summary>dt kadar ilerletir: tema yolundan biyom karisimi, ufuk, dekor, ambiyans.</summary>
        public void Tick(float dt)
        {
            Build();
            if (!_built) return;

            float track, distance;
            if (_manual || Theme == null) { track = _manualTrack; distance = _manualDistance; }
            else { track = Theme.Track; distance = Theme.Distance; }
            if (float.IsNaN(track) || track < 0f) track = 0f;
            // Yay tam sayiya (gecis sonu) sonsuza dek yaklasir: 0,9999999 "onceki biyom, blend 1" okunmasin.
            float whole = Mathf.Round(track);
            if (Mathf.Abs(track - whole) < SnapToWhole) track = whole;
            if (float.IsNaN(distance) || distance < 0f) distance = 0f;

            int from, to;
            float blend;
            ThemeMap.Resolve(track, out from, out to, out blend);
            From = from; To = to; Blend = blend;

            float playerZ = Follow != null ? Follow.position.z : 0f;
            if (_needReset || distance < _lastDistance - 1f)
            {
                _needReset = false;
                Ring.Reset(playerZ, distance);
                if (Ambient != null) Ambient.Reset();
            }
            _lastDistance = distance;

            Backdrop.Tick(dt, from, to, blend, _reduced);
            Ring.Tick(dt, playerZ, distance, _reduced);
            if (Ambient != null) Ambient.Tick(dt, from, to, blend);
        }
    }
}
