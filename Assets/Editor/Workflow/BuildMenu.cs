using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools.Workflow
{
    /// <summary>
    /// Mevcut BuildScripts (Assets/Editor/Build) icin onay pencereli menu sarmalayicilari. BuildScripts'e dokunulmaz.
    /// Bu asmdef onceden tanimli Assembly-CSharp-Editor'a dogrudan bakamaz: tur ve metotlar ADLA bulunur
    /// (BuildMenuTests ad degisirse kirilir). Derleme mantigi, ayarlar ve cikti yollari BuildScripts'te kalir.
    /// </summary>
    public static class BuildMenu
    {
        public const string BuildScriptsType = "Bendrunner.EditorTools.BuildScripts";
        public const string AndroidMethod = "BuildAndroidAab";
        public const string WebGLMethod = "BuildWebGL";
        public const string AndroidPathField = "AndroidOutputPath";
        public const string WebGLPathField = "WebGLOutputDir";

        [MenuItem(MenuPaths.BuildAndroid, false, 200)]
        public static void BuildAndroid()
        {
            Run("Android AAB (debug-signed)", AndroidMethod, AndroidPathField,
                "IL2CPP + ARM64, Gradle; Unity'nin debug anahtariyla imzalanir (yayin anahtari yok). " +
                "Aktif derleme hedefi Android'e gecer (ilk seferde uzun surebilir).");
        }

        [MenuItem(MenuPaths.BuildWebGL, false, 201)]
        public static void BuildWebGL()
        {
            Run("WebGL", WebGLMethod, WebGLPathField,
                "Cikti klasoru ONCE SILINIR. Aktif derleme hedefi WebGL'e gecer (ilk seferde uzun surebilir).");
        }

        [MenuItem(MenuPaths.BuildAndroid, true)] static bool ValidateAndroid() { return Idle(); }
        [MenuItem(MenuPaths.BuildWebGL, true)] static bool ValidateWebGL() { return Idle(); }

        static bool Idle() { return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling; }

        /// <summary>BuildScripts metodunu bulur; yoksa null (test icin acik).</summary>
        public static MethodInfo ResolveMethod(string methodName)
        {
            Type t = ResolveType();
            return t == null ? null : t.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        }

        /// <summary>BuildScripts'in sabit cikti yolu; yoksa null.</summary>
        public static string ResolveOutputPath(string fieldName)
        {
            Type t = ResolveType();
            FieldInfo f = t == null ? null : t.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            return f != null && f.IsLiteral ? f.GetRawConstantValue() as string : null;
        }

        static Type ResolveType()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(BuildScriptsType, false);
                if (t != null) return t;
            }
            return null;
        }

        static void Run(string title, string methodName, string pathField, string note)
        {
            MethodInfo method = ResolveMethod(methodName);
            if (method == null)
            {
                Debug.LogError("[Bendrunner] BuildScripts." + methodName + " bulunamadi; derleme baslatilmadi.");
                return;
            }
            string output = ResolveOutputPath(pathField) ?? "(BuildScripts'te tanimli)";
            string message = title + " derlemesi baslatilsin mi?\n\nCikti: " + output + "\n\n" + note +
                             "\n\nDerleme sirasinda ProjectSettings degisir (commit'e koymayin) ve editor mesgul olur.";
            if (!EditorUtility.DisplayDialog("Bendrunner: " + title, message, "Derle", "Vazgec")) return;
            method.Invoke(null, null);
        }
    }
}
