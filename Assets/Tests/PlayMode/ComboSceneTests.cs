using System.Collections;
using System.Collections.Generic;
using Bendrunner.Combo;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.ComboPlay
{
    /// <summary>
    /// Gercek Level sahnesinde kombo baglantisi: GameWiring ComboDirector'i kurar, near-miss ve Fever seviyeyi
    /// yukseltir, iz butcede kalir, vinyet aciklen duraklat dugmesi tiklanir (ilk raycast vurusu dugme),
    /// sahne bosalinca OnGameReset abonesi kalmaz.
    /// </summary>
    public class ComboSceneTests
    {
        private bool _netOn;
        private System.Func<bool> _net;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        [UnityTest]
        public IEnumerator Level_ComboRises_TrailInBudget_VignetteDoesNotBlockPause_NoLeak()
        {
            int resetSubs = CountSubscribers(typeof(GameLogic), "OnGameReset");
            MotionSettings.Set(false, persist: false);   // onceki testler ReducedMotion birakmis olabilir (vinyet RM'de kapali)
            // Kok neden (onceki kirmizi kosu): seviye yayi (SoftSlowHeavy) OYUN ZAMANIYLA yerlesir; test ise
            // sabit 90 KARE bekliyordu. Batch'te gercek zamanli kare suresi degisken (hizli makinede kare ~ms):
            // 90 karede yumusak seviye 4'un altinda kalip vinyet acilmiyordu (olculdu: ayni kodda 4,98 / 4,44).
            // Cozum: sabit kare suresi + kosulu (yumusak seviye yerlesti) beklemek.
            Time.timeScale = 1f;
            Time.captureDeltaTime = Dt;
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => _netOn;
            CollisionDetection.CheckInvincible += _net;
            _netOn = true;

            ComboDirector d = w.Combo;
            Assert.IsNotNull(d, "GameWiring ComboDirector'i kurmadi");
            Assert.IsNotNull(d.Trail);
            Assert.IsNotNull(d.Vignette);
            Assert.IsNotNull(d.Badge);
            Assert.AreSame(w.Sky, d.Sky);
            Assert.AreSame(w.Clouds, d.Clouds);

            for (int i = 0; i < 4; i++) Assert.IsTrue(w.Ui.ReportNearMiss(9000 + i, 0.3f, true));
            var coin = new GameObject("ComboTestCoin");
            for (int i = 0; i < Bendrunner.Core.Score.ScoreTuning.FlowCapacityCoins; i++) CollisionDetection.CollidedCoin?.Invoke(coin);
            Object.Destroy(coin);
            yield return WaitUntil(() => d.Level == 5, "seviye 5", 120);
            int peak = 0;
            yield return WaitUntil(() =>
            {
                peak = Mathf.Max(peak, d.Trail.ActiveQuads);
                return d.State.SmoothLevel > ComboTuning.MaxLevel - 0.1f;
            }, "yumusak seviye 5'e yerlesti", 600);
            Assert.IsTrue(d.Trail.Visible);
            Assert.LessOrEqual(peak, ComboTuning.TrailMaxQuads);
            string diag = "RM(d)=" + d.ReducedMotion + " RM(ayar)=" + MotionSettings.ReducedMotion + " seviye=" + d.Level
                + " yumusak=" + d.State.SmoothLevel + " tintVinyet=" + d.Tint.VignetteAlpha + " vinyet=" + d.Vignette.Alpha
                + " fever=" + w.Ui.Session.FeverActive + " carpan=" + w.Ui.Session.NearMissMultiplier + " durum=" + GameLogic._gameState;
            TestContext.Out.WriteLine("[ComboScene] " + diag);
            Assert.IsTrue(d.Vignette.Image.enabled, "seviye 5'te vinyet: " + diag);
            Assert.Greater(w.Sky.ComboAmount, 0f);

            // Duraklat dugmesi: HUD yerlesince merkezde ilk vurus dugme olmali (vinyet engellemez).
            UiButton pause = w.Ui.Hud.PauseButton;
            float until = Time.realtimeSinceStartup + 8f;
            while (!w.Ui.Hud.IsShown && Time.realtimeSinceStartup < until) yield return null;
            for (int i = 0; i < 60; i++) yield return null;
            var rt = (RectTransform)pause.transform;
            Vector2 p = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
            EventSystem es = EventSystem.current;
            var hits = new List<RaycastResult>();
            es.RaycastAll(new PointerEventData(es) { position = p }, hits);
            Assert.IsNotEmpty(hits, "duraklat merkezinde vurus yok");
            Assert.AreSame(pause.gameObject, ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject),
                "ilk vurus: " + hits[0].gameObject.name);
            foreach (RaycastResult h in hits) Assert.AreNotSame(d.Vignette.Image.gameObject, h.gameObject);

            yield return UnloadAll();
            Assert.AreEqual(resetSubs, CountSubscribers(typeof(GameLogic), "OnGameReset"), "sahne bosalinca abone kalmaz");
        }
    }
}
