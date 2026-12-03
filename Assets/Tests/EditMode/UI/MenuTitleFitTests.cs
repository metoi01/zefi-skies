using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Oyun adi "Zefi Skies" (10 karakter; Pastel Isles denemesi 12 idi). Harfler dik (LetterTilt 0): rotasyonlu piksel harf kenarda tirtik uretir: kivrik menu basligi kullanilabilir genislige sigmali.
    /// Kullanilabilir genislik = baslik yuvasi (MenuView: 1040 kanvas birimi; cerceve her ekranda 1080 birim genis,
    /// SafeFrame). Gerekli genislik = harf kutularinin (donusleriyle) kapladigi yatay aralik, telefon (390 px),
    /// masaustu (1280x720 -> 405 px'lik dikey cerceve) ve 1x olceginde, o olcegin tam-piksel yazi boyutuyla.
    /// </summary>
    public class MenuTitleFitTests
    {
        // UiRoot.Build reads the real saved game data; isolate it from the machine running the tests.
        private readonly PrefsIsolation _prefs = new PrefsIsolation();

        [SetUp]
        public void SetUp() { _prefs.Begin(); }

        [TearDown]
        public void TearDown() { _prefs.End(); }

        private static float RequiredWidth(CurvedText title)
        {
            float min = float.MaxValue, max = float.MinValue;
            var corners = new Vector3[4];
            foreach (var t in title.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                t.rectTransform.GetWorldCorners(corners);
                foreach (Vector3 c in corners)
                {
                    float x = title.transform.InverseTransformPoint(c).x;
                    min = Mathf.Min(min, x);
                    max = Mathf.Max(max, x);
                }
            }
            return max - min;
        }

        [Test]
        public void MenuBasligi_Telefon390_Masaustu1280_VeBirOlcekte_SlotaSigar()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                CurvedText title = root.Menu.Title;
                float available = ((RectTransform)title.transform).sizeDelta.x;
                Assert.GreaterOrEqual(available, 1000f, "baslik yuvasi okunamadi");
                Assert.LessOrEqual(available, SafeFrame.ReferenceWidth, "yuva cerceveden genis olamaz");

                foreach (float px in new[] { 390f, 405f, 1080f })
                {
                    title.Relayout(px / SafeFrame.ReferenceWidth);
                    float required = RequiredWidth(title);
                    TestContext.WriteLine("baslik gerekli genislik @" + px + " px cerceve: " + required.ToString("F1") + " / " + available);
                    Assert.LessOrEqual(required, available, "'" + UiStrings.Title + "' " + px + " px'lik cercevede yuvaya sigmiyor");
                }
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        [Test]
        public void MenuBasligi_HarflerDik_KemerYalnizDikeyKonum()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                CurvedText title = root.Menu.Title;
                Assert.AreEqual(0f, title.LetterTilt, "baslik harfleri yay tegetine donmez");
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var l in title.LastLayout) { minY = Mathf.Min(minY, l.Y); maxY = Mathf.Max(maxY, l.Y); }
                Assert.Greater(maxY - minY, 20f, "kemer korunur (dikey konum farki)");
                foreach (var t in title.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                    Assert.AreEqual(0f, Mathf.DeltaAngle(0f, t.rectTransform.localEulerAngles.z), 1e-3f, t.name + " dik olmali");
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }

        [Test]
        public void MenuBasligi_ZefiSkies_MenudeKurulur()
        {
            UiRoot root = UiRoot.Build();
            try
            {
                Assert.AreEqual("Zefi Skies", UiStrings.Title);
                Assert.AreEqual("Zefi Skies", root.Menu.Title.Content);
                Assert.AreEqual(10, root.Menu.Title.LetterCount);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
        }
    }
}
