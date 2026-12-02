using System.Collections;
using System.Collections.Generic;
using Bendrunner.Render;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.WebGlFixes
{
    /// <summary>
    /// Fare/dokunma tiklamasi yolu: GERCEK Menu/Level sahneleri (PixelRenderer'in tam ekran RawImage'i etkin)
    /// yuklenir; dugme merkezinde EventSystem.RaycastAll ilk vurusu beklenen dugme olmali ve
    /// pointerDown/Up/Click zinciri Clicked'i tetiklemeli. Diger testler Press()'i dogrudan cagirir;
    /// bu test raycast + olay yolunu (fare/dokunmanin kullandigi yol) olcer.
    /// </summary>
    public class UiPointerRaycastTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.timeScale = 1f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            yield return UnloadAll();
        }

        private static Vector2 ScreenCenter(UiButton b)
        {
            var rt = (RectTransform)b.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
        }

        private static IEnumerator WaitSettled(UiButton b)
        {
            // Dugmenin ve ust panellerinin (HUD alt seridi gibi) yaylari yerine oturmali.
            UiSpringPose[] poses = b.GetComponentsInParent<UiSpringPose>();
            System.Func<bool> settled = () =>
            {
                foreach (var p in poses)
                    if (!(p.Settled && p.Progress > 0.99f)) return false;
                return true;
            };
            // Yaylar gercek (olceksiz) zamanla ilerler: kare sayisiyla degil saatle bekle.
            float until = Time.realtimeSinceStartup + 8f;
            while (!settled() && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.IsTrue(settled(), b.name + " yerlesmedi");
        }

        /// <summary>Dugme merkezinde ilk raycast vurusunun tiklama alicisi dugmenin kendisi olmali.</summary>
        private static PointerEventData AssertFirstHit(UiButton b)
        {
            EventSystem es = EventSystem.current;
            Assert.IsNotNull(es, "EventSystem yok");
            Vector2 p = ScreenCenter(b);
            Assert.That(p.x, Is.InRange(0f, Screen.width), b.name + " ekran disinda (x)");
            Assert.That(p.y, Is.InRange(0f, Screen.height), b.name + " ekran disinda (y)");

            var data = new PointerEventData(es) { position = p, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            es.RaycastAll(data, hits);
            Assert.IsNotEmpty(hits, b.name + " merkezinde (" + p + ", ekran " + Screen.width + "x" + Screen.height + ") hic vurus yok");
            GameObject first = hits[0].gameObject;
            GameObject receiver = ExecuteEvents.GetEventHandler<IPointerClickHandler>(first);
            Assert.AreSame(b.gameObject, receiver,
                b.name + " yerine ilk vurus: " + first.name + " (Canvas " + hits[0].module.name + ")");
            data.pointerCurrentRaycast = hits[0];
            data.pointerPressRaycast = hits[0];
            return data;
        }

        /// <summary>StandaloneInputModule'un fare/dokunma icin yaptigi zincir: down -> up -> click.</summary>
        private static void PointerClick(PointerEventData data)
        {
            GameObject go = data.pointerCurrentRaycast.gameObject;
            data.eligibleForClick = true;
            data.pressPosition = data.position;
            GameObject pressed = ExecuteEvents.ExecuteHierarchy(go, data, ExecuteEvents.pointerDownHandler);
            if (pressed == null) pressed = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            data.pointerPress = pressed;
            data.rawPointerPress = go;
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            GameObject clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            if (data.pointerPress == clickHandler && data.eligibleForClick)
                ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerClickHandler);
        }

        private static int ClickVia(UiButton b)
        {
            int n = 0;
            System.Action h = () => n++;
            b.Clicked += h;
            try { PointerClick(AssertFirstHit(b)); }
            finally { b.Clicked -= h; }
            return n;
        }

        [UnityTest]
        public IEnumerator Menu_PlayAndSound_ReceivePointerClick_OverPixelRenderer()
        {
            yield return LoadScene("Menu");
            Assert.IsNotNull(Object.FindFirstObjectByType<PixelRenderer>(), "PixelRenderer etkin olmali");
            UiRoot ui = UiRoot.Instance;
            UseMemorySave(ui);
            yield return WaitSettled(ui.Menu.SoundButton);

            bool before = ui.SoundEnabled;
            Assert.AreEqual(1, ClickVia(ui.Menu.SoundButton), "Ses dugmesi tiklamayi almadi");
            Assert.AreNotEqual(before, ui.SoundEnabled, "Ses tercihi degismedi");
            ui.SetSoundEnabled(before);

            yield return WaitSettled(ui.Menu.Play);
            Assert.AreEqual(1, ClickVia(ui.Menu.Play), "Oyna tiklamayi almadi");
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Level" && UiRoot.Instance != null, "Oyna -> Level");
        }

        [UnityTest]
        public IEnumerator Level_PauseResume_ReceivePointerClick_OverPixelRenderer()
        {
            yield return LoadScene("Level");
            Assert.IsNotNull(Object.FindFirstObjectByType<PixelRenderer>(), "PixelRenderer etkin olmali");
            UiRoot ui = UiRoot.Instance;
            UseMemorySave(ui);
            yield return WaitUntil(() => ui.Hud.IsShown, "HUD gorundu");
            yield return WaitSettled(ui.Hud.PauseButton);

            Assert.AreEqual(1, ClickVia(ui.Hud.PauseButton), "Duraklat tiklamayi almadi");
            Assert.IsTrue(ui.IsPaused, "Duraklamadi");

            yield return WaitSettled(ui.Pause.ResumeButton);
            Assert.AreEqual(1, ClickVia(ui.Pause.ResumeButton), "Devam tiklamayi almadi");
            Assert.IsFalse(ui.IsPaused, "Devam etmedi");
        }
    }
}
