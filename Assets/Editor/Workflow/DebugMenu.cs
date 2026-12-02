using Bendrunner.Core.Chase;
using Bendrunner.Core.Chunks;
using Bendrunner.Wiring;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools.Workflow
{
    /// <summary>Bolge atlamasi plani: kosunun baslayacagi mesafe (m) ve hiz egrisindeki sure (sn). Saf hesap: testlenir.</summary>
    public readonly struct ZoneJumpPlan
    {
        public readonly int Zone;
        public readonly float StartMeters;
        public readonly float StartRunSeconds;

        public ZoneJumpPlan(int zone, float startMeters, float startRunSeconds)
        {
            Zone = zone;
            StartMeters = startMeters;
            StartRunSeconds = startRunSeconds;
        }
    }

    /// <summary>
    /// Oynatma anahtarlari (yalniz Editor; oyun kodu degismez, yalniz mevcut genel alan/metotlar kullanilir).
    /// Hepsi Play modunda calisir. Zaman olcegi Play'den cikinca 1'e doner.
    /// </summary>
    [InitializeOnLoad]
    public static class DebugMenu
    {
        static DebugMenu()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.EnteredEditMode)
                    Time.timeScale = 1f;
            };
        }

        // ----------------------------------------------------------------- zaman olcegi

        [MenuItem(MenuPaths.TimeScaleHalf, false, 100)] static void TimeHalf() { SetTimeScale(0.5f); }
        [MenuItem(MenuPaths.TimeScaleOne, false, 101)] static void TimeOne() { SetTimeScale(1f); }
        [MenuItem(MenuPaths.TimeScaleDouble, false, 102)] static void TimeDouble() { SetTimeScale(2f); }

        [MenuItem(MenuPaths.TimeScaleHalf, true)] static bool VTimeHalf() { return ValidateTimeScale(MenuPaths.TimeScaleHalf, 0.5f); }
        [MenuItem(MenuPaths.TimeScaleOne, true)] static bool VTimeOne() { return ValidateTimeScale(MenuPaths.TimeScaleOne, 1f); }
        [MenuItem(MenuPaths.TimeScaleDouble, true)] static bool VTimeDouble() { return ValidateTimeScale(MenuPaths.TimeScaleDouble, 2f); }

        static bool ValidateTimeScale(string path, float scale)
        {
            Menu.SetChecked(path, EditorApplication.isPlaying && Mathf.Approximately(Time.timeScale, scale));
            return EditorApplication.isPlaying;
        }

        public static bool SetTimeScale(float scale)
        {
            if (!EditorApplication.isPlaying) return false;
            if (Time.timeScale <= 0f)
            {
                // Oyun kendi duraklatmasini kullaniyor (UiRoot: timeScale 0); olcegi ezmek duraklatmayi bozar.
                Debug.LogWarning("[Bendrunner] Oyun duraklatilmis (timeScale 0); once devam ettirin.");
                return false;
            }
            Time.timeScale = scale;
            return true;
        }

        // ----------------------------------------------------------------- bolge atlama

        [MenuItem(MenuPaths.JumpZone1, false, 120)] static void Zone1() { JumpToZone(1); }
        [MenuItem(MenuPaths.JumpZone2, false, 121)] static void Zone2() { JumpToZone(2); }
        [MenuItem(MenuPaths.JumpZone3, false, 122)] static void Zone3() { JumpToZone(3); }
        [MenuItem(MenuPaths.JumpZone4, false, 123)] static void Zone4() { JumpToZone(4); }
        [MenuItem(MenuPaths.JumpZone5, false, 124)] static void Zone5() { JumpToZone(5); }

        [MenuItem(MenuPaths.JumpZone1, true)] static bool VZone1() { return EditorApplication.isPlaying; }
        [MenuItem(MenuPaths.JumpZone2, true)] static bool VZone2() { return EditorApplication.isPlaying; }
        [MenuItem(MenuPaths.JumpZone3, true)] static bool VZone3() { return EditorApplication.isPlaying; }
        [MenuItem(MenuPaths.JumpZone4, true)] static bool VZone4() { return EditorApplication.isPlaying; }
        [MenuItem(MenuPaths.JumpZone5, true)] static bool VZone5() { return EditorApplication.isPlaying; }

        /// <summary>Bolge z'nin ilk metresinden baslayan kosu plani. zone 1..ZoneRules.BiomeCount disinda ArgumentOutOfRange.</summary>
        public static ZoneJumpPlan PlanZoneJump(int zone)
        {
            if (zone < 1 || zone > ZoneRules.BiomeCount) throw new System.ArgumentOutOfRangeException("zone");
            float meters = (zone - 1) * ZoneRules.ZoneMeters;
            return new ZoneJumpPlan(zone, meters, TimeToReach(meters));
        }

        /// <summary>Oyuncunun hiz egrisiyle verilen mesafeye ulasma suresi (sn); PlayMode testlerindeki TimeToReach ile ayni hesap.</summary>
        public static float TimeToReach(float meters)
        {
            var curve = new DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
            float t = 0f, d = 0f;
            while (d < meters)
            {
                d += curve.Speed(t) * 0.01f;
                t += 0.01f;
            }
            return t;
        }

        /// <summary>
        /// Dunyayi bolgenin basindan yeniden kurar (WorldStreamer.StartMeters / StartRunSeconds + Begin), oyuncunun hiz
        /// egrisini ayni sureye alir. Tek seferliktir: alanlar hemen sifirlanir, sonraki "yeniden basla" normal kosudur.
        /// Sinir: gokyuzu/tema (ThemeDirector) RunSession mesafesinden surulur ve degismez; yalniz parcalar, engel derisi
        /// ve zorluk atlar.
        /// </summary>
        public static bool JumpToZone(int zone)
        {
            if (!EditorApplication.isPlaying) return false;
            GameWiring wiring = Object.FindFirstObjectByType<GameWiring>();
            if (wiring == null || wiring.World == null || wiring.Player == null)
            {
                Debug.LogWarning("[Bendrunner] Bolge atlamasi icin Level sahnesi (GameWiring + WorldStreamer + PlayerController) gerekli.");
                return false;
            }
            ZoneJumpPlan plan = PlanZoneJump(zone);
            var world = wiring.World;
            float savedMeters = world.StartMeters, savedSeconds = world.StartRunSeconds;
            int savedForce = world.ForceZone;
            try
            {
                world.ForceZone = 0;
                world.StartMeters = plan.StartMeters;
                world.StartRunSeconds = plan.StartRunSeconds;
                wiring.Player.DebugSetRunSeconds(plan.StartRunSeconds);
                world.Begin(System.Environment.TickCount);
            }
            finally
            {
                world.StartMeters = savedMeters;
                world.StartRunSeconds = savedSeconds;
                world.ForceZone = savedForce;
            }
            Debug.Log("[Bendrunner] Bolge " + zone + ": dunya " + plan.StartMeters + " m'den yeniden kuruldu (hiz egrisi " +
                      plan.StartRunSeconds.ToString("F1") + " sn).");
            return true;
        }

        // ----------------------------------------------------------------- hareketi azalt

        [MenuItem(MenuPaths.ToggleReducedMotion, false, 140)]
        static void ToggleReducedMotion()
        {
            // persist: false: PlayerPrefs'e yazmaz; yalniz bu oturum.
            MotionSettings.Set(!MotionSettings.ReducedMotion, false);
            Debug.Log("[Bendrunner] Hareketi azalt: " + (MotionSettings.ReducedMotion ? "ACIK" : "kapali") + " (kaydedilmez).");
        }

        [MenuItem(MenuPaths.ToggleReducedMotion, true)]
        static bool ValidateToggleReducedMotion()
        {
            Menu.SetChecked(MenuPaths.ToggleReducedMotion, EditorApplication.isPlaying && MotionSettings.ReducedMotion);
            return EditorApplication.isPlaying;
        }

        // ----------------------------------------------------------------- Grumbo testi

        [MenuItem(MenuPaths.ForceStumble, false, 141)]
        static void ForceStumbleMenu() { ForceStumble(); }

        [MenuItem(MenuPaths.ForceStumble, true)]
        static bool ValidateForceStumble()
        {
            return EditorApplication.isPlaying && GameLogic._gameState == GameLogic.GameState.Playing;
        }

        /// <summary>
        /// Birinci sersemlemeyi zorlar (CollisionDetection.Resolve ile ayni yol: StumbleState.Strike + PlayerController.BeginStumble;
        /// StumbleStarted olayi Grumbo'yu surer). Zaten sersemlemis ya da dokunulmaz oyuncuda hicbir sey yapmaz
        /// (ikinci vurus oyunu bitirirdi; menu bunu yapmaz).
        /// </summary>
        public static bool ForceStumble()
        {
            if (!EditorApplication.isPlaying || GameLogic._gameState != GameLogic.GameState.Playing) return false;
            PlayerController pc = Object.FindFirstObjectByType<PlayerController>();
            if (pc == null) return false;
            if (pc.Stumble.IsRecovering || pc.Stumble.IsInvulnerable)
            {
                Debug.LogWarning("[Bendrunner] Zaten sersemlemis ya da dokunulmaz; zorlanmadi.");
                return false;
            }
            StrikeOutcome outcome = pc.Stumble.Strike(StrikeResult.Stumble);
            if (outcome != StrikeOutcome.Stumbled) return false;
            pc.BeginStumble(default(ContactInfo), false);
            Debug.Log("[Bendrunner] Sersemleme zorlandi (Grumbo yaklasir).");
            return true;
        }
    }
}
