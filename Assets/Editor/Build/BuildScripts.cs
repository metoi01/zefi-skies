using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// WebGL ve Android (AAB) yayin derlemeleri. Batchmode:
    ///   -executeMethod Bendrunner.EditorTools.BuildScripts.BuildWebGL
    ///   -executeMethod Bendrunner.EditorTools.BuildScripts.BuildAndroidAab
    /// Hata olursa log'a "[BuildScripts] BUILD FAILED: neden" yazar ve cikis kodu 1 ile cikar.
    /// Sahneler EditorBuildSettings'ten alinir (SceneBuilder.BuildAll doldurur). Ciktilar depoya girmez.
    /// </summary>
    public static class BuildScripts
    {
        // Varsayilan ciktilar proje kokune gore (Builds/ depoya girmez, .gitignore). Ortam degiskeni
        // ZEFI_WEBGL_OUT / ZEFI_ANDROID_OUT verilirse onun yolu kullanilir.
        public const string WebGLOutputDir = "Builds/WebGL";
        public const string AndroidOutputPath = "Builds/Android/zefi-skies-debugsigned.aab";
        public const string WebGLOutputEnv = "ZEFI_WEBGL_OUT";
        public const string AndroidOutputEnv = "ZEFI_ANDROID_OUT";

        /// <summary>Ortam degiskeni doluysa onu, degilse varsayilan yolu dondurur.</summary>
        public static string OutputPath(string envVar, string fallback)
        {
            string v = Environment.GetEnvironmentVariable(envVar);
            return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
        }

        /// <summary>
        /// WebGL yayin ayarlari tek yerde. Hedef: GitHub Pages (ozel Content-Encoding basligi veremez) + itch.io
        /// + iPhone Safari (bellek siki).
        /// </summary>
        public static class WebGLSettings
        {
            // GitHub Pages ".br/.gz" icin Content-Encoding basligi koyamaz; sikistirma kapali (aktarim sikistirmasini sunucuya birakir).
            public const WebGLCompressionFormat Compression = WebGLCompressionFormat.Disabled;
            // Fallback JS'i yalniz sikistirilmis dosyalar icindir; Disabled ile gereksiz, kod boyutu ve karmasiklik ekler.
            public const bool DecompressionFallback = false;
            // None: C# try/catch calismaz, her istisna oyunu oldurur. ExplicitlyThrown: yalniz "throw" ile atilan
            // istisnalar yakalanir (NullReference/dizi siniri yakalanmaz), None'a yakin boyut/hiz. Platform
            // cagrilarinda (PlayerPrefs, ses, jslib) guvenlik agi kalsin diye bu dengeyi sectik.
            public const WebGLExceptionSupport Exceptions = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            // Medium: ucuncu taraf kod yok; gereksiz yonetilen kodu atar, High'in yansima kirilmasi riskini almaz.
            public const ManagedStrippingLevel Stripping = ManagedStrippingLevel.Medium;
            public const bool StripEngineCode = true;
            // Wasm kod bicimi: boyut oncelikli, LTO'suz (derleme suresi makul).
            public const UnityEditor.WebGL.WasmCodeOptimization CodeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;
            public const WebGLDebugSymbolMode DebugSymbols = WebGLDebugSymbolMode.Off;

            // iPhone Safari sekme basina bellek siki: kucuk baslangic, yuzde-artisli (geometrik) buyume, makul tavan.
            // Tavan 256 MB: iOS Safari'de buyuk "maximum" rezervi bazi cihazlarda ayirma hatasi verebilir; oyun kucuk.
            // Calisma sirasinda bellek yetmezse 512'ye cikarilir (docs/build.md).
            public const int InitialMemoryMB = 32;
            public const WebGLMemoryGrowthMode GrowthMode = WebGLMemoryGrowthMode.Geometric;
            public const float GeometricGrowthStep = 0.2f; // her buyumede +%20
            public const int GeometricGrowthCapMB = 64;    // tek buyume adimi en fazla 64 MB
            public const int MaximumMemoryMB = 256;

            public static void Apply()
            {
                PlayerSettings.WebGL.compressionFormat = Compression;
                PlayerSettings.WebGL.decompressionFallback = DecompressionFallback;
                PlayerSettings.WebGL.exceptionSupport = Exceptions;
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, Stripping);
                PlayerSettings.stripEngineCode = StripEngineCode;
                PlayerSettings.WebGL.debugSymbolMode = DebugSymbols;
                UnityEditor.WebGL.UserBuildSettings.codeOptimization = CodeOptimization;

                PlayerSettings.WebGL.initialMemorySize = InitialMemoryMB;
                PlayerSettings.WebGL.memoryGrowthMode = GrowthMode;
                PlayerSettings.WebGL.geometricMemoryGrowthStep = GeometricGrowthStep;
                PlayerSettings.WebGL.memoryGeometricGrowthCap = GeometricGrowthCapMB;
                PlayerSettings.WebGL.maximumMemorySize = MaximumMemoryMB;

                EditorUserBuildSettings.development = false;

                // Kendi sablonumuz: tuval tum gorunur alani doldurur, telefonda kirpilma/kaydirma yok
                // (Assets/WebGLTemplates/Bendrunner/index.html).
                PlayerSettings.WebGL.template = Template;
                Privacy.Apply();
            }

            public const string Template = "PROJECT:Bendrunner";
        }

        /// <summary>Iki hedefte ortak: veri gonderimi kapali, Unity acilis ekrani kapali, gereksiz internet izni yok.</summary>
        public static class Privacy
        {
            public static void Apply()
            {
                // Unity Player Analytics (oyuncu cihaz verisi Unity'ye gider): oyunun ihtiyaci yok, kapali.
                // Genel API yok (PlayerSettings.submitAnalytics internal): serilestirilmis alan yazilir.
                var ps = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
                SerializedProperty analytics = ps.FindProperty("submitAnalytics");
                if (analytics != null) { analytics.boolValue = false; ps.ApplyModifiedPropertiesWithoutUndo(); }
                // Unity 6 Personal'da acilis ekrani istege bagli (duyuru; resmi kaynaktan dogrulanmadi).
                // Editor kabul etmezse geri acar: log satiri hangisinin oldugunu yazar.
                PlayerSettings.SplashScreen.show = false;
                Debug.Log("[BuildScripts] SplashScreen.show=" + PlayerSettings.SplashScreen.show +
                          " submitAnalytics=" + (analytics != null ? analytics.boolValue.ToString() : "alan yok"));
                // Oyun ag kullanmaz: Android "Internet Access = Not Required" (INTERNET izni zorlanmaz).
                PlayerSettings.Android.forceInternetPermission = false;
            }
        }

        public static void BuildWebGL()
        {
            Run("WebGL", () =>
            {
                ProjectConfigurator.Apply();
                WebGLSettings.Apply();
                string dir = OutputPath(WebGLOutputEnv, WebGLOutputDir);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                return Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, dir);
            });
        }

        public static void BuildAndroidAab()
        {
            Run("Android AAB", () =>
            {
                ProjectConfigurator.Apply(); // IL2CPP + ARM64 + paket kimligi + buildAppBundle
                Privacy.Apply();
                EditorUserBuildSettings.buildAppBundle = true;
                EditorUserBuildSettings.development = false;
                EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
                // Yayin anahtari YOK: Unity'nin urettigi debug anahtariyla imzalanir (~/.android/debug.keystore).
                // Bu betik hicbir anahtar deposu yazmaz ya da Assets'e koymaz.
                PlayerSettings.Android.useCustomKeystore = false;
                string aab = OutputPath(AndroidOutputEnv, AndroidOutputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(aab)));
                if (File.Exists(aab)) File.Delete(aab);
                return Build(BuildTarget.Android, BuildTargetGroup.Android, aab);
            });
        }

        static string Build(BuildTarget target, BuildTargetGroup group, string location)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
                return "EditorBuildSettings'te etkin sahne yok (once SceneBuilder.BuildAll calistirin)";

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                target = target,
                targetGroup = group,
                locationPathName = location,
                options = BuildOptions.None
            };

            // Gradle/IL2CPP hatalari BuildReport'a her zaman girmez; derleme sirasindaki hata loglarini toplariz.
            var logged = new System.Collections.Generic.List<string>();
            Application.LogCallback capture = (msg, stack, type) =>
            {
                if ((type == LogType.Error || type == LogType.Exception) && logged.Count < 6)
                    logged.Add(msg.Split('\n')[0]);
            };
            Application.logMessageReceived += capture;
            BuildReport report;
            try { report = BuildPipeline.BuildPlayer(options); }
            finally { Application.logMessageReceived -= capture; }
            BuildSummary sum = report.summary;
            Debug.Log("[BuildScripts] " + target + " sonuc=" + sum.result + " sure=" + sum.totalTime +
                      " boyut=" + (sum.totalSize / (1024.0 * 1024.0)).ToString("F2") + " MB hata=" + sum.totalErrors +
                      " uyari=" + sum.totalWarnings);
            if (sum.result == BuildResult.Succeeded) return null;

            var sb = new StringBuilder("sonuc " + sum.result);
            foreach (BuildStep step in report.steps)
                foreach (BuildStepMessage m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception)
                        sb.Append("\n  - ").Append(step.name).Append(": ").Append(m.content);
            foreach (string line in logged) sb.Append("\n  - log: ").Append(line);
            return sb.ToString();
        }

        static void Run(string name, Func<string> build)
        {
            string error;
            try { error = build(); }
            catch (Exception e) { error = e.GetType().Name + ": " + e.Message; Debug.LogException(e); }

            if (error == null)
            {
                Debug.Log("[BuildScripts] BUILD SUCCEEDED: " + name);
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }
            Debug.LogError("[BuildScripts] BUILD FAILED: " + name + ": " + error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
