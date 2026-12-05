using System;
using Bendrunner.Core.Motion;
using Bendrunner.Sky;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Dunya temalarini mesafeye gore surer: her ThemeTuning.MetersPerTheme metrede yeni tema (Sabah ile
    /// baslar, sondan sonra basa doner). Hedef karisim mesafeden (ThemeMap), gercek karisim SoftSlowHeavy
    /// yayiyla gelir (zamanlayici yok; geri sarma/yeni kosuda tek adim). Karisim BlendSteps basamagina
    /// yuvarlanir ve yalniz basamak degisince gok (SkyController), bulut (CloudField) ve dunya
    /// (WorldStreamer: yol + ada kose renkleri) bir kez guncellenir. Fever bunlarin UZERINE ayri
    /// uygulanir (FeverBridge -> Sky/Clouds.Fever01): tema taban, Fever ust katman.
    /// Ayrica hiz kilometre taslari (SpeedMilestoneReached 1..4).
    /// ReducedMotion: tema gecisi tek adim (karisim baslayinca hedef tema hemen uygulanir).
    /// </summary>
    public sealed class ThemeDirector : MonoBehaviour
    {
        public SkyController Sky;
        public CloudField Clouds;
        public WorldStreamer World;

        /// <summary>true ise Update kendi Tick'ini cagirir (testler false yapip Tick'i kendisi surer).</summary>
        public bool AutoTick = true;

        /// <summary>Kosuda gidilen mesafe (m), disaridan verilir. Geriye giderse yeni kosu sayilir.</summary>
        public float Distance { get; set; }

        /// <summary>Oyuncu hiz orani (PlayerController.Speed01), disaridan verilir.</summary>
        public float Speed01 { get; set; }

        public bool ReducedMotion { get; set; }

        /// <summary>Yeni temaya yonelince (karisim baslarken) bir kez: tema indeksi.</summary>
        public event Action<int> ThemeChanged;

        /// <summary>Speed01 %25/%50/%75/%100'e ilk ulasinca: seviye 1..4 (kosu basina bir kez).</summary>
        public event Action<int> SpeedMilestoneReached;

        /// <summary>Yoneldigi tema indeksi (ThemeChanged'in son degeri).</summary>
        public int CurrentTheme { get; private set; }

        /// <summary>Yayla giden iz (tam kisim tema sirasi, kesir karisim).</summary>
        public float Track { get { return _track.Value; } }

        /// <summary>Son uygulanan (basamakli) tema renkleri.</summary>
        public ThemeData Colors { get; private set; }

        /// <summary>Son uygulanan karisim basamagi (iz x BlendSteps).</summary>
        public int AppliedStep { get { return _appliedStep; } }

        /// <summary>Kac kez renk uygulandi (test/izleme: basamak basina bir).</summary>
        public int ApplyCount { get; private set; }

        public int SpeedLevel { get { return _milestones.Level; } }

        private readonly Spring _track = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly SpeedMilestones _milestones = new SpeedMilestones();
        private Action<int> _onMilestone;
        private float _lastDistance;
        private bool _snapNext = true;
        private int _appliedStep = int.MinValue;

        private void Awake()
        {
            EnsureHooks();
            Colors = ThemeData.Morning;
        }

        private void OnEnable()
        {
            GameLogic.OnGameReset += HandleGameReset;
        }

        private void OnDisable()
        {
            GameLogic.OnGameReset -= HandleGameReset;
        }

        private void OnDestroy()
        {
            ThemeChanged = null;
            SpeedMilestoneReached = null;
        }

        private void Update()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        private void EnsureHooks()
        {
            if (_onMilestone != null) return;
            _onMilestone = HandleMilestone;
            _milestones.Reached += _onMilestone;
        }

        private void HandleGameReset()
        {
            _milestones.Reset();
            _snapNext = true;
        }

        private void HandleMilestone(int level)
        {
            Action<int> h = SpeedMilestoneReached;
            if (h != null) h(level);
        }

        /// <summary>Referanslar sonradan atanirsa: bir sonraki Tick renkleri yeniden uygular.</summary>
        public void Refresh()
        {
            _appliedStep = int.MinValue;
        }

        /// <summary>dt kadar ilerletir: iz yayi, tema olayi, kilometre taslari, renkler.</summary>
        public void Tick(float dt)
        {
            EnsureHooks();

            float d = Distance;
            if (float.IsNaN(d) || float.IsInfinity(d) || d < 0f) d = 0f;
            if (d < _lastDistance - 1f)
            {
                // Mesafe geri gitti: yeni kosu. Renkler geriye dogru tum temalardan gecmesin.
                _milestones.Reset();
                _snapNext = true;
            }
            _lastDistance = d;

            float track = ThemeMap.Track(d);
            if (ReducedMotion) _track.Snap(Mathf.Ceil(track));
            else if (_snapNext) _track.Snap(track);
            else _track.Step(track, dt);
            _snapNext = false;

            int target = ThemeMap.TargetIndex(track);
            if (target != CurrentTheme)
            {
                CurrentTheme = target;
                Action<int> h = ThemeChanged;
                if (h != null) h(target);
            }

            _milestones.Update(Speed01);
            Apply();
        }

        // Paylasilan dunya malzemelerinin golge renkleri: gece serin, digerinde sicak (yalniz renk degeri; malzeme/draw call ayni).
        private static void ApplyShade(float night01)
        {
            WorldShade.Apply(WorldMaterials.Outlined, night01);
            WorldShade.Apply(WorldMaterials.Plain, night01);
            WorldShade.Apply(DecorFactory.WorldDecorMaterial, night01);
            WorldShade.Apply(OutlineShell.Material, night01);
        }

        private void Apply()
        {
            int steps = ThemeTuning.BlendSteps;
            int q = Mathf.RoundToInt(Mathf.Max(0f, _track.Value) * steps);
            if (q == _appliedStep) return;
            _appliedStep = q;

            int k = q / steps;
            float blend = (q - k * steps) / (float)steps;
            ThemeData c = ThemeData.Lerp(ThemeData.At(k), ThemeData.At(k + 1), blend);
            Colors = c;
            ApplyCount++;

            if (Sky != null) Sky.SetThemeColors(c.SkyTop, c.SkyMid, c.Horizon);
            if (Clouds != null) Clouds.SetThemeTones(c.CloudLight, c.CloudBase, c.CloudMid, c.CloudShade);
            if (World != null)
            {
                World.ApplyTheme(c); // yol profilleri tam tema ister (CloudShade dahil)
                ApplyShade(WorldShade.Night01(k, blend));
            }
        }
    }
}
