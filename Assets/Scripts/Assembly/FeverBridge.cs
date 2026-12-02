using Bendrunner.Audio;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.UI;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// RunSession.FeverActive -> CloudField / BendController / SkyController Fever01 (hedef 0/1; her biri
    /// kendi SoftSlowHeavy yayiyla yumusatir, burada zamanlama yok). Fever kenarlarinda ses (baslangic/bitis kenar yoklamasiyla, seviye atlama FeverEvents.FeverLevelUp ile).
    /// Coin alimi Fever'dayken orta bulut katmanina "nefes" durtusu verir (sanat yonu 5.1).
    /// Fever yalniz kosu surerken (Playing) gorunur; oyun sonunda tonlar geri doner.
    /// </summary>
    public sealed class FeverBridge : MonoBehaviour
    {
        public CloudField Clouds;
        public BendController Bend;
        public SkyController Sky;
        public AudioDirector Audio;

        /// <summary>Son karede uygulanan Fever durumu.</summary>
        public bool Active { get; private set; }

        /// <summary>Fever'da coin basina verilen bulut durtusu sayisi (test/izleme).</summary>
        public int PuffCount { get; private set; }

        private void OnEnable()
        {
            CollisionDetection.CollidedCoin += HandleCoin;
            GameLogic.OnGameReset += HandleReset;
            FeverEvents.FeverLevelUp += HandleLevelUp;
        }

        private void OnDisable()
        {
            CollisionDetection.CollidedCoin -= HandleCoin;
            GameLogic.OnGameReset -= HandleReset;
            FeverEvents.FeverLevelUp -= HandleLevelUp;
        }

        private static RunSession Session
        {
            get { return UiRoot.Instance != null ? UiRoot.Instance.Session : null; }
        }

        private void Update()
        {
            RunSession s = Session;
            bool playing = GameLogic._gameState == GameLogic.GameState.Playing;
            bool active = playing && s != null && s.FeverActive;
            Apply(active ? 1f : 0f);

            if (active != Active)
            {
                // Bitis sesi yalniz kosu icinde biterse (olumde/yeniden baslamada sessiz).
                if (active) { if (Audio != null) Audio.PlayFeverStart(); }
                else if (playing && Audio != null) Audio.PlayFeverEnd();
                Active = active;
            }
        }

        private void Apply(float fever01)
        {
            if (Clouds != null) Clouds.Fever01 = fever01;
            if (Bend != null) Bend.Fever01 = fever01;
            if (Sky != null) Sky.Fever01 = fever01;
        }

        private void HandleCoin(GameObject coin)
        {
            RunSession s = Session;
            if (Clouds == null || s == null || !s.FeverActive) return;
            Clouds.Puff();
            PuffCount++;
        }

        // Seviye atlama sesi (2..3; seviye 3 yeniden dolumu da yayilir). Baslangic/bitis sesleri Update'te kenarda calar
        // (FeverStarted/FeverEnded olaylarina ses baglanmaz: cift ses olmasin).
        private void HandleLevelUp(int level)
        {
            if (Audio != null) Audio.PlayFeverLevelUp();
        }

        private void HandleReset()
        {
            Active = false;
            Apply(0f);
        }
    }
}
