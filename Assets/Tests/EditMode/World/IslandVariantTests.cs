using System.Collections.Generic;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.BiomeDecor
{
    // Dunya cesitliligi: biyom basina ada varyantlari, yel degirmeni, biyom-mesafe kurali, renk kurali.
    public class IslandVariantTests
    {
        private const int VertexBudget = 1200; // paylasilan mesh basina (gorunur kose toplami 60 000'in cok altinda)

        private static bool Same(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }

        private static bool Near(Color32 a, Color32 b, int tol)
        {
            return Mathf.Abs(a.r - b.r) <= tol && Mathf.Abs(a.g - b.g) <= tol && Mathf.Abs(a.b - b.b) <= tol;
        }

        /// <summary>
        /// Izinli renkler (biyoma ozgu): yalniz o biyomun ThemeData alanlari ve +-%8 parlaklik turevleri. Tek istisna:
        /// zeplin fener noktalari (CoinLight), extra ile verilir.
        /// </summary>
        internal static bool IsAllowedColor(Color32 c, int biome, params Color32[] extra)
        {
            foreach (Color32 e in extra) if (Same(c, e)) return true;
            foreach (Color32 f in Fields(ThemeData.At(biome)))
            {
                if (Same(c, f)) return true;
                for (float k = 0.92f; k <= 1.0801f; k += 0.005f)
                    if (Near(c, DecorFactory.Tone(f, k), 1)) return true;
            }
            return false;
        }

        private static IEnumerable<Color32> Fields(ThemeData t)
        {
            yield return t.SkyTop; yield return t.SkyMid; yield return t.Horizon;
            yield return t.CloudLight; yield return t.CloudBase; yield return t.CloudMid; yield return t.CloudShade;
            yield return t.RoadPink; yield return t.RoadCream; yield return t.RoadEdge;
            yield return t.IslandGrass; yield return t.IslandSoil;
        }

        private static bool HasColor(Mesh m, Color32 c)
        {
            foreach (Color32 v in m.colors32) if (Same(v, c)) return true;
            return false;
        }

        [Test]
        public void VariantTable_Sabah3_OthersTwo_ContiguousAndRoundTrips()
        {
            Assert.AreEqual(5, IslandFactory.BiomeCount);
            Assert.AreEqual(11, IslandFactory.VariantCount, "3 + 4 biyom x 2");
            int sum = 0;
            int[] expectedCount = { 3, 2, 2, 2, 2 };
            int[] expectedFirst = { 0, 3, 5, 7, 9 };
            for (int b = 0; b < 5; b++)
            {
                Assert.AreEqual(expectedCount[b], IslandFactory.VariantsIn(b), "biyom " + b);
                Assert.AreEqual(expectedFirst[b], IslandFactory.FirstVariant(b), "biyom " + b);
                for (int i = 0; i < IslandFactory.VariantsIn(b); i++)
                    Assert.AreEqual(b, IslandFactory.BiomeOfVariant(IslandFactory.FirstVariant(b) + i));
                sum += IslandFactory.VariantsIn(b);
            }
            Assert.AreEqual(IslandFactory.VariantCount, sum);
            Assert.AreEqual(3, IslandFactory.SabahVariants);
        }

        [Test]
        public void BiomeAt_FollowsThemeMap_TransitionStartsNextBiome()
        {
            Assert.AreEqual(0, IslandFactory.BiomeAt(0f));
            Assert.AreEqual(0, IslandFactory.BiomeAt(ThemeTuning.MetersPerTheme - ThemeTuning.TransitionMeters), "gecis baslamadi");
            Assert.AreEqual(1, IslandFactory.BiomeAt(ThemeTuning.MetersPerTheme - ThemeTuning.TransitionMeters + 5f), "gecis basladi: siradaki biyom");
            Assert.AreEqual(1, IslandFactory.BiomeAt(ThemeTuning.MetersPerTheme + 10f));
            Assert.AreEqual(4, IslandFactory.BiomeAt(ThemeTuning.MetersPerTheme * 4f + 100f));
            Assert.AreEqual(0, IslandFactory.BiomeAt(ThemeTuning.MetersPerTheme * 5f + 100f), "5 biyomdan sonra basa doner");
            Assert.AreEqual(0, IslandFactory.BiomeAt(-5f));
            Assert.AreEqual(0, IslandFactory.BiomeAt(float.NaN));
        }

        [Test]
        public void EveryVariant_HasMesh_UnderBudget_NoCollider_FloatsAndWindmillRotor()
        {
            for (int v = 0; v < IslandFactory.VariantCount; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsNotNull(m, "varyant " + v);
                Assert.Greater(m.vertexCount, 200, "varyant " + v);
                Assert.LessOrEqual(m.vertexCount, VertexBudget, "varyant " + v + " kose butcesi");
                Assert.AreEqual(v, IslandFactory.VariantOfMesh(m));

                GameObject go = IslandFactory.Create(v);
                try
                {
                    Assert.AreEqual(0, go.GetComponentsInChildren<Collider>(true).Length, "ada oynanmaz: varyant " + v);
                    Assert.IsNotNull(go.GetComponent<IslandFloat>());
                    int rotors = go.GetComponentsInChildren<WindmillRotor>(true).Length;
                    Assert.AreEqual(IslandFactory.HasWindmill(v) ? 1 : 0, rotors, "varyant " + v);
                    Assert.AreSame(m, go.GetComponent<MeshFilter>().sharedMesh);
                }
                finally { Object.DestroyImmediate(go); }
            }
            Assert.IsTrue(IslandFactory.HasWindmill(5) && IslandFactory.HasWindmill(6), "yel degirmeni yalniz Gun batimi adalarinda");
            Assert.AreEqual(2, CountWindmills(), "tam iki yel degirmeni varyanti");
        }

        private static int CountWindmills()
        {
            int n = 0;
            for (int v = 0; v < IslandFactory.VariantCount; v++) if (IslandFactory.HasWindmill(v)) n++;
            return n;
        }

        [Test]
        public void SabahVariants_KeepTodaysLook_GrassSoilAndTreeBalls()
        {
            for (int v = 0; v < 3; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                foreach (Color32 c in m.colors32)
                    Assert.IsTrue(Same(c, Palette.IslandGrass) || Same(c, Palette.IslandSoil) || Same(c, Palette.Accent),
                        "Sabah adasi yalniz cim, toprak, agac-topu: varyant " + v);
                Assert.IsTrue(HasColor(m, Palette.IslandGrass));
            }
            // agac sayisi = varyant: agac-topu yuz sayisi artar
            int balls0 = CountColor(IslandFactory.GetMesh(0), Palette.Accent);
            int balls1 = CountColor(IslandFactory.GetMesh(1), Palette.Accent);
            int balls2 = CountColor(IslandFactory.GetMesh(2), Palette.Accent);
            Assert.AreEqual(0, balls0);
            Assert.Greater(balls1, 0);
            Assert.Greater(balls2, balls1);
        }

        private static int CountColor(Mesh m, Color32 c)
        {
            int n = 0;
            foreach (Color32 v in m.colors32) if (Same(v, c)) n++;
            return n;
        }

        [Test]
        public void BiomeIslands_CarryTheirBiomesFeature_ColorsFromThemeData()
        {
            // Nane: cimli ada + nane yaprak catisi (RoadEdge ve RoadPink basik kureler)
            ThemeData mint = ThemeData.At(1);
            for (int v = 3; v <= 4; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsTrue(HasColor(m, mint.CloudMid), "nane ada ust yuzu solgun nane v" + v);
                Assert.IsFalse(HasColor(m, mint.IslandGrass), "nane adasi sari-yesil cim tasimaz (adacayi payi) v" + v);
                Assert.IsTrue(HasColor(m, mint.RoadEdge), "nane yaprak catisi (alt) v" + v);
                Assert.IsTrue(HasColor(m, mint.RoadPink), "nane yaprak catisi (ust) v" + v);
            }
            // Gun batimi: yel degirmeni govdesi krem, cati kenar rengi
            ThemeData sunset = ThemeData.At(2);
            for (int v = 5; v <= 6; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsTrue(HasColor(m, sunset.RoadCream), "degirmen govdesi v" + v);
                Assert.IsTrue(HasColor(m, sunset.RoadEdge), "degirmen cati v" + v);
            }
            // Alacakaranlik: beyaz kar kubbesi + cam
            ThemeData dusk = ThemeData.At(3);
            for (int v = 7; v <= 8; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsTrue(HasColor(m, dusk.CloudLight), "kar kubbesi v" + v);
                Assert.IsTrue(HasColor(m, dusk.IslandGrass), "cam v" + v);
            }
            // Gece: kristal sutun CloudLight
            ThemeData night = ThemeData.At(4);
            for (int v = 9; v <= 10; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsTrue(HasColor(m, night.CloudLight), "kristal sutun v" + v);
                Assert.IsTrue(HasColor(m, DecorFactory.Tone(night.CloudLight, 1.08f)), "kristal tepesi v" + v);
            }
        }

        [Test]
        public void BiomeIslands_VariantsDifferFromEachOther()
        {
            var counts = new HashSet<string>();
            for (int v = 0; v < IslandFactory.VariantCount; v++)
            {
                Mesh m = IslandFactory.GetMesh(v);
                Assert.IsTrue(counts.Add(m.vertexCount + "/" + m.bounds.size.ToString("F2")), "varyant " + v + " baskasinin ayni");
            }
        }

        [Test]
        public void AllBiomeIslandsAndRotor_OnlyThemeDataColors_Within8PercentBrightness()
        {
            for (int v = IslandFactory.SabahVariants; v < IslandFactory.VariantCount; v++)
            {
                int biome = IslandFactory.BiomeOfVariant(v);
                foreach (Color32 c in IslandFactory.GetMesh(v).colors32)
                    Assert.IsTrue(IsAllowedColor(c, biome), "ada v" + v + " (biyom " + biome + ") renk " + c);
            }
            GameObject w = IslandFactory.Create(5);
            try
            {
                Mesh rotor = w.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                foreach (MeshFilter mf in w.GetComponentsInChildren<MeshFilter>(true))
                    foreach (Color32 c in mf.sharedMesh.colors32)
                        Assert.IsTrue(IsAllowedColor(c, 2), "pervane (Gun batimi) renk " + c);
                Assert.IsNotNull(rotor);
            }
            finally { Object.DestroyImmediate(w); }
        }

        [Test]
        public void Recolor_OnlyRepaintsSabahIslands_BiomeIslandsKeepTheirOwnColors()
        {
            ThemeData night = ThemeData.At(4);
            Color32[] mintBefore = IslandFactory.GetMesh(3).colors32;
            Color32[] from = { Palette.RoadPink, Palette.RoadCream, Palette.RoadEdge, Palette.IslandGrass, Palette.IslandSoil };
            Color32[] to = { night.RoadPink, night.RoadCream, night.RoadEdge, night.IslandGrass, night.IslandSoil };
            try
            {
                IslandFactory.Recolor(from, to);
                Assert.IsTrue(HasColor(IslandFactory.GetMesh(1), night.IslandGrass), "Sabah adasi tema rengini aldi");
                Color32[] mintAfter = IslandFactory.GetMesh(3).colors32;
                Assert.AreEqual(mintBefore.Length, mintAfter.Length);
                for (int i = 0; i < mintBefore.Length; i++)
                    Assert.IsTrue(Same(mintBefore[i], mintAfter[i]), "Nane adasi degismemeli: kose " + i);
            }
            finally { IslandFactory.Recolor(new Color32[0], new Color32[0]); }
            Assert.IsTrue(HasColor(IslandFactory.GetMesh(1), Palette.IslandGrass), "ozgun renklere donuldu");
        }

        // ---------------------------------------------------------------- yel degirmeni kanatlari

        [Test]
        public void WindmillRotor_SpinsSlowly_ViaVolanModel()
        {
            GameObject island = IslandFactory.Create(5);
            try
            {
                WindmillRotor r = island.GetComponentInChildren<WindmillRotor>(true);
                const float dt = 1f / 60f;
                r.Step(dt, false); // faz + ilk adim
                float start = r.AngleDegrees;
                float travelled = 0f;
                float prev = start;
                float maxOmega = 0f;
                float firstOmega = r.Omega;
                for (int i = 0; i < 60 * 20; i++)
                {
                    r.Step(dt, false);
                    travelled += Mathf.Abs(Mathf.DeltaAngle(prev, r.AngleDegrees));
                    prev = r.AngleDegrees;
                    maxOmega = Mathf.Max(maxOmega, r.Omega);
                }
                Assert.Less(firstOmega, 0.2f, "volan sifirdan yavasca hizlanir (anlik donus yok)");
                Assert.Greater(travelled, 360f * 0.5f, "20 sn'de en az yarim tur");
                Assert.Less(travelled, 360f * 2f, "yavas doner (en cok 2 tur / 20 sn)");
                float limit = RotorBodyLimit();
                Assert.LessOrEqual(maxOmega, limit * 1.15f, "hiz ruzgar sinirini asmaz (agir volan, asma yok)");
            }
            finally { Object.DestroyImmediate(island); }
        }

        private static float RotorBodyLimit()
        {
            return Bendrunner.Sky.RotorBody.WindOmega * (1f + Bendrunner.Sky.RotorBody.GustFraction);
        }

        [Test]
        public void WindmillRotor_ReducedMotion_StopsAndKeepsAngle_ResumesAfter()
        {
            GameObject island = IslandFactory.Create(6);
            try
            {
                WindmillRotor r = island.GetComponentInChildren<WindmillRotor>(true);
                const float dt = 1f / 60f;
                for (int i = 0; i < 60 * 5; i++) r.Step(dt, false);
                Assert.Greater(r.Omega, 0.1f, "kontrol: doner");

                r.Step(dt, true);
                float frozen = r.AngleDegrees;
                for (int i = 0; i < 120; i++) r.Step(dt, true);
                Assert.AreEqual(frozen, r.AngleDegrees, 1e-4f, "ReducedMotion: kanatlar durur");
                Assert.AreEqual(0f, r.Omega, 1e-6f);

                for (int i = 0; i < 120; i++) r.Step(dt, false);
                Assert.AreNotEqual(frozen, r.AngleDegrees, "bayrak kalkinca yeniden doner");
            }
            finally { Object.DestroyImmediate(island); }
        }

        [Test]
        public void WindmillRotor_FacesCamera_BladesStayInFrontOfTower()
        {
            GameObject island = IslandFactory.Create(5);
            try
            {
                island.transform.position = new Vector3(20f, 5f, 100f);
                island.transform.rotation = Quaternion.Euler(0f, 137f, 0f); // streamer rastgele doner
                island.transform.localScale = Vector3.one * 2.5f;
                WindmillRotor r = island.GetComponentInChildren<WindmillRotor>(true);
                r.Step(1f / 60f, false);
                Vector3 hub = island.transform.TransformPoint(r.HubLocal);
                Assert.Less(r.transform.position.z, hub.z, "pervane govdenin onunde (dunya -Z, kameraya dogru)");
                Assert.AreEqual(hub.x, r.transform.position.x, 1e-3f);
                Assert.AreEqual(hub.y, r.transform.position.y, 1e-3f);
                Vector3 normal = r.transform.rotation * Vector3.forward;
                Assert.AreEqual(1f, Mathf.Abs(normal.z), 1e-4f, "kanat duzlemi kameraya bakar (ada yaw'indan bagimsiz)");
            }
            finally { Object.DestroyImmediate(island); }
        }
    }
}
