using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Proje/oyuncu ayarlarini kodla yazar (tekrar calistirmak ayni sonucu verir).
    /// Renk uzayi bilerek DEGISTIRILMEZ (kose rengi + PixelToon dengesi mevcut degere gore ayarli); yalniz loglanir.
    /// Batchmode: -executeMethod Bendrunner.EditorTools.ProjectConfigurator.Apply
    /// </summary>
    public static class ProjectConfigurator
    {
        public const string ProductName = "Zefi Skies";
        public const string CompanyName = "metoi01";
        // Android paket kimligi ve iOS bundle kimligi ayni.
        public const string ApplicationId = "com.metoi01.zefiskies";
        // Hedef 24 idi; Unity 6.3 en az 25 kabul ediyor (24 verilince hata loglayip 25 yazar).
        public const int AndroidMinSdk = 25;
        public const int AndroidTargetSdk = 36;

        /// <summary>Always Included Shaders'a eklenenler (Shader.Find ile aranan her shader burada olmali).</summary>
        public static readonly string[] RequiredShaders =
        {
            "Bendrunner/PixelToon",
            "Bendrunner/PixelToonPlain",
            "Bendrunner/PixelToonShell",
            "Sprites/Default",
            "UI/Default",
            "Unlit/Color"
        };

        [MenuItem("Bendrunner/Apply Project Settings")]
        public static void Apply()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, ApplicationId);
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)AndroidMinSdk;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)AndroidTargetSdk;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // AAB: EditorUserBuildSettings Library'de saklanir (depoya girmez); derleme betigi de ayarlamali.
            EditorUserBuildSettings.buildAppBundle = true;

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.template = "APPLICATION:Default";

            EnsureAlwaysIncludedShaders();
            EnsureTags();

            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectConfigurator] uygulandi. Renk uzayi (korundu): " + PlayerSettings.colorSpace +
                      "; Android min " + PlayerSettings.Android.minSdkVersion + " hedef " + PlayerSettings.Android.targetSdkVersion);
        }

        /// <summary>Oyunun kullandigi etiketler (sirayla; eksik olan sona eklenir, var olanlar yerinde kalir).</summary>
        public static readonly string[] RequiredTags =
        {
            "Obstacle", "Coin", "Ground", "CoinPowerUp", "JumpPowerUp", "InvinciblePowerUp", "MagnetPowerUp"
        };

        /// <summary>TagManager'a eksik etiketleri ekler (deterministik: RequiredTags sirasi).</summary>
        public static void EnsureTags()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            SerializedProperty tags = so.FindProperty("tags");
            bool changed = false;
            foreach (string tag in RequiredTags)
            {
                bool found = false;
                for (int i = 0; i < tags.arraySize; i++)
                    if (tags.GetArrayElementAtIndex(i).stringValue == tag) { found = true; break; }
                if (found) continue;
                tags.InsertArrayElementAtIndex(tags.arraySize);
                tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
                changed = true;
            }
            if (changed) so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void EnsureAlwaysIncludedShaders()
        {
            Object gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (gs == null)
            {
                Debug.LogError("[ProjectConfigurator] GraphicsSettings.asset bulunamadi");
                return;
            }
            var so = new SerializedObject(gs);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            var present = new HashSet<Shader>();
            for (int i = 0; i < list.arraySize; i++)
            {
                Shader s = list.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (s != null) present.Add(s);
            }
            foreach (string name in RequiredShaders)
            {
                Shader s = Shader.Find(name);
                if (s == null)
                {
                    Debug.LogError("[ProjectConfigurator] shader bulunamadi: " + name);
                    continue;
                }
                if (present.Contains(s)) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = s;
                present.Add(s);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
