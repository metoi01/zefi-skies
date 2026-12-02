using System.Collections.Generic;

namespace Bendrunner.EditorTools.Workflow
{
    /// <summary>
    /// Bendrunner menu yollari tek yerde (testler kayit ve cakisma icin bunu okur). Yalniz Editor
    /// (Bendrunner.Editor.Workflow asmdef: includePlatforms = Editor); oyun derlemesine girmez.
    /// Mevcut menuler: "Bendrunner/Apply Project Settings", "Build Scenes", "Audio/Build Catalog", "Flow/Capture",
    /// "Pufo/Capture", "Vfx/Capture": bu sinifin yollari onlarla cakismaz (MenuPathsTests dogrular).
    /// </summary>
    public static class MenuPaths
    {
        public const string PlayLevel = "Bendrunner/Play Level";
        public const string PlayMenu = "Bendrunner/Play Menu";
        public const string OpenLevel = "Bendrunner/Open Level";
        public const string OpenMenu = "Bendrunner/Open Menu";

        public const string GameView916 = "Bendrunner/Game View/9:16";
        public const string GameView916Low = "Bendrunner/Game View/9:16 (540x960)";
        public const string GameViewAddPresets = "Bendrunner/Game View/Add 9:16 Presets";

        public const string TimeScaleHalf = "Bendrunner/Debug/Time Scale 0.5x";
        public const string TimeScaleOne = "Bendrunner/Debug/Time Scale 1x";
        public const string TimeScaleDouble = "Bendrunner/Debug/Time Scale 2x";
        public const string JumpZone1 = "Bendrunner/Debug/Jump to Zone 1";
        public const string JumpZone2 = "Bendrunner/Debug/Jump to Zone 2";
        public const string JumpZone3 = "Bendrunner/Debug/Jump to Zone 3";
        public const string JumpZone4 = "Bendrunner/Debug/Jump to Zone 4";
        public const string JumpZone5 = "Bendrunner/Debug/Jump to Zone 5";
        public const string ToggleReducedMotion = "Bendrunner/Debug/Toggle Reduced Motion";
        public const string ForceStumble = "Bendrunner/Debug/Kill Grumbo test: force stumble";

        public const string BuildAndroid = "Bendrunner/Build/Android AAB (debug-signed)";
        public const string BuildWebGL = "Bendrunner/Build/WebGL";

        /// <summary>Bu asmdef'in kaydettigi tum yollar (test: hepsi kayitli ve tekil).</summary>
        public static IReadOnlyList<string> All { get; } = new[]
        {
            PlayLevel, PlayMenu, OpenLevel, OpenMenu,
            GameView916, GameView916Low, GameViewAddPresets,
            TimeScaleHalf, TimeScaleOne, TimeScaleDouble,
            JumpZone1, JumpZone2, JumpZone3, JumpZone4, JumpZone5,
            ToggleReducedMotion, ForceStumble,
            BuildAndroid, BuildWebGL
        };
    }
}
