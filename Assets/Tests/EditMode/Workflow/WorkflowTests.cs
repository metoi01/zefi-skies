using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Bendrunner.Core.Chunks;
using Bendrunner.EditorTools.Workflow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bendrunner.Tests.Workflow
{
    public class MenuRegistrationTests
    {
        static (string path, bool validate)[] MenuItemsIn(Assembly asm)
        {
            return asm.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .SelectMany(m => m.GetCustomAttributes<MenuItem>().Select(a => (a.menuItem, a.validate)))
                .ToArray();
        }

        [Test]
        public void EveryDeclaredPath_IsRegisteredExactlyOnce_AndNoStrayMenus()
        {
            var items = MenuItemsIn(typeof(MenuPaths).Assembly);
            string[] real = items.Where(i => !i.validate).Select(i => i.path).ToArray();
            CollectionAssert.AreEquivalent(MenuPaths.All, real);
            Assert.AreEqual(real.Length, real.Distinct().Count(), "Ayni menu yolu iki kez kayitli");
        }

        [Test]
        public void Paths_DoNotCollideWithAnyOtherBendrunnerMenu()
        {
            var ours = MenuPaths.All.ToHashSet();
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm == typeof(MenuPaths).Assembly || asm.IsDynamic) continue;
                string n = asm.GetName().Name;
                if (!n.StartsWith("Assembly-CSharp-Editor") && !n.StartsWith("Bendrunner.Editor")) continue;
                foreach (var item in MenuItemsIn(asm).Where(i => !i.validate))
                    Assert.IsFalse(ours.Contains(item.path), "Cakisma: " + item.path + " (" + n + ")");
            }
        }

        [Test]
        public void ExistingMenus_AreStillThere()
        {
            var all = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name == "Assembly-CSharp-Editor")
                .SelectMany(a => MenuItemsIn(a)).Where(i => !i.validate).Select(i => i.path).ToArray();
            CollectionAssert.Contains(all, "Bendrunner/Build Scenes");
            CollectionAssert.Contains(all, "Bendrunner/Apply Project Settings");
        }

        [Test]
        public void MenuPaths_AllLiveUnderBendrunner()
        {
            foreach (string p in MenuPaths.All)
            {
                StringAssert.StartsWith("Bendrunner/", p);
                Assert.IsFalse(p.EndsWith("/"), p);
            }
        }

        [Test]
        public void WorkflowAssembly_IsEditorOnly_AndNoRuntimeAssemblyReferencesIt()
        {
            string json = Regex.Replace(File.ReadAllText("Assets/Editor/Workflow/Bendrunner.Editor.Workflow.asmdef"), "\\s+", "");
            StringAssert.Contains("\"includePlatforms\":[\"Editor\"]", json);
            StringAssert.Contains("\"excludePlatforms\":[]", json);
            StringAssert.Contains("\"autoReferenced\":false", json);

            string name = typeof(MenuPaths).Assembly.GetName().Name;
            Assert.IsFalse(typeof(PlayerController).Assembly.GetReferencedAssemblies().Any(a => a.Name == name),
                "Oyun (Runtime) derlemesi Workflow'a bakmamali");
        }
    }

    public class SceneMenuTests
    {
        string _restore;

        [SetUp]
        public void SetUp()
        {
            _restore = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        }

        [TearDown]
        public void TearDown()
        {
            if (string.IsNullOrEmpty(_restore)) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            else EditorSceneManager.OpenScene(_restore, OpenSceneMode.Single);
        }

        static string ActivePath() { return UnityEngine.SceneManagement.SceneManager.GetActiveScene().path; }

        [Test]
        public void ScenePaths_MatchSceneBuilder()
        {
            Type sb = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Bendrunner.EditorTools.SceneBuilder", false)).First(t => t != null);
            Assert.AreEqual(sb.GetField("LevelPath").GetRawConstantValue(), BendrunnerMenu.LevelScenePath);
            Assert.AreEqual(sb.GetField("MenuPath").GetRawConstantValue(), BendrunnerMenu.MenuScenePath);
        }

        [Test]
        public void ExecuteMenuItem_OpenLevel_ThenOpenMenu_OpensTheScenes()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // temiz (kirli degil) baslangic
            Assert.IsTrue(EditorApplication.ExecuteMenuItem(MenuPaths.OpenLevel), "Menu kayitli degil: " + MenuPaths.OpenLevel);
            Assert.AreEqual(BendrunnerMenu.LevelScenePath, ActivePath());
            Assert.IsTrue(EditorApplication.ExecuteMenuItem(MenuPaths.OpenMenu), "Menu kayitli degil: " + MenuPaths.OpenMenu);
            Assert.AreEqual(BendrunnerMenu.MenuScenePath, ActivePath());
        }

        [Test]
        public void NonInteractiveOpen_RefusesWhenSceneIsDirty_AndKeepsIt()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("kaydedilmemis");
            EditorSceneManager.MarkSceneDirty(scene);
            LogAssert.Expect(LogType.Warning, new Regex("Kaydedilmemis"));
            Assert.IsFalse(BendrunnerMenu.TryOpenScene(BendrunnerMenu.LevelScenePath, false));
            Assert.IsNotNull(GameObject.Find("kaydedilmemis"), "Kirli sahne kaybolmamali");
            Assert.AreNotEqual(BendrunnerMenu.LevelScenePath, ActivePath());
        }

        [Test]
        public void MissingScene_LogsErrorAndReturnsFalse()
        {
            LogAssert.Expect(LogType.Error, new Regex("Sahne yok"));
            Assert.IsFalse(BendrunnerMenu.TryOpenScene("Assets/Scenes/Yok.unity", false));
        }
    }

    public class GameViewToolsTests
    {
        [Test]
        public void Presets_AreExactly9by16_Portrait_WithUniqueLabels()
        {
            Assert.GreaterOrEqual(GameViewTools.Presets.Count, 2);
            foreach (GameViewPreset p in GameViewTools.Presets)
            {
                Assert.AreEqual(p.Width * 16, p.Height * 9, p.Label);
                Assert.Greater(p.Height, p.Width, p.Label);
                StringAssert.StartsWith("Bendrunner 9:16 ", p.Label);
            }
            Assert.AreEqual(GameViewTools.Presets.Count, GameViewTools.Presets.Select(p => p.Label).Distinct().Count());
            Assert.AreEqual("Bendrunner 9:16 1080×1920", GameViewTools.Full.Label);
            Assert.AreEqual("Bendrunner 9:16 540×960", GameViewTools.Low.Label);
        }

        [Test]
        public void ReflectionTargets_ExistInThisUnityVersion()
        {
            CollectionAssert.IsEmpty(GameViewTools.MissingApiMembers(),
                "Unity surumu Game view API'sini degistirmis: belgede Device Simulator yolunu guncelleyin");
        }

        [Test]
        public void EnsurePresets_AddsThem_AndIsIdempotent()
        {
            string first, second;
            Assert.IsTrue(GameViewTools.EnsurePresets(out first), first);
            Assert.IsTrue(GameViewTools.EnsurePresets(out second), second);
            StringAssert.Contains("zaten var", second);
        }
    }

    public class DebugMenuTests
    {
        [Test]
        public void PlanZoneJump_StartsAtZoneBoundary_WithGrowingRunSeconds()
        {
            float lastSeconds = -1f;
            for (int z = 1; z <= ZoneRules.BiomeCount; z++)
            {
                ZoneJumpPlan plan = DebugMenu.PlanZoneJump(z);
                Assert.AreEqual((z - 1) * ZoneRules.ZoneMeters, plan.StartMeters);
                Assert.Greater(plan.StartRunSeconds, lastSeconds);
                lastSeconds = plan.StartRunSeconds;
            }
            Assert.AreEqual(0f, DebugMenu.PlanZoneJump(1).StartRunSeconds, 0.011f);
        }

        [Test]
        public void TimeToReach_IntegratesTheSpeedCurve()
        {
            // Hiz 12..26 m/sn: 600 m en az 23 sn, en cok 50 sn.
            float t = DebugMenu.TimeToReach(600f);
            Assert.That(t, Is.InRange(23f, 50f));
        }

        // Bolgeye atlama, oyuncunun gercek hiz egrisiyle (PlayerTuning.NewSpeedCurve) tutarli olmali: egriyi TimeToReach'in
        // dondurdugu sureye kadar ince adimla integre edince varilan mesafe istenen mesafe olur (0,01 sn adim ve float toplama hatasi < 1,5 m).
        [TestCase(600f)]
        [TestCase(3000f)]
        [TestCase(6000f)]
        public void TimeToReach_DistanceUnderGameSpeedCurveMatchesRequest(float meters)
        {
            DifficultyCurve curve = PlayerTuning.NewSpeedCurve();
            float t = DebugMenu.TimeToReach(meters);
            double d = 0.0;
            const double dt = 0.001;
            for (double x = 0.0; x < t; x += dt) d += curve.Speed((float)x) * dt;
            Assert.AreEqual(meters, d, 1.5, "t=" + t);
        }

        [TestCase(0)]
        [TestCase(6)]
        [TestCase(-1)]
        public void PlanZoneJump_RejectsZonesOutsideTheBiomes(int zone)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DebugMenu.PlanZoneJump(zone));
        }

        [Test]
        public void PlayOnlyShortcuts_DoNothingInEditMode()
        {
            float scale = Time.timeScale;
            Assert.IsFalse(DebugMenu.SetTimeScale(2f));
            Assert.AreEqual(scale, Time.timeScale);
            Assert.IsFalse(DebugMenu.JumpToZone(3));
            Assert.IsFalse(DebugMenu.ForceStumble());
        }
    }

    public class BuildMenuTests
    {
        [Test]
        public void BuildScriptsMethodsAndPaths_ResolveByName()
        {
            Assert.IsNotNull(BuildMenu.ResolveMethod(BuildMenu.AndroidMethod), "BuildScripts.BuildAndroidAab bulunamadi");
            Assert.IsNotNull(BuildMenu.ResolveMethod(BuildMenu.WebGLMethod), "BuildScripts.BuildWebGL bulunamadi");
            Assert.IsNull(BuildMenu.ResolveMethod("YokBoyleBirMetot"));
            StringAssert.EndsWith(".aab", BuildMenu.ResolveOutputPath(BuildMenu.AndroidPathField));
            Assert.IsNotEmpty(BuildMenu.ResolveOutputPath(BuildMenu.WebGLPathField));
        }

        [Test]
        public void BuildOutputs_AreProjectRelative_UnderBuilds()
        {
            foreach (string field in new[] { BuildMenu.AndroidPathField, BuildMenu.WebGLPathField })
            {
                string path = BuildMenu.ResolveOutputPath(field);
                Assert.IsFalse(Path.IsPathRooted(path), field + " mutlak yol: " + path);
                StringAssert.StartsWith("Builds/", path, field);
            }
        }

        [Test]
        public void BuildOutputs_EnvironmentVariable_OverridesDefault()
        {
            MethodInfo m = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(BuildMenu.BuildScriptsType, false);
                if (t != null) { m = t.GetMethod("OutputPath", BindingFlags.Public | BindingFlags.Static); break; }
            }
            Assert.IsNotNull(m, "BuildScripts.OutputPath bulunamadi");
            const string env = "ZEFI_TEST_BUILD_OUT";
            try
            {
                Environment.SetEnvironmentVariable(env, null);
                Assert.AreEqual("Builds/WebGL", m.Invoke(null, new object[] { env, "Builds/WebGL" }));
                Environment.SetEnvironmentVariable(env, "D:/out/web");
                Assert.AreEqual("D:/out/web", m.Invoke(null, new object[] { env, "Builds/WebGL" }));
            }
            finally { Environment.SetEnvironmentVariable(env, null); }
        }
    }
}
