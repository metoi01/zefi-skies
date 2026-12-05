using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Vagon gorseli: mesh butcesi (&lt;= 300 kose, modul &lt;= 120), tek pass malzeme,
    /// 5 biyom icin 5 mesh (ayni vagon silueti, biyom boyasi), ust yuz her yol rengine karsi dE >= 15 (CIE76) ve adacayindan uzak,
    /// cati = govdenin gri tonu, rampa = az doygun ahsap (govdeden dar), basamak bandi, rampa ucu noktalar, yan ve uc yuz = biyom boyasi
    /// + koyu esik/tekerlek, vagon ayrintilari (koyu buyuk tekerlekler, pencereler, on/arka uc pencereleri), mesh yuksekligi GroundField (Deck) profiliyle
    /// ayni ve ObstacleFactory kaydi (tag, trigger, yan duvarlar). Mutasyonlar (elle denendi, kirmizi dondu): rampa yuksekligi
    /// 0,9 x; ust yuz rengi = yol kremi; Wagon IsPlain disi (WorldOutlined 2 pass); rampa rengi = ust yuz.
    /// </summary>
    public class WagonFactoryTests
    {
        private const byte Front = ObstacleFlags.RampFront;
        private const byte Back = ObstacleFlags.RampBack;
        private const byte Both = ObstacleFlags.RampFront | ObstacleFlags.RampBack;

        // ---------------------------------------------------------------- butce

        // 300 = dinamik toplu cizimin kose siniri (asilinca her vagon ayri draw call; olculdu: 330-340 koseyle 3 vagon +3 draw call).
        [Test]
        public void EveryMesh_IsAtMostThreeHundredVertices_AcrossLengthsFlagsAndBiomes()
        {
            byte[] flagSets = { 0, Front, Back, Both };
            int worst = 0;
            string worstName = "";
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                for (int f = 0; f < flagSets.Length; f++)
                {
                    for (float len = 12f; len <= 30f + 1e-3f; len += 0.5f)
                    {
                        Mesh m = WagonFactory.GetMesh(b, len, flagSets[f]);
                        Assert.LessOrEqual(m.vertexCount, 300,
                            m.name + " " + m.vertexCount + " kose (sinir 300)");
                        if (m.vertexCount > worst) { worst = m.vertexCount; worstName = m.name; }
                    }
                }
            }
            TestContext.WriteLine("[WAGON] en buyuk mesh " + worst + " kose (" + worstName + ")");
        }

        [Test]
        public void ModuleAndRamp_AreAtMostOneHundredTwentyVertices_PerBiome()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                int module = WagonFactory.ModuleVertexCount(b);
                int ramp = WagonFactory.RampVertexCount(b);
                TestContext.WriteLine("[WAGON] biyom " + b + ": modul " + module + " kose, rampa " + ramp + " kose");
                Assert.Greater(module, 0);
                Assert.Greater(ramp, 0);
                Assert.LessOrEqual(module, 120, "modul biyom " + b);
                Assert.LessOrEqual(ramp, 120, "rampa biyom " + b);
            }
        }

        [Test]
        public void SharedMesh_SameKeyReturnsSameInstance_LengthIsModulesNotScale()
        {
            Mesh a = WagonFactory.GetMesh(1, 24f, Front);
            Assert.AreSame(a, WagonFactory.GetMesh(1, 24f, Front), "paylasilan mesh (havuzdaki vagonlar ayni mesh'i kullanir)");
            // Uzunluk olcekle degil geometriyle: mesh sinirlari tam uzunluk (on rampa 0, uc z = uzunluk).
            Assert.AreEqual(24f, a.bounds.max.z, 0.01f, "arka uc z = uzunluk");
            Mesh b17 = WagonFactory.GetMesh(1, 17f, Front);
            Assert.AreNotSame(a, b17);
            Assert.AreEqual(17f, b17.bounds.max.z, 0.01f);
            Assert.Less(b17.vertexCount, a.vertexCount, "daha kisa vagon daha az modul");
        }

        [Test]
        public void Warm_BuildsEveryLibraryWagonForAllFiveBiomes()
        {
            WagonFactory.Warm();
            bool any = false;
            foreach (Phrase p in PatternLibrary.All)
                foreach (PhraseItem item in p.Items)
                {
                    if (item.Kind != ObstacleKind.Wagon) continue;
                    any = true;
                    for (int b = 0; b < ZoneRules.BiomeCount; b++)
                        Assert.IsNotNull(WagonFactory.GetMesh(b, item.Depth, item.Flags), p.Id + " biyom " + b);
                }
            Assert.IsTrue(any, "kutuphanede vagon kalibi var");
        }

        // ---------------------------------------------------------------- malzeme

        [Test]
        public void Material_IsSinglePass_PixelToonPlainOrShell_NeverOutlined()
        {
            Material m = WagonFactory.Material;
            Assert.IsNotNull(m);
            Assert.IsTrue(m.shader.name == "Bendrunner/PixelToonPlain" || m.shader.name == "Bendrunner/PixelToonShell",
                "tek pass shader: " + m.shader.name);
            Assert.AreEqual(1, m.passCount, "tek pass (WorldOutlined 2 pass yasak)");
            Assert.AreNotSame(WorldMaterials.Outlined, m);
            Assert.AreEqual(WagonFactory.RenderQueue, m.renderQueue, "vagonlar ayri kuyrukta: ardisik cizilip tek toplu cizime girer (olcum +1 draw call)");

            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, b);
                try
                {
                    Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
                    Assert.AreEqual(1, rs.Length, "vagon tek renderer (biyom " + b + ")");
                    Assert.AreEqual(1, rs[0].sharedMaterial.passCount, "biyom " + b + " tek pass");
                    Assert.AreNotSame(WorldMaterials.Outlined, rs[0].sharedMaterial);
                    Assert.AreSame(WagonFactory.Material, rs[0].sharedMaterial, "tum vagonlar tek malzemeyi paylasir");
                    Assert.IsTrue(rs[0].sharedMaterial.shader.name.StartsWith("Bendrunner/PixelToon"));
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        // ---------------------------------------------------------------- biyom derileri

        // Her biyom ayni vagon silueti (ayni olculer), kendi boyasi: 5 ayri mesh, 5 ayri govde rengi, ust yuz TopColorFor.
        [Test]
        public void FiveBiomes_GiveFiveMeshes_SameWagonSilhouette_EachWithItsOwnLivery_AndTheSharedTopColor()
        {
            var seen = new HashSet<Mesh>();
            var bodies = new HashSet<int>();
            Bounds first = WagonFactory.GetMesh(0, 24f, Front).bounds;
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                Assert.IsNotNull(m, "biyom " + b);
                Assert.Greater(m.vertexCount, 0);
                Assert.IsTrue(seen.Add(m), "biyom " + b + " kendi mesh'i");
                Color32 body = WagonFactory.LiveryFor(b).Body;
                Assert.IsTrue(bodies.Add((body.r << 16) | (body.g << 8) | body.b), "biyom " + b + " kendi govde rengi");
                Assert.AreEqual(first.min, m.bounds.min, "biyom " + b + " ayni siluet (min)");
                Assert.AreEqual(first.max, m.bounds.max, "biyom " + b + " ayni siluet (max)");
                bool found = false;
                foreach (Color32 c in TopFlatColors(m, 6.5f, 23f)) if (WithinPercent(c, WagonFactory.TopColorFor(b), 8.3f)) found = true;
                Assert.IsTrue(found, "biyom " + b + ": ust yuz TopColorFor");
            }
            Assert.AreEqual(5, seen.Count);
        }

        // Vagon okunurlugu: her biyomda iki boji (her yanda 4 koyu tekerlek, yaricap >= 0,5 m, acik gobek, govdenin altindan yola
        // tasar), her 6 m modulde her yanda bir genis pencere ve koyu esik.
        [Test]
        public void EveryBiome_HasDarkBigBogieWheels_WithLightHubs_WindowRow_AndDarkSill()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                WagonFactory.Livery l = WagonFactory.LiveryFor(b);
                Vector3[] v = m.vertices;
                Vector3[] n = m.normals;
                Color32[] c = m.colors32;
                int wheelVerts = 0, hubVerts = 0, windowVerts = 0, sillVerts = 0, lavender = 0;
                float wheelTop = float.MinValue, wheelBottom = float.MaxValue;
                for (int i = 0; i < v.Length; i++)
                {
                    if (SameRgb(c[i], Palette.ObstacleLavender)) lavender++;
                    if (n[i].x < 0.99f) continue; // sag yan
                    if (SameRgb(c[i], Palette.Ink))
                    {
                        wheelVerts++;
                        wheelTop = Mathf.Max(wheelTop, v[i].y);
                        wheelBottom = Mathf.Min(wheelBottom, v[i].y);
                    }
                    if (SameRgb(c[i], Palette.CloudMid)) hubVerts++;
                    if (SameRgb(c[i], l.Window) && v[i].y >= WagonFactory.WindowBottom - 1e-3f) windowVerts++;
                    if (SameRgb(c[i], Palette.ObstacleDark) && Mathf.Abs(v[i].y - WagonFactory.BodyBottom) < 1e-3f) sillVerts++;
                }
                Assert.AreEqual(4 * 8, wheelVerts, "biyom " + b + ": sag yanda 4 koyu (Ink) altigen tekerlek (2 boji)");
                Assert.AreEqual(4 * 4, hubVerts, "biyom " + b + ": her tekerlekte acik gobek");
                Assert.GreaterOrEqual(0.5f * (wheelTop - wheelBottom), 0.5f - 1e-3f, "biyom " + b + ": tekerlek yaricapi >= 0,5 m");
                Assert.Less(wheelBottom, WagonFactory.BodyBottom - 0.4f, "biyom " + b + ": tekerlek govdenin altindan belirgin tasar");
                Assert.AreEqual(3 * 4, windowVerts, "biyom " + b + ": 18 m guvertede sag yanda 3 genis pencere");
                Assert.GreaterOrEqual(sillVerts, 2, "biyom " + b + ": koyu esik bandi");
                Assert.AreEqual(0, lavender, "biyom " + b + ": vagonda lavanta yok (iki ana renk: govde + cati)");
            }
        }

        // On (rampa yanaklarinin ust ucunda) ve arka uc: ikiser kucuk pencere; ahsap rampa yuzeyi govdeden dar (~%68).
        [Test]
        public void FrontWindowsOnTheRampCheeks_AndRearEnd_EachShowTwoSmallWindows()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                WagonFactory.Livery l = WagonFactory.LiveryFor(b);
                Vector3[] v = m.vertices;
                Vector3[] n = m.normals;
                Color32[] c = m.colors32;
                int front = 0, rear = 0;
                float rampHalf = 0f;
                Color32 ramp = WagonFactory.RampColorFor(b);
                for (int i = 0; i < v.Length; i++)
                {
                    bool window = SameRgb(c[i], l.Window) && v[i].y >= 1.5f;
                    if (window && n[i].y > 0.5f && v[i].z > 3f && v[i].z < WagonFactory.RampLength && Mathf.Abs(v[i].x) > WagonFactory.RampHalf) front++;
                    if (window && n[i].z > 0.99f && Mathf.Abs(v[i].z - 24f) < 0.05f) rear++;
                    if (SameRgb(c[i], ramp) && v[i].z < WagonFactory.RampLength) rampHalf = Mathf.Max(rampHalf, Mathf.Abs(v[i].x));
                }
                Assert.AreEqual(2 * 4, front, "biyom " + b + ": rampanin iki yanindaki yanaklarda iki on pencere");
                Assert.AreEqual(2 * 4, rear, "biyom " + b + ": arka ucta iki pencere");
                float share = rampHalf / WagonFactory.HalfWidth;
                Assert.That(share, Is.InRange(0.62f, 0.72f), "biyom " + b + ": rampa govdeden dar (pay " + share.ToString("0.00") + ")");
            }
        }

        // Gorunen rampa zemin modeliyle ayni genislikte: rampa bolgesindeki (yerden yuksek) koselerin en distaki |x|'i GroundField'in
        // guverte yari genisligine (DeckHalfWidth) en cok 0,05 m uzak; yoksa serit degistirirken gorunmez zemin/duvar olur.
        [Test]
        public void VisibleRamp_ReachesTheDeckHalfWidth_OfTheGroundModel()
        {
            foreach (byte flags in new[] { Front, Both })
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    Mesh m = WagonFactory.GetMesh(b, 24f, flags);
                    Vector3[] v = m.vertices;
                    int[] t = m.triangles;
                    float outer = 0f, outerBack = 0f;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b1 = v[t[i + 1]], c = v[t[i + 2]];
                        Vector3 ctr = (a + b1 + c) / 3f;
                        if (ctr.y < 0.05f) continue; // yoldaki noktalar
                        float x = Mathf.Max(Mathf.Abs(a.x), Mathf.Max(Mathf.Abs(b1.x), Mathf.Abs(c.x)));
                        if (ctr.z > 0.2f && ctr.z < WagonFactory.RampLength - 0.2f) outer = Mathf.Max(outer, x);
                        if (ctr.z > 24f - WagonFactory.RampLength + 0.2f && ctr.z < 24f - 0.2f) outerBack = Mathf.Max(outerBack, x);
                    }
                    Assert.AreEqual(PassabilityTuning.DeckHalfWidth, outer, 0.05f, "biyom " + b + " bayrak " + flags + ": on rampa gorunen dis kenari (m)");
                    if (flags == Both) Assert.AreEqual(PassabilityTuning.DeckHalfWidth, outerBack, 0.05f, "biyom " + b + ": arka rampa gorunen dis kenari (m)");
                }
        }

        // Cati vagon catisi: govdenin gri tonu (govdeyle ayni aile ama daha az doygun), govdeden ayrik (dE >= 20); omuzlar govde boyasinda.
        [Test]
        public void Roof_IsAGreyedToneOfTheBody_DistinctFromBody_AndLessSaturated()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                WagonFactory.Livery l = WagonFactory.LiveryFor(b);
                Vector3 roof = Lab(l.Roof), body = Lab(l.Body);
                float chromaRoof = new Vector2(roof.y, roof.z).magnitude, chromaBody = new Vector2(body.y, body.z).magnitude;
                TestContext.WriteLine("[WAGON-ROOF] biyom " + b + ": cati " + Hex(l.Roof) + " govde " + Hex(l.Body) + " dE " + DeltaE(l.Roof, l.Body).ToString("0.0")
                    + ", doygunluk " + chromaRoof.ToString("0.0") + " / " + chromaBody.ToString("0.0"));
                Assert.IsTrue(SameRgb(WagonFactory.TopColorFor(b), l.Roof), "biyom " + b + ": ust yuz = cati rengi");
                Assert.GreaterOrEqual(DeltaE(l.Roof, l.Body), 20f, "biyom " + b + ": cati govdeden ayrik");
                Assert.Less(chromaRoof, chromaBody, "biyom " + b + ": cati govdeden az doygun (gri tonu)");
            }
        }

        [Test]
        public void TopFace_StaysOutOfTheSageZone_AlsoWhenToonShaded()
        {
            // PixelToon golge bantlari kose rengini carpar (WorldShade.Mid); golgeli ust yuz ve rampa da
            // adacayi (Accent) RGB bolgesine (uzaklik <= 30) girmemeli: telefon karelerinde pay <= %6 (kare testi).
            Color32 sage = Palette.Accent;
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                foreach (Color32 c in new[] { WagonFactory.TopColorFor(b), WagonFactory.RampColorFor(b) })
                {
                    Color32 shaded = new Color32((byte)Mathf.RoundToInt(c.r * WorldShade.Mid.r), (byte)Mathf.RoundToInt(c.g * WorldShade.Mid.g), (byte)Mathf.RoundToInt(c.b * WorldShade.Mid.b), 255);
                    Assert.Greater(Distance(c, sage), 30f, "biyom " + b + " " + Hex(c) + " adacayi disinda");
                    Assert.Greater(Distance(shaded, sage), 30f, "biyom " + b + " " + Hex(c) + " golgeli adacayi disinda");
                }
            }
        }

        // ---------------------------------------------------------------- renk farki (ust yuz yol rengiyle AYNI RGB'ydi)

        private static List<Color32> RoadColors(int biome)
        {
            ThemeData t = ThemeData.At(biome);
            var list = new List<Color32>(RoadPalette.Table(t));
            list.AddRange(RoadPalette.Allowed(t));
            foreach (Color32 c in new[] { t.RoadPink, t.RoadCream, t.RoadEdge })
                foreach (float k in new[] { 0.92f, 1f, 1.08f }) list.Add(RoadPalette.Scale(c, k));
            return list;
        }

        [Test]
        public void TopFaceAndRamp_DifferFromEveryRoadColor_DeltaE15_AndStayAwayFromSage()
        {
            const float MinDeltaE = 15f;
            Color32 sage = Palette.Accent;
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                List<Color32> roads = RoadColors(b);
                Color32 deck = DominantTopColor(m, 7f, 23f, 2.4f, 2.6f);
                Color32 ramp = DominantTopColor(m, 1f, 5f, 0.3f, 2.2f);
                float minDeck = float.MaxValue, minRamp = float.MaxValue;
                foreach (Color32 r in roads)
                {
                    minDeck = Mathf.Min(minDeck, DeltaE(deck, r));
                    minRamp = Mathf.Min(minRamp, DeltaE(ramp, r));
                }
                TestContext.WriteLine("[WAGON-DE] biyom " + b + ": ust yuz " + Hex(deck) + " en yakin yol dE " + minDeck.ToString("0.0") + ", rampa " + Hex(ramp)
                    + " en yakin yol dE " + minRamp.ToString("0.0") + ", ust-rampa dE " + DeltaE(deck, ramp).ToString("0.0") + ", ust-Accent dE "
                    + DeltaE(deck, sage).ToString("0.0") + " (RGB " + Distance(deck, sage).ToString("0") + "), rampa-Accent RGB " + Distance(ramp, sage).ToString("0"));
                Assert.GreaterOrEqual(minDeck, MinDeltaE, "biyom " + b + ": ust yuz her yol rengine karsi dE >= 15");
                Assert.GreaterOrEqual(minRamp, MinDeltaE, "biyom " + b + ": rampa her yol rengine karsi dE >= 15");
                Assert.GreaterOrEqual(DeltaE(deck, ramp), 10f, "biyom " + b + ": rampa ile guverte ayri okunur (ust-rampa dE >= 10)");
                Assert.Greater(Distance(deck, sage), 30f, "biyom " + b + ": ust yuz adacayi (RGB uzaklik <= 30 = pay) rengi degil");
                Assert.GreaterOrEqual(DeltaE(deck, sage), 12f, "biyom " + b + ": ust yuz Accent'ten dE >= 12");
                Color32 body = WagonFactory.LiveryFor(b).Body;
                float minBodyRoad = float.MaxValue;
                foreach (Color32 r in roads) minBodyRoad = Mathf.Min(minBodyRoad, DeltaE(body, r));
                TestContext.WriteLine("[WAGON-DE] biyom " + b + ": govde " + Hex(body) + " ust yuz dE " + DeltaE(deck, body).ToString("0.0") + ", en yakin yol dE "
                    + minBodyRoad.ToString("0.0") + ", Accent RGB " + Distance(body, sage).ToString("0"));
                Assert.GreaterOrEqual(minBodyRoad, 15f, "biyom " + b + ": govde boyasi yoldan ayrik (dE >= 15)");
                Assert.Greater(Distance(body, sage), 30f, "biyom " + b + ": govde boyasi adacayi payina girmez");
                Assert.IsTrue(SameRgb(deck, WagonFactory.TopColorFor(b)), "biyom " + b + ": mesh ust yuzu TopColorFor");
            }
        }

        [Test]
        public void Ramp_IsMutedWood_WithDarkWoodStepBand_AndRoofColoredDots()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                Color32 deck = DominantTopColor(m, 7f, 23f, 2.4f, 2.6f);
                Color32 ramp = DominantTopColor(m, 1f, 5f, 0.3f, 2.2f);
                Color32 step = RoadPalette.Scale(ramp, WagonFactory.StepShade);
                Assert.IsTrue(SameRgb(ramp, WagonFactory.RampColorFor(b)), "biyom " + b + " rampa yuzeyi ahsap (RampColorFor), renk " + Hex(ramp));
                Assert.Greater(ramp.r, ramp.b + 40, "biyom " + b + " rampa sicak ahsap tonu (yesil degil)");
                Assert.Greater(ramp.r, ramp.g, "biyom " + b + " rampa sicak ahsap tonu");
                Vector3 lab = Lab(ramp);
                Assert.Less(new Vector2(lab.y, lab.z).magnitude, 30f, "biyom " + b + " rampa ahsabi az doygun (C*ab < 30)");

                Vector3[] v = m.vertices;
                Color32[] c = m.colors32;
                float bandMinX = float.MaxValue, bandMaxX = float.MinValue, bandMaxZ = float.MinValue;
                var dotZ = new List<float>();
                float dotMinX = float.MaxValue, dotMaxX = float.MinValue;
                for (int i = 0; i < v.Length; i++)
                {
                    if (Mathf.Abs(v[i].y - 0.02f) < 1e-3f && v[i].z < -0.5f)
                    {
                        Assert.IsTrue(SameRgb(c[i], deck), "biyom " + b + ": nokta cati renginde (yola karsi dE >= 15)");
                        dotZ.Add(v[i].z);
                        dotMinX = Mathf.Min(dotMinX, v[i].x);
                        dotMaxX = Mathf.Max(dotMaxX, v[i].x);
                    }
                    if (SameRgb(c[i], step) && v[i].z > -0.01f && v[i].z < 0.31f && v[i].y < 0.5f)
                    {
                        bandMinX = Mathf.Min(bandMinX, v[i].x);
                        bandMaxX = Mathf.Max(bandMaxX, v[i].x);
                        bandMaxZ = Mathf.Max(bandMaxZ, v[i].z);
                    }
                }
                Assert.LessOrEqual(bandMinX, -WagonFactory.RampHalf + 0.01f, "biyom " + b + ": basamak bandi rampa genisliginde (sol)");
                Assert.GreaterOrEqual(bandMaxX, WagonFactory.RampHalf - 0.01f, "biyom " + b + ": basamak bandi rampa genisliginde (sag)");
                Assert.AreEqual(WagonFactory.RampBandLength, bandMaxZ, 0.01f, "biyom " + b + ": bant 0,3 m");
                Assert.GreaterOrEqual(dotMaxX - dotMinX, 0.4f, "biyom " + b + ": nokta capi >= 0,4 m");
                bool near = false, far = false;
                foreach (float z in dotZ) { if (z > -2.7f) near = true; if (z < -2.4f) far = true; }
                Assert.IsTrue(near && far, "biyom " + b + ": iki nokta (z -1,6 ve -3,2)");
            }
        }

        // Yan yuz telefonda okunur kalir: boyali panel + koyu esik ustten >= 2,0 m dik, altinda tekerlekler yola (y <= 0,05) iner.
        [Test]
        public void Side_BodyIsTallAndVertical_AndWheelsReachTheRoad()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                Vector3[] v = m.vertices;
                int[] t = m.triangles;
                float lowestBody = float.MaxValue, lowestAny = float.MaxValue;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b1 = v[t[i + 1]], c = v[t[i + 2]];
                    Vector3 fn = Vector3.Cross(b1 - a, c - a).normalized;
                    float cz = (a.z + b1.z + c.z) / 3f;
                    if (fn.x < 0.99f || cz < 7f || cz > 23f) continue; // sag yan, duz guverte boyunca (rampa haric)
                    float low = Mathf.Min(a.y, Mathf.Min(b1.y, c.y));
                    bool onBody = Mathf.Abs(a.x - WagonFactory.HalfWidth) < 0.002f && Mathf.Abs(b1.x - WagonFactory.HalfWidth) < 0.002f && Mathf.Abs(c.x - WagonFactory.HalfWidth) < 0.002f;
                    if (onBody) lowestBody = Mathf.Min(lowestBody, low);
                    lowestAny = Mathf.Min(lowestAny, low);
                }
                float height = WagonFactory.TopY - lowestBody;
                TestContext.WriteLine("[WAGON-SIDE] biyom " + b + ": dik govde yani " + height.ToString("0.00") + " m (ustten), en alt yan " + lowestAny.ToString("0.00"));
                Assert.GreaterOrEqual(height, 2.0f, "biyom " + b + ": govde yani ustten en az 2,0 m dik");
                Assert.LessOrEqual(lowestAny, 0.05f, "biyom " + b + ": tekerlekler yola iner");
            }
        }

        [Test]
        public void TopFace_IsRoofOrWood_SideAndEndFaces_AreLiveryAndDarkFamily()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                foreach (byte flags in new[] { Front, (byte)0 })
                {
                    Mesh m = WagonFactory.GetMesh(b, 24f, flags);
                    Color32 deckTop = WagonFactory.TopColorFor(b), rampTop = WagonFactory.RampColorFor(b);
                    WagonFactory.Livery l = WagonFactory.LiveryFor(b);
                    var family = new List<Color32> { l.Body, l.Window, Palette.ObstacleDark, Palette.Shadow, Palette.Ink, Palette.CloudMid, RoadPalette.Scale(l.Body, WagonFactory.LineShade) };
                    Vector3[] v = m.vertices;
                    Color32[] c = m.colors32;
                    int[] t = m.triangles;
                    int topTris = 0, sideTris = 0, capTris = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 centroid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                        Vector3 fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                        Color32 col = c[t[i]];
                        if (centroid.y > 0.05f && fn.y > 0.9f)
                        {
                            // Ust yuz: cati (TopColor) ve omurga tonu, omuzlar govde boyasi; rampa ahsap, derz tonu ve basamak bandi.
                            topTris++;
                            bool ramp = flags != 0 && centroid.z < WagonFactory.RampLength;
                            bool shoulder = !ramp && Mathf.Abs(centroid.x) > WagonFactory.HalfWidth - WagonFactory.EdgeStripWidth - 0.001f;
                            bool cheek = ramp && Mathf.Abs(centroid.x) > WagonFactory.RampHalf + 0.001f;
                            Color32 own = ramp ? rampTop : deckTop;
                            bool ok = cheek ? SameRgb(col, l.Body) || SameRgb(col, l.Window)
                                : shoulder ? SameRgb(col, l.Body)
                                : SameRgb(col, own) || SameRgb(col, RoadPalette.Scale(own, WagonFactory.LineShade))
                                  || (ramp && SameRgb(col, RoadPalette.Scale(own, WagonFactory.StepShade)));
                            Assert.IsTrue(ok, "biyom " + b + ": ust yuz rengi " + Hex(col) + " z " + centroid.z.ToString("0.0") + " x " + centroid.x.ToString("0.00"));
                        }
                        else if (Mathf.Abs(fn.x) > 0.95f)
                        {
                            sideTris++;
                            Assert.IsTrue(family.Exists(x => SameRgb(x, col)), "biyom " + b + ": yan yuz boya/koyu ailesi, renk " + Hex(col));
                        }
                        else if (Mathf.Abs(fn.z) > 0.95f)
                        {
                            capTris++;
                            Assert.IsTrue(family.Exists(x => SameRgb(x, col)), "biyom " + b + ": uc yuz boya/koyu ailesi, renk " + Hex(col));
                        }
                    }
                    Assert.Greater(topTris, 4, "biyom " + b + " ust yuz ucgenleri");
                    Assert.Greater(sideTris, 10, "biyom " + b + " yan yuz ucgenleri");
                    Assert.Greater(capTris, 0, "biyom " + b + " uc yuzleri");
                }
            }
        }

        [Test]
        public void EveryBiome_HasLiveryRoofShoulders_AndNoRailing()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Mesh m = WagonFactory.GetMesh(b, 24f, Front);
                Color32 body = WagonFactory.LiveryFor(b).Body;
                Vector3[] v = m.vertices;
                Vector3[] nr = m.normals;
                Color32[] c = m.colors32;
                float maxY = float.MinValue, inner = float.MaxValue;
                bool outer = false;
                for (int i = 0; i < v.Length; i++)
                {
                    if (v[i].y > maxY) maxY = v[i].y;
                    if (!SameRgb(c[i], body) || nr[i].y < 0.5f || Mathf.Abs(nr[i].x) < 0.1f || v[i].z < 5.9f || v[i].z > 24.1f) continue; // ust ve disa bakan omuz yuzleri
                    if (Mathf.Abs(v[i].y - WagonFactory.TopY) < 0.001f) inner = Mathf.Min(inner, Mathf.Abs(v[i].x));
                    if (Mathf.Abs(v[i].y - WagonFactory.PanelTop) < 0.001f && Mathf.Abs(Mathf.Abs(v[i].x) - WagonFactory.HalfWidth) < 0.001f) outer = true;
                }
                Assert.AreEqual(WagonFactory.HalfWidth - WagonFactory.EdgeStripWidth, inner, 0.005f, "biyom " + b + ": omuz 0,40 m genis");
                Assert.IsTrue(outer, "biyom " + b + ": omuz dis kenarda ShoulderDrop kadar iner (kavisli cati)");
                Assert.LessOrEqual(maxY, WagonFactory.TopY + 0.02f, "biyom " + b + ": korkuluk yok: mesh guverte ustune cikmaz");
            }
        }

        // ---------------------------------------------------------------- GroundField ile ayni profil

        [Test]
        public void MeshTopHeight_EqualsDeckProfile_RampMidDeckAndBackRamp()
        {
            var cases = new[]
            {
                new { len = 24f, flags = Front },
                new { len = 17f, flags = Front },
                new { len = 30f, flags = Front },
                new { len = 24f, flags = Both }
            };
            foreach (var cs in cases)
            {
                Deck deck = Deck.FromWagon(new ChunkObstacle(1, 0f, cs.len, ObstacleKind.Wagon, 1, ObstacleKind.Wagon, 0f, cs.flags));
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    Mesh m = WagonFactory.GetMesh(b, cs.len, cs.flags);
                    for (float z = 0.25f; z < cs.len - 0.2f; z += 0.5f)
                    {
                        float expected = deck.ProfileAt(z);
                        float seen = TopHeightAt(m, 0f, z);
                        Assert.AreEqual(expected, seen, 0.03f, "biyom " + b + " uzunluk " + cs.len + " bayrak " + cs.flags + " z " + z);
                    }
                }
            }
            // Rampa ortasi 1,25 m (tasarim tablosu), guverte 2,5 m.
            Assert.AreEqual(1.25f, TopHeightAt(WagonFactory.GetMesh(0, 24f, Front), 0f, 3f), 0.03f);
            Assert.AreEqual(2.5f, TopHeightAt(WagonFactory.GetMesh(1, 24f, Front), 0f, 15f), 0.03f);
        }

        [Test]
        public void Footprint_IsThreePointFourWide_TopAtTwoPointFive()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Bounds bd = WagonFactory.GetMesh(b, 24f, Front).bounds;
                Assert.AreEqual(3.4f, bd.size.x, 0.05f, "genislik biyom " + b);
                Assert.AreEqual(WagonFactory.TopY, bd.max.y, 0.02f, "ust yuz yuksekligi");
                Assert.AreEqual(24f, bd.max.z, 0.01f);
                Assert.Less(bd.min.z, 0f, "rampa ucunda yolda krem noktalar on tarafta");
            }
        }

        // ---------------------------------------------------------------- mesh sayisi (Warm sonrasi sabit)

        [Test]
        public void CachedMeshCount_DoesNotGrow_AfterWarm_WhenLibraryWagonsAreRequested()
        {
            WagonFactory.Warm();
            int warmed = WagonFactory.CachedMeshCount;
            for (int round = 0; round < 3; round++)
                foreach (Phrase p in PatternLibrary.All)
                    foreach (PhraseItem item in p.Items)
                    {
                        if (item.Kind != ObstacleKind.Wagon) continue;
                        for (int b = 0; b < ZoneRules.BiomeCount; b++) WagonFactory.GetMesh(b, item.Depth, item.Flags);
                    }
            Assert.AreEqual(warmed, WagonFactory.CachedMeshCount, "kosu sirasinda yeni vagon mesh'i kurulmaz (Warm kalip uzunluklarini kapsar)");
            // Kalip disi uzunluk yeni mesh kurar (pozitif kontrol: sayac gercekten sayiyor).
            WagonFactory.GetMesh(2, 13.37f, Front);
            Assert.AreEqual(warmed + 1, WagonFactory.CachedMeshCount);
        }

        [Test]
        public void ObstacleFactoryWarm_BuildsEveryLibraryWagonMesh_ForAllBiomes_Upfront()
        {
            WagonFactory.ResetCacheForTests();
            Assert.AreEqual(0, WagonFactory.CachedMeshCount);
            ObstacleFactory.Warm(); // WorldStreamer.EnsurePools'un cagirdigi on isitma
            var keys = new HashSet<string>();
            foreach (Phrase p in PatternLibrary.All)
                foreach (PhraseItem item in p.Items)
                    if (item.Kind == ObstacleKind.Wagon) keys.Add(item.Depth.ToString("0.##") + "_" + item.Flags);
            Assert.AreEqual(2, keys.Count, "kutuphanede tam iki vagon (uzunluk, bayrak): 17 ve 24 m, ikisi de on rampali");
            Assert.AreEqual(10, WagonFactory.CachedMeshCount, "Warm: 17 ve 24 m x 5 biyom = 10 mesh onceden kuruldu (audit 8.1)");
            int warmed = WagonFactory.CachedMeshCount;
            foreach (Phrase p in PatternLibrary.All)
                foreach (PhraseItem item in p.Items)
                    if (item.Kind == ObstacleKind.Wagon)
                        for (int b = 0; b < ZoneRules.BiomeCount; b++) WagonFactory.GetMesh(b, item.Depth, item.Flags);
            Assert.AreEqual(warmed, WagonFactory.CachedMeshCount, "kosu sirasinda ek mesh kurulmaz");
        }

        // ---------------------------------------------------------------- yan kutular (duvar x araligi, yerlesim, rampa kenari)

        private static Bounds WorldBounds(BoxCollider b)
        {
            Transform t = b.transform;
            Vector3 c = t.TransformPoint(b.center);
            Vector3 e = b.size * 0.5f;
            Bounds r = new Bounds(c, Vector3.zero);
            for (int i = 0; i < 8; i++)
                r.Encapsulate(t.TransformPoint(b.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
            return r;
        }

        // Oyuncu kapsulu: merkez x, ayak y, z; yaricap 0,5, boy 1,8 (PlayerTuning.Radius).
        private static Bounds Capsule(float x, float feetY, float z)
        {
            return new Bounds(new Vector3(x, feetY + 0.9f, z), new Vector3(1f, 1.8f, 1f));
        }

        private static bool TouchesAnyEnabledBox(GameObject go, Bounds player)
        {
            foreach (BoxCollider b in go.GetComponents<BoxCollider>())
                if (b.enabled && WorldBounds(b).Intersects(player)) return true;
            return false;
        }

        [Test]
        public void WallBoxes_SitInsideTheBody_LeftAndRight_AtTheDocumentedXRange_AndFrontBoxWhenRampless()
        {
            GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, 1);
            try
            {
                go.transform.position = new Vector3(4f, 0f, 100f); // sag serit, parca icinde: dunya donusumu de dogrulanir
                ObstacleFactory.SetWagon(go, 24f, Front);
                BoxCollider[] bx = go.GetComponents<BoxCollider>();
                Bounds left = WorldBounds(bx[0]), right = WorldBounds(bx[1]);
                Assert.AreEqual(4f - 1.9f, left.min.x, 1e-3f, "sol duvar dis kenari x = serit - 1,9");
                Assert.AreEqual(4f - 1.2f, left.max.x, 1e-3f, "sol duvar ic kenari x = serit - 1,2");
                Assert.AreEqual(4f + 1.2f, right.min.x, 1e-3f, "sag duvar ic kenari");
                Assert.AreEqual(4f + 1.9f, right.max.x, 1e-3f, "sag duvar dis kenari");
                Assert.AreEqual(2.4f, left.max.y, 1e-3f, "duvar tepesi 2,4 m (< 2,5: guverteden inen oyuncu degmez)");
                Assert.AreEqual(100f + 6f, left.min.z, 1e-3f, "duvar rampa bitince baslar");
                Assert.AreEqual(100f + 24f, left.max.z, 1e-3f, "duvar vagon sonunda biter");
                Assert.Less(left.max.x, 4f - 1.7f + 0.5f + 1e-3f, "duvar govdenin en cok 0,5 m icinde");

                // Rampasiz (kapali vagon): on kutu z 0..0,4, tum genislik, duvar z 0'dan baslar, rampa kutulari kapali.
                ObstacleFactory.SetWagon(go, 24f, 0);
                Assert.IsTrue(bx[2].enabled);
                Bounds fb = WorldBounds(bx[2]);
                Assert.AreEqual(100f, fb.min.z, 1e-3f);
                Assert.AreEqual(100.4f, fb.max.z, 1e-3f);
                Assert.AreEqual(3.4f, fb.size.x, 1e-3f);
                Assert.AreEqual(2.5f, fb.max.y, 1e-3f);
                Assert.AreEqual(100f, WorldBounds(bx[0]).min.z, 1e-3f, "rampasizda duvar z 0'dan");
                for (int i = 3; i < 7; i++) Assert.IsFalse(bx[i].enabled, "rampa kutusu " + i + " rampasizda kapali");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void RampSides_HaveNoEnabledBox_DeckWallsOnlyOnDeck_RidersLeavingTouchNothing()
        {
            GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, 0);
            try
            {
                go.transform.position = new Vector3(0f, 0f, 100f);
                ObstacleFactory.SetWagon(go, 24f, Front);
                float h2 = 2.5f * 2f / 6f;
                Assert.AreEqual(h2 - 0.15f, ObstacleFactory.WagonRampWallHeight, 1e-4f);

                // Rampa yan kutulari kapali: yerden rampa kenarina yandan giris kutuya DEGMEZ; karar PlayerController
                // analitik duvarinda (GroundField). Siniflandirma kurali (kutu acilsa) yine Stumble.
                foreach (float rz in new[] { 2.5f, 3.5f, 4.5f, 5f })
                {
                    float z = 100f + rz;
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(-1.5f - 0.5f + 0.35f, 0f, z)), "yerden sol rampa kenari z " + rz + ": kutu yok");
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(1.5f + 0.5f - 0.35f, 0f, z)), "yerden sag rampa kenari z " + rz + ": kutu yok");
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(-4f, 0f, z)), "komsu seritteki oyuncu degmez z " + rz);
                    StrikeResult r = StrikeClassifier.Classify(new StrikeInput
                    {
                        PrevZ = z - 0.3f, PlayerX = -1.5f, PlayerY = 0f, Radius = 0.5f, BoxZMin = 100f + 2f, BoxCenterX = -1.55f, BoxHalfWidth = 0.35f,
                        Kind = ObstacleKind.Wagon, Flags = Front, ShieldActive = false, PrevY = 0f, BoxYMax = ObstacleFactory.WagonRampWallHeight
                    });
                    Assert.AreEqual(StrikeResult.Stumble, r, "yerden rampa yanina giris Stumble (z " + rz + ")");
                }

                // Rampa uzerindeki oyuncu (ayak = rampa yuksekligi) yana cikarken kutuya degmez; guverteden yana inen de.
                for (float rz = 2f; rz <= 5f; rz += 0.5f) // rz > 5,3: kapsulun on kenari guverte duvarina erisir ve ayak < 2,4: dar (~1 kare) pencere, kabul
                {
                    float feet = 2.5f * rz / 6f;
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(-1.55f, feet, 100f + rz)), "rampadan yana cikis z " + rz);
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(1.55f, feet, 100f + rz)), "rampadan yana cikis z " + rz);
                }
                for (float rz = 7f; rz <= 23f; rz += 2f)
                    Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(1.9f + 0.5f - 0.2f, 2.5f, 100f + rz)), "guverteden yana inis z " + rz);

                // Arka rampa ayna: kutu yok (analitik duvar).
                ObstacleFactory.SetWagon(go, 30f, Both);
                Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(-1.5f - 0.5f + 0.35f, 0f, 100f + 30f - 6f + 1f)), "arka rampa yanina yerden giris: kutu yok");
                Assert.IsFalse(TouchesAnyEnabledBox(go, Capsule(-1.55f, 2.5f * (6f - 1f) / 6f, 100f + 30f - 6f + 1f)), "arka rampadan yana cikis: temas yok");
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ---------------------------------------------------------------- ObstacleFactory kaydi

        [Test]
        public void ObstacleFactory_Wagon_IsPooledHazard_WithSideWallsOnly_WhenRamped()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, b);
                try
                {
                    Assert.IsTrue(go.CompareTag(ObstacleFactory.ObstacleTag), "Obstacle etiketi");
                    ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                    Assert.AreEqual(ObstacleKind.Wagon, info.Kind);
                    Assert.AreEqual(b, info.Biome);
                    Assert.IsTrue(ObstacleFactory.IsHazard(ObstacleKind.Wagon));
                    BoxCollider[] boxes = go.GetComponents<BoxCollider>();
                    Assert.AreEqual(7, boxes.Length, "sol/sag duvar, on yuz, on rampa yanlari (2), arka rampa yanlari (2)");
                    foreach (BoxCollider box in boxes) Assert.IsTrue(box.isTrigger);
                    Assert.IsTrue(boxes[0].enabled && boxes[1].enabled, "rampali vagonda yan duvarlar acik");
                    Assert.IsFalse(boxes[2].enabled, "rampali vagonda on yuz kutusu kapali (rampa yurunur)");

                    ObstacleFactory.SetWagon(go, 17f, Front);
                    Assert.AreSame(WagonFactory.GetMesh(b, 17f, Front), go.GetComponent<MeshFilter>().sharedMesh);
                    Assert.AreEqual(11f, boxes[0].size.z, 0.001f, "duvar yalniz tam yuksek guverte: 17 - 6 rampa");
                    Assert.AreEqual(6f + 5.5f, boxes[0].center.z, 0.001f);
                    Assert.AreEqual(ObstacleFactory.WagonWallHeight, boxes[0].size.y, 0.001f);
                    Assert.Less(ObstacleFactory.WagonWallHeight, WagonFactory.TopY, "guverteden inen oyuncu duvara degmez");

                    ObstacleFactory.SetWagon(go, 17f, 0); // rampasiz (kapali vagon): on yuz kutusu acilir
                    Assert.IsTrue(boxes[2].enabled);
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        // ---------------------------------------------------------------- yardimcilar

        // CIE76 renk farki (sRGB -> Lab, D65).
        private static float DeltaE(Color32 a, Color32 b)
        {
            return (Lab(a) - Lab(b)).magnitude;
        }

        private static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r / 255f), g = Lin(c.g / 255f), bl = Lin(c.b / 255f);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * bl) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * bl;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * bl) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        private static float Lin(float u) { return u <= 0.04045f ? u / 12.92f : Mathf.Pow((u + 0.055f) / 1.055f, 2.4f); }
        private static float F(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }

        private static float Distance(Color32 a, Color32 b)
        {
            return new Vector3(a.r - b.r, a.g - b.g, a.b - b.b).magnitude;
        }

        private static string Hex(Color32 c) { return "#" + c.r.ToString("X2") + c.g.ToString("X2") + c.b.ToString("X2"); }

        // Ust bakan (normal y > 0,9) yuzlerden verilen z ve y araliginda en cok yuz tasiyan renk (derz serit renkleri azinlikta kalir).
        private static Color32 DominantTopColor(Mesh m, float zMin, float zMax, float yMin, float yMax)
        {
            Vector3[] v = m.vertices;
            Color32[] c = m.colors32;
            int[] t = m.triangles;
            var counts = new Dictionary<int, float>();
            var colors = new Dictionary<int, Color32>();
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 centroid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                Vector3 fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (fn.sqrMagnitude < 1e-12f || fn.normalized.y < 0.9f) continue;
                if (centroid.z < zMin || centroid.z > zMax || centroid.y < yMin || centroid.y > yMax) continue;
                Color32 col = c[t[i]];
                int key = (col.r << 16) | (col.g << 8) | col.b;
                float n;
                counts[key] = (counts.TryGetValue(key, out n) ? n : 0f) + 0.5f * fn.magnitude; // alan agirlikli
                colors[key] = col;
            }
            int best = -1;
            float bestCount = 0f;
            foreach (KeyValuePair<int, float> kv in counts) if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
            Assert.GreaterOrEqual(best, 0, "ust yuz yuzleri bulunamadi");
            return colors[best];
        }

        private static bool SameRgb(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }

        private static bool WithinPercent(Color32 c, Color32 reference, float percent)
        {
            return Mathf.Abs(c.r / (float)reference.r - 1f) <= percent / 100f
                && Mathf.Abs(c.g / (float)reference.g - 1f) <= percent / 100f
                && Mathf.Abs(c.b / (float)reference.b - 1f) <= percent / 100f;
        }

        // Ust bakan (normal y > 0,9), yuksekligi guverte ust yuzu olan yuzlerin renkleri, z araliginda.
        private static IEnumerable<Color32> TopFlatColors(Mesh m, float zMin, float zMax)
        {
            Vector3[] v = m.vertices;
            Color32[] c = m.colors32;
            int[] t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 centroid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                Vector3 fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                if (fn.y > 0.9f && centroid.y > WagonFactory.TopY - 0.05f && centroid.z > zMin && centroid.z < zMax) yield return c[t[i]];
            }
        }

        // Mesh'in (x, z) ustundeki en yuksek ust-bakan yuzeyi (xz izdusumunda ucgen icinde; egimli yuzler dahil).
        private static float TopHeightAt(Mesh m, float x, float z)
        {
            Vector3[] v = m.vertices;
            int[] t = m.triangles;
            float best = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 fn = Vector3.Cross(b - a, c - a);
                if (Mathf.Abs(fn.normalized.y) < 0.2f) continue; // dik yuzler
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                float l3 = 1f - l1 - l2;
                const float e = -1e-4f;
                if (l1 < e || l2 < e || l3 < e) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y > best) best = y;
            }
            return best;
        }
    }
}
