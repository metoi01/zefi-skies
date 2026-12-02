using System;
using Bendrunner.Audio;
using Bendrunner.Sky;
using Bendrunner.UI;
using UnityEngine;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Kombo yonetmeni: RunSession'dan (UiRoot.Session) near-miss carpanini ve Fever'i okur, ComboState'i her
    /// karede surer; gokkusagi izi (RainbowTrail), ekran tonu (ComboTint -&gt; SkyController/CloudField +
    /// ComboVignette) ve rozet (ComboBadge) bunu izler. Ses: sayilan her near-miss TEK sesle calar, perdesi
    /// yeni seviyeye gore yarim ton basamakla yukselir (arpej; ikinci nota/zamanlayici yok). Bu yuzden GameWiring
    /// NearMissSensor'un kendi (sabit perdeli) sesini kapatir. GameLogic.OnGameReset'te her sey sifirlanir.
    /// ReducedMotion'i GameWiring yayar.
    /// Fever yalniz kosu surerken (Playing) sayilir (FeverBridge ile ayni kural).
    /// </summary>
    public sealed class ComboDirector : MonoBehaviour
    {
        public Transform Player;
        public Camera Cam;
        public SkyController Sky;
        public CloudField Clouds;
        public AudioDirector Audio;
        public UiRoot Ui;

        /// <summary>true ise Update kendi Tick'ini cagirir (testler false yapip Tick'i kendisi surer).</summary>
        public bool AutoTick = true;

        public bool ReducedMotion { get; set; }

        /// <summary>Test kancasi: verilirse carpan buradan okunur (RunSession yerine).</summary>
        public Func<int> MultiplierOverride { get; set; }
        /// <summary>Test kancasi: verilirse Fever buradan okunur.</summary>
        public Func<bool> FeverOverride { get; set; }

        public ComboState State { get; } = new ComboState();
        public ComboTint Tint { get; } = new ComboTint();
        public RainbowTrail Trail { get; private set; }
        public ComboVignette Vignette { get; private set; }
        public ComboBadge Badge { get; private set; }

        /// <summary>Calinan near-miss sesi sayisi ve son perde (test/izleme).</summary>
        public int NotesPlayed { get; private set; }
        public float LastNotePitch { get; private set; } = 1f;
        public int ResetCount { get; private set; }

        public int Level => State.Level;

        /// <summary>Calisma aninda kurulum (sahneye yazilmaz): root altinda "Combo" nesnesi.</summary>
        public static ComboDirector Install(GameObject root, Transform player, Camera cam, SkyController sky,
            CloudField clouds, UiRoot ui)
        {
            var go = new GameObject("Combo");
            if (root != null) go.transform.SetParent(root.transform, false);
            var d = go.AddComponent<ComboDirector>();
            d.Setup(player, cam, sky, clouds, ui);
            return d;
        }

        public void Setup(Transform player, Camera cam, SkyController sky, CloudField clouds, UiRoot ui)
        {
            Player = player;
            Cam = cam;
            Sky = sky;
            Clouds = clouds;
            Ui = ui;
            if (Trail == null) Trail = new RainbowTrail(transform);
            if (Vignette == null && ui != null && ui.Canvas != null) Vignette = new ComboVignette(ui.Canvas.transform);
            if (Badge == null && ui != null && ui.Hud != null) Badge = new ComboBadge(ui.Hud);
            if (_subscribed != null) _subscribed.NearMissCounted -= HandleNearMiss;
            _subscribed = ui != null ? ui.Session : null;
            if (_subscribed != null) _subscribed.NearMissCounted += HandleNearMiss;
        }

        private RunSession _subscribed;

        private void OnEnable() { GameLogic.OnGameReset += HandleReset; }
        private void OnDisable() { GameLogic.OnGameReset -= HandleReset; }

        private void OnDestroy()
        {
            if (_subscribed != null) _subscribed.NearMissCounted -= HandleNearMiss;
            _subscribed = null;
            if (Trail != null) Trail.Dispose();
            if (Vignette != null) Vignette.Dispose();
            if (Badge != null) Badge.Dispose();
            Trail = null; Vignette = null; Badge = null;
        }

        private void Update()
        {
            if (AutoTick) Tick(Time.deltaTime);
        }

        private RunSession Session => Ui != null ? Ui.Session : null;

        private int ReadMultiplier()
        {
            if (MultiplierOverride != null) return MultiplierOverride();
            RunSession s = Session;
            return s != null ? s.NearMissMultiplier : ComboTuning.BaseMultiplier;
        }

        private bool ReadFever()
        {
            if (FeverOverride != null) return FeverOverride();
            RunSession s = Session;
            return s != null && s.FeverActive && GameLogic._gameState == GameLogic.GameState.Playing;
        }

        public void Tick(float dt)
        {
            bool rm = ReducedMotion;
            State.Update(ReadMultiplier(), ReadFever(), dt, rm);
            Tint.Update(State.SmoothLevel, dt, rm);

            if (Trail != null)
            {
                if (Player != null)
                {
                    Vector3 anchor = Player.position + new Vector3(0f, ComboTuning.TrailHeight, -ComboTuning.TrailStartBack);
                    Trail.Tick(anchor, State.SmoothLevel, State.Fever, dt, rm);
                }
                else Trail.Hide();
            }

            if (Sky != null) Sky.SetComboTint(Tint.TintColor, Tint.SkyAmount);
            if (Clouds != null) Clouds.SetComboTint(Tint.TintColor, Tint.CloudAmount);
            if (Vignette != null) Vignette.Apply(Tint.VignetteAlpha);
            if (Badge != null) Badge.Tick(State, dt, rm);
        }

        /// <summary>Perde = SemitoneRatio ^ seviye (mevcut near-miss klibi; muzige dokunulmaz).</summary>
        public static float StepPitch(int level)
        {
            return Mathf.Pow(ComboTuning.SemitoneRatio, level);
        }

        /// <summary>Sayilan near-miss: tek ses, perde yeni seviyeden (carpan zaten artti).</summary>
        private void HandleNearMiss()
        {
            LastNotePitch = StepPitch(ComboState.MapLevel(ReadMultiplier(), ReadFever()));
            if (Audio != null && Audio.Play(SfxId.NearMiss, LastNotePitch)) NotesPlayed++;
        }

        /// <summary>Her seyi hemen sifirlar (OnGameReset ve testler).</summary>
        public void ResetAll()
        {
            State.Reset();
            Tint.Reset();
            if (Trail != null) Trail.Reset();
            if (Vignette != null) Vignette.Apply(0f);
            if (Badge != null) Badge.Reset();
            if (Sky != null) Sky.SetComboTint(Tint.TintColor, 0f);
            if (Clouds != null) Clouds.SetComboTint(Tint.TintColor, 0f);
            ResetCount++;
        }

        private void HandleReset() { ResetAll(); }
    }
}
