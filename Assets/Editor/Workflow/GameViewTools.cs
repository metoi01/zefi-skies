using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.EditorTools.Workflow
{
    /// <summary>Game gorunumu icin dikey (9:16) hazir boyut tanimi. Saf veri: testlenir.</summary>
    public readonly struct GameViewPreset
    {
        public readonly int Width;
        public readonly int Height;

        public GameViewPreset(int width, int height) { Width = width; Height = height; }

        /// <summary>Acilir listede gorunen taban metin (Unity sonuna " (WxH)" ekler). Carpi isareti: U+00D7.</summary>
        public string Label { get { return "Bendrunner 9:16 " + Width + "×" + Height; } }
    }

    /// <summary>
    /// Game gorunumu 9:16 dikey cozunurluk hazir ayarlari. Unity'nin GameViewSizes'i genel API degildir: yansima (reflection)
    /// ile eklenir/secilir. Surumde API degisirse sessizce bozulmaz: uyari yazar ve Device Simulator adimini hatirlatir
    /// (README, Development). "Low Resolution Aspect Ratios" ve "Maximize on Play" ayarlarina DOKUNULMAZ
    /// (yalniz boyut dizini secilir).
    /// </summary>
    [InitializeOnLoad]
    public static class GameViewTools
    {
        public static readonly GameViewPreset Full = new GameViewPreset(1080, 1920);
        public static readonly GameViewPreset Low = new GameViewPreset(540, 960);
        public static IReadOnlyList<GameViewPreset> Presets { get; } = new[] { Full, Low };

        // GameViewSizeType: AspectRatio = 0, FixedResolution = 1 (dahili sabit; surum degisirse test yakalar).
        const int FixedResolution = 1;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static GameViewTools()
        {
            // Etki alani kucuk: eksik hazir ayari sessizce ekler (var olani yinelemez). Hata olursa yalniz log.
            EditorApplication.delayCall += () =>
            {
                string msg;
                if (!Application.isBatchMode) EnsurePresets(out msg);
            };
        }

        [MenuItem(MenuPaths.GameView916, false, 50)]
        public static void Select916() { Report(SelectPreset(Full)); }

        [MenuItem(MenuPaths.GameView916Low, false, 51)]
        public static void Select916Low() { Report(SelectPreset(Low)); }

        [MenuItem(MenuPaths.GameViewAddPresets, false, 52)]
        public static void AddPresets()
        {
            string msg;
            EnsurePresets(out msg);
            Report(msg);
        }

        static void Report(string message)
        {
            if (message == null) return;
            if (message.StartsWith("HATA", StringComparison.Ordinal)) Debug.LogWarning("[Bendrunner] " + message);
            else Debug.Log("[Bendrunner] " + message);
        }

        // ----------------------------------------------------------------- hazir ayarlari ekle

        /// <summary>Eksik hazir ayarlari mevcut grup(Android/Standalone...) listesine ekler. true: hepsi var.</summary>
        public static bool EnsurePresets(out string message)
        {
            try
            {
                object group = CurrentGroup(out object sizes);
                if (group == null) { message = ApiMissing("GameViewSizes"); return false; }
                int added = 0;
                foreach (GameViewPreset p in Presets)
                {
                    if (IndexOf(group, p) >= 0) continue;
                    if (!AddCustomSize(group, p)) { message = ApiMissing("GameViewSize"); return false; }
                    added++;
                }
                if (added > 0) sizes.GetType().GetMethod("SaveToHDD", Any)?.Invoke(sizes, null);
                message = added == 0 ? "9:16 hazir ayarlari zaten var." : added + " adet 9:16 hazir ayari eklendi.";
                return true;
            }
            catch (Exception e)
            {
                message = "HATA: Game view boyutlari eklenemedi (" + e.GetType().Name + ": " + e.Message + "). " + Fallback;
                return false;
            }
        }

        /// <summary>Hazir ayari ekler (yoksa) ve Game gorunumunde secer. Mesaj "HATA..." ile baslarsa basarisiz.</summary>
        public static string SelectPreset(GameViewPreset preset)
        {
            try
            {
                string msg;
                if (!EnsurePresets(out msg)) return msg;
                object group = CurrentGroup(out object sizes);
                int index = IndexOf(group, preset);
                if (index < 0) return ApiMissing("GameViewSizeGroup");

                Type gameViewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
                if (gameViewType == null) return ApiMissing("GameView");
                EditorWindow window = FindOrOpenGameView(gameViewType);
                if (window == null) return "HATA: Game penceresi acilamadi. " + Fallback;

                PropertyInfo prop = gameViewType.GetProperty("selectedSizeIndex", Any);
                if (prop != null && prop.CanWrite) prop.SetValue(window, index);
                else
                {
                    MethodInfo cb = gameViewType.GetMethod("SizeSelectionCallback", Any);
                    if (cb == null) return ApiMissing("GameView.selectedSizeIndex");
                    cb.Invoke(window, new object[] { index, null });
                }
                window.Repaint();
                return "Game gorunumu: " + preset.Label + " (" + preset.Width + "x" + preset.Height + ") secildi.";
            }
            catch (Exception e)
            {
                return "HATA: Game boyutu secilemedi (" + e.GetType().Name + ": " + e.Message + "). " + Fallback;
            }
        }

        const string Fallback = "Yedek yol: Window > General > Device Simulator ile dikey bir cihaz secin " +
                                "(README, Development bolumu).";

        static string ApiMissing(string what)
        {
            return "HATA: Bu Unity surumunde " + what + " yansima ile bulunamadi. " + Fallback;
        }

        static EditorWindow FindOrOpenGameView(Type gameViewType)
        {
            UnityEngine.Object[] open = Resources.FindObjectsOfTypeAll(gameViewType);
            if (open != null && open.Length > 0) return (EditorWindow)open[0];
            return EditorWindow.GetWindow(gameViewType);
        }

        // ----------------------------------------------------------------- yansima yardimcilari

        /// <summary>GameViewSizes tekilinden gecerli platform grubunu verir; bulunamazsa null.</summary>
        static object CurrentGroup(out object sizes)
        {
            sizes = null;
            Type t = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSizes");
            if (t == null) return null;
            Type single = typeof(ScriptableSingleton<>).MakeGenericType(t);
            PropertyInfo instance = single.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            sizes = instance != null ? instance.GetValue(null) : null;
            if (sizes == null) return null;
            PropertyInfo groupType = t.GetProperty("currentGroupType", Any);
            MethodInfo getGroup = t.GetMethod("GetGroup", Any);
            if (groupType == null || getGroup == null) return null;
            return getGroup.Invoke(sizes, new[] { groupType.GetValue(sizes) });
        }

        static int IndexOf(object group, GameViewPreset p)
        {
            Type g = group.GetType();
            MethodInfo count = g.GetMethod("GetTotalCount", Any);
            MethodInfo get = g.GetMethod("GetGameViewSize", Any);
            if (count == null || get == null) return -1;
            int n = (int)count.Invoke(group, null);
            for (int i = 0; i < n; i++)
            {
                object size = get.Invoke(group, new object[] { i });
                if (size == null) continue;
                Type s = size.GetType();
                int w = Convert.ToInt32(s.GetProperty("width", Any)?.GetValue(size));
                int h = Convert.ToInt32(s.GetProperty("height", Any)?.GetValue(size));
                int type = Convert.ToInt32(s.GetProperty("sizeType", Any)?.GetValue(size));
                string text = s.GetProperty("baseText", Any)?.GetValue(size) as string;
                if (w == p.Width && h == p.Height && type == FixedResolution && text == p.Label) return i;
            }
            return -1;
        }

        static bool AddCustomSize(object group, GameViewPreset p)
        {
            Type sizeType = typeof(Editor).Assembly.GetType("UnityEditor.GameViewSize");
            if (sizeType == null) return false;
            ConstructorInfo ctor = sizeType.GetConstructors(Any).FirstOrDefault(c => c.GetParameters().Length == 4);
            MethodInfo add = group.GetType().GetMethod("AddCustomSize", Any);
            if (ctor == null || add == null) return false;
            ParameterInfo[] ps = ctor.GetParameters();
            object size = ctor.Invoke(new object[]
            {
                Enum.ToObject(ps[0].ParameterType, FixedResolution), p.Width, p.Height, p.Label
            });
            add.Invoke(group, new[] { size });
            return true;
        }

        /// <summary>Test icin: yansima yolunun dayandigi uyeler bu surumde var mi. Eksik uyelerin adlari (bos = hepsi tamam).</summary>
        public static IReadOnlyList<string> MissingApiMembers()
        {
            var missing = new List<string>();
            Assembly editorAsm = typeof(Editor).Assembly;
            Type sizes = editorAsm.GetType("UnityEditor.GameViewSizes");
            Type group = editorAsm.GetType("UnityEditor.GameViewSizeGroup");
            Type size = editorAsm.GetType("UnityEditor.GameViewSize");
            Type view = editorAsm.GetType("UnityEditor.GameView");
            if (sizes == null) missing.Add("GameViewSizes");
            else
            {
                if (sizes.GetProperty("currentGroupType", Any) == null) missing.Add("GameViewSizes.currentGroupType");
                if (sizes.GetMethod("GetGroup", Any) == null) missing.Add("GameViewSizes.GetGroup");
            }
            if (group == null) missing.Add("GameViewSizeGroup");
            else
                foreach (string m in new[] { "GetTotalCount", "GetGameViewSize", "AddCustomSize" })
                    if (group.GetMethod(m, Any) == null) missing.Add("GameViewSizeGroup." + m);
            if (size == null) missing.Add("GameViewSize");
            else
            {
                foreach (string p in new[] { "width", "height", "sizeType", "baseText" })
                    if (size.GetProperty(p, Any) == null) missing.Add("GameViewSize." + p);
                if (!size.GetConstructors(Any).Any(c => c.GetParameters().Length == 4)) missing.Add("GameViewSize(4 args)");
            }
            if (view == null) missing.Add("GameView");
            else if (view.GetProperty("selectedSizeIndex", Any) == null && view.GetMethod("SizeSelectionCallback", Any) == null)
                missing.Add("GameView.selectedSizeIndex|SizeSelectionCallback");
            return missing;
        }
    }
}
