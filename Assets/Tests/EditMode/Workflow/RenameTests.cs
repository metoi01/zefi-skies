using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Bendrunner.Tests.Workflow
{
    /// <summary>
    /// Oyunun gorunen adi "Zefi Skies" (eski calisma adi Bendrunner; arada Pastel Isles denendi). Karakterin gorunen adi Zefi (eski Pufo). Ic yapi (namespace, asmdef, shader adi,
    /// SaveData anahtari) bilerek eski adda kalir; yalniz kullaniciya gorunen yerler ve paket kimligi denetlenir.
    /// </summary>
    public class RenameTests
    {
        [Test]
        public void PlayerSettings_ProductName_ZefiSkies()
        {
            Assert.AreEqual("Zefi Skies", PlayerSettings.productName);
        }

        [Test]
        public void PlayerSettings_PackageId_ZefiSkies_AndroidAndIos()
        {
            Assert.AreEqual("com.metoi01.zefiskies", PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android));
            Assert.AreEqual("com.metoi01.zefiskies", PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS));
            string src = File.ReadAllText(Path.Combine(Application.dataPath, "Editor/Assembly/ProjectConfigurator.cs"));
            StringAssert.Contains("ApplicationId = \"com.metoi01.zefiskies\"", src);
        }

        [Test]
        public void ProjectConfigurator_ProductNameSabiti_PastelIsles()
        {
            // Editor derlemesi bu asmdef'ten gorunmez: kaynak metin okunur.
            string src = File.ReadAllText(Path.Combine(Application.dataPath, "Editor/Assembly/ProjectConfigurator.cs"));
            StringAssert.Contains("ProductName = \"Zefi Skies\"", src);
        }

        [Test]
        public void UiStrings_GorunenMetinlerde_PufoYok_EskiAdlarYok()
        {
            foreach (System.Reflection.FieldInfo f in typeof(Bendrunner.UI.UiStrings).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (f.FieldType != typeof(string)) continue;
                string v = ((string)f.GetValue(null)).ToLowerInvariant();
                foreach (string old in new[] { "pufo", "bendrunner", "pastel isles" })
                    StringAssert.DoesNotContain(old, v, "UiStrings." + f.Name + " eski ad iceriyor");
            }
        }

        [Test]
        public void KullaniciyaGorunenBelgeler_ZefiAdlari_EskiAdlarYok()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            // README, CREDITS ve derleme notu: kod yolu/ic ad (Assets/Scripts/Pufo, Bendrunner ad alani ve editor menusu) kalir;
            // README'nin "## Naming" bolumu eski adlari bilerek aciklar ve kontrolden cikarilir. Gorunen ad kalmaz.
            foreach (string rel in new[] { "README.md", "CREDITS.md", "docs/build.md" })
            {
                string t = File.ReadAllText(Path.Combine(root, rel));
                t = Regex.Replace(t, @"(?ms)^## Naming\b.*?(?=^## |\z)", "");
                t = Regex.Replace(t, @"Assets/Scripts/Pufo|bendrunner[\w\-./]*", "", RegexOptions.IgnoreCase);
                string lower = t.ToLowerInvariant();
                StringAssert.DoesNotContain("pufo", lower, rel);
                StringAssert.DoesNotContain("bendrunner", lower, rel);
                StringAssert.DoesNotContain("pastel isles", lower, rel);
            }
            StringAssert.Contains("Zefi Skies", File.ReadAllText(Path.Combine(root, "README.md")));
        }

        [Test]
        public void WebGlSablonu_YeniAdVar_EskiAdGorunurMetindeYok_VeSablonKlasoruVar()
        {
            string html = File.ReadAllText(Path.Combine(Application.dataPath, "WebGLTemplates/Bendrunner/index.html"));
            StringAssert.Contains("Zefi Skies", html);
            StringAssert.Contains("{{{ PRODUCT_NAME }}}", html);   // sekme basligi productName'den gelir
            // Gorunur kisim: <script>, <style> ve yorumlar atilir (ic anahtar "bendrunner-audio" ve yorumlar bilerek kalir).
            string visible = Regex.Replace(html, @"<script[\s\S]*?</script>|<style[\s\S]*?</style>|<!--[\s\S]*?-->", "");
            StringAssert.DoesNotContain("bendrunner", visible.ToLowerInvariant());
            StringAssert.DoesNotContain("pastel isles", visible.ToLowerInvariant());
            StringAssert.DoesNotContain("pufo", visible.ToLowerInvariant());
            // Sablon klasor adi 'Bendrunner' kalir; PlayerSettings.WebGL.template onu gostermeli.
            string template = PlayerSettings.WebGL.template;
            StringAssert.StartsWith("PROJECT:", template);
            string folder = template.Substring("PROJECT:".Length);
            Assert.IsTrue(File.Exists(Path.Combine(Application.dataPath, "WebGLTemplates", folder, "index.html")), "sablon klasoru yok: " + template);
        }
    }
}
