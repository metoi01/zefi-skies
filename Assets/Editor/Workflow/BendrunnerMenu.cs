using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bendrunner.EditorTools.Workflow
{
    /// <summary>
    /// Editorde oynatma/inceleme: Level ya da Menu sahnesini acar, istenirse Play'e girer.
    /// Kaydedilmemis sahne degisikligi varsa (etkilesimli kullanimda) Unity'nin kaydet-sor penceresi cikar;
    /// batchmode'da pencere yoktur: kirli sahne varsa islem reddedilir (veri kaybi yok).
    /// Sahne yollari SceneBuilder.MenuPath/LevelPath ile ayni (test dogrular; asmdef Assembly-CSharp-Editor'a bakamaz).
    /// </summary>
    public static class BendrunnerMenu
    {
        public const string LevelScenePath = "Assets/Scenes/Level.unity";
        public const string MenuScenePath = "Assets/Scenes/Menu.unity";

        [MenuItem(MenuPaths.PlayLevel, false, 10)]
        public static void PlayLevel() { PlayScene(LevelScenePath, !Application.isBatchMode); }

        [MenuItem(MenuPaths.PlayMenu, false, 11)]
        public static void PlayMenu() { PlayScene(MenuScenePath, !Application.isBatchMode); }

        [MenuItem(MenuPaths.OpenLevel, false, 30)]
        public static void OpenLevel() { TryOpenScene(LevelScenePath, !Application.isBatchMode); }

        [MenuItem(MenuPaths.OpenLevel, true)]
        static bool ValidateOpenLevel() { return !EditorApplication.isPlayingOrWillChangePlaymode; }

        [MenuItem(MenuPaths.OpenMenu, false, 31)]
        public static void OpenMenu() { TryOpenScene(MenuScenePath, !Application.isBatchMode); }

        [MenuItem(MenuPaths.OpenMenu, true)]
        static bool ValidateOpenMenu() { return !EditorApplication.isPlayingOrWillChangePlaymode; }

        /// <summary>
        /// Sahneyi acar (tek sahne). interactive: kirli sahne icin kaydet-sor penceresi; false ise kirli sahnede reddeder.
        /// Oynatma suruyorsa acmaz (once durdurun). true: sahne acildi.
        /// </summary>
        public static bool TryOpenScene(string scenePath, bool interactive)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Bendrunner] Oynatma surerken sahne acilmaz; once Play'i durdurun.");
                return false;
            }
            if (!File.Exists(scenePath))
            {
                Debug.LogError("[Bendrunner] Sahne yok: " + scenePath + ". Once 'Bendrunner/Build Scenes' calistirin.");
                return false;
            }
            if (interactive)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            }
            else if (HasDirtyScene())
            {
                Debug.LogWarning("[Bendrunner] Kaydedilmemis sahne degisikligi var; pencere yok (batchmode), acilmadi.");
                return false;
            }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            return true;
        }

        /// <summary>
        /// Sahneyi acar ve Play'e girer (batchmode'da Play'e girilmez: yalniz acar). Oynatma suruyorsa once durdurur,
        /// editor moduna dondugunde acip yeniden baslatir (yeniden baslatma = "Play Level" yeniden basmak).
        /// </summary>
        public static bool PlayScene(string scenePath, bool interactive)
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.playModeStateChanged += ResumeAfterStop;
                _pendingScene = scenePath;
                _pendingInteractive = interactive;
                EditorApplication.isPlaying = false;
                return true;
            }
            if (!TryOpenScene(scenePath, interactive)) return false;
            if (!Application.isBatchMode) EditorApplication.EnterPlaymode();
            return true;
        }

        static string _pendingScene;
        static bool _pendingInteractive;

        static void ResumeAfterStop(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= ResumeAfterStop;
            string path = _pendingScene;
            _pendingScene = null;
            if (path != null) PlayScene(path, _pendingInteractive);
        }

        /// <summary>Acik sahnelerden herhangi biri kaydedilmemis degisiklik tasiyor mu.</summary>
        public static bool HasDirtyScene()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) return true;
            return false;
        }
    }
}
