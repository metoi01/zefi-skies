using System.Collections;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Gercek Level sahnesinde ThemeDirector: Gece'de paylasilan dunya malzemelerine serin golge, baska temada sicak golge
    /// yazilir; malzeme ornegi ayni kalir (yeni malzeme ya da draw call yok).
    /// </summary>
    public class WorldShadePlayTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return UnloadAll();
        }

        private static void AssertShade(Material m, Color mid, Color dark, string where)
        {
            Assert.AreEqual(mid.r, m.GetColor("_ShadeMid").r, 1e-3f, where + " orta r");
            Assert.AreEqual(mid.b, m.GetColor("_ShadeMid").b, 1e-3f, where + " orta b");
            Assert.AreEqual(dark.r, m.GetColor("_ShadeDark").r, 1e-3f, where + " koyu r");
            Assert.AreEqual(dark.b, m.GetColor("_ShadeDark").b, 1e-3f, where + " koyu b");
        }

        [UnityTest]
        public IEnumerator Night_UsesCoolShade_OtherThemesWarm_SameMaterialInstances()
        {
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            yield return Frames(10);
            w.enabled = false;
            w.Theme.ReducedMotion = true;

            Material outlined = WorldMaterials.Outlined;
            Material plain = WorldMaterials.Plain;
            Material decor = DecorFactory.WorldDecorMaterial;
            float m = ThemeTuning.MetersPerTheme, tr = ThemeTuning.TransitionMeters;

            w.Theme.Distance = 10f; // Sabah
            yield return Frames(3);
            AssertShade(outlined, WorldShade.Mid, WorldShade.Dark, "sabah outlined");
            AssertShade(plain, WorldShade.Mid, WorldShade.Dark, "sabah plain");

            w.Theme.Distance = m * 4f + (m - tr) * 0.5f; // Gece (saf)
            yield return Frames(3);
            Assert.AreEqual(4, w.Theme.CurrentTheme);
            AssertShade(outlined, WorldShade.NightMid, WorldShade.NightDark, "gece outlined");
            AssertShade(plain, WorldShade.NightMid, WorldShade.NightDark, "gece plain");
            AssertShade(decor, WorldShade.NightMid, WorldShade.NightDark, "gece decor");

            w.Theme.Distance = m * 2f + (m - tr) * 0.5f; // Gun batimi (saf)
            yield return Frames(3);
            AssertShade(outlined, WorldShade.Mid, WorldShade.Dark, "gun batimi outlined");
            AssertShade(decor, WorldShade.Mid, WorldShade.Dark, "gun batimi decor");

            Assert.AreSame(outlined, WorldMaterials.Outlined, "malzeme ornegi degismedi");
            Assert.AreSame(plain, WorldMaterials.Plain, "malzeme ornegi degismedi");
        }
    }
}
