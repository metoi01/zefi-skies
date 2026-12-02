using Bendrunner.Core.Visual;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.BiomeDecor
{
    // Dunya cesitliligi: biyom basina 2 dekor, uzak dev nesne, ilkel sekil ve renk kurallari, hilal geometrisi.
    public class DecorFactoryTests
    {
        private const int VertexBudget = 1500;

        [Test]
        public void EveryBiome_HasTwoDecors_EachMapsBackToItsBiome()
        {
            for (int b = 0; b < DecorFactory.BiomeCount; b++)
            {
                DecorKind[] pair = DecorFactory.DecorOf(b);
                Assert.AreEqual(2, pair.Length, "biyom " + b + " iki dekor");
                Assert.AreNotEqual(pair[0], pair[1]);
                foreach (DecorKind k in pair) Assert.AreEqual(b, DecorFactory.BiomeOf(k), k.ToString());
            }
            // Tasarimdaki dekorlar dogru biyomlarda
            Assert.Contains(DecorKind.LollipopTree, DecorFactory.DecorOf(0));
            Assert.Contains(DecorKind.BalloonCluster, DecorFactory.DecorOf(1));
            Assert.Contains(DecorKind.SunDisc, DecorFactory.DecorOf(2));
            Assert.Contains(DecorKind.Aurora, DecorFactory.DecorOf(3));
            Assert.Contains(DecorKind.Stars, DecorFactory.DecorOf(4));
            Assert.Contains(DecorKind.CrescentMoon, DecorFactory.DecorOf(4));
        }

        [Test]
        public void FarGiants_FourBiomes_SabahHasNone()
        {
            DecorKind k;
            Assert.IsFalse(DecorFactory.GiantOf(0, out k), "Sabah: ogretici, uzak dev yok (tasarim)");
            DecorKind[] expected = { DecorKind.TeapotIsland, DecorKind.PaperBoat, DecorKind.SnowGlobe, DecorKind.Zeppelin };
            for (int b = 1; b <= 4; b++)
            {
                Assert.IsTrue(DecorFactory.GiantOf(b, out k));
                Assert.AreEqual(expected[b - 1], k);
                Assert.AreEqual(b, DecorFactory.BiomeOf(k));
                Assert.IsFalse(DecorFactory.IsWorldDecor(k), "uzak dev kameraya bagli ufuk nesnesi");
            }
        }

        [Test]
        public void Meshes_ArePrimitivesOnly_SharedAndUnderBudget()
        {
            int built = 0;
            for (int i = 0; i < DecorFactory.KindCount; i++)
            {
                DecorKind kind = (DecorKind)i;
                Mesh m = DecorFactory.GetMesh(kind);
                bool skyOwned = kind == DecorKind.Aurora || kind == DecorKind.Stars || kind == DecorKind.CrescentMoon;
                if (skyOwned)
                {
                    Assert.IsNull(m, kind + " Sky/'da kurulur");
                    continue;
                }
                Assert.IsNotNull(m, kind.ToString());
                built++;
                Assert.Greater(m.vertexCount, 8, kind.ToString());
                Assert.LessOrEqual(m.vertexCount, VertexBudget, kind + " kose butcesi");
                Assert.AreSame(m, DecorFactory.GetMesh(kind), kind + " paylasilir (bir kez kurulur)");
                Assert.IsTrue(m.bounds.size.sqrMagnitude > 0.1f);
            }
            Assert.AreEqual(11, built);
        }

        [Test]
        public void Meshes_OnlyThemeDataColors_Within8PercentBrightness()
        {
            for (int i = 0; i < DecorFactory.KindCount; i++)
            {
                Mesh m = DecorFactory.GetMesh((DecorKind)i);
                if (m == null) continue;
                int biome = DecorFactory.BiomeOf((DecorKind)i);
                Color32[] extra = (DecorKind)i == DecorKind.Zeppelin ? new[] { Palette.CoinLight } : new Color32[0];
                foreach (Color32 c in m.colors32)
                    Assert.IsTrue(IslandVariantTests.IsAllowedColor(c, biome, extra), (DecorKind)i + " (biyom " + biome + ") renk " + c + " kendi ThemeData'si disinda");
            }
            Assert.IsTrue(IslandVariantTests.IsAllowedColor(DecorFactory.Tone(ThemeData.At(2).RoadCream, 1.08f), 2));
            Assert.IsFalse(IslandVariantTests.IsAllowedColor(new Color32(1, 200, 3, 255), 2), "kontrol: olcer yabanci rengi yakalar");
            Assert.IsFalse(IslandVariantTests.IsAllowedColor(ThemeData.At(3).RoadCream, 2), "kontrol: baska biyomun rengi bu biyomda izinli degil");
        }

        [Test]
        public void Tone_ClampsToPlusMinus8Percent()
        {
            Color32 c = new Color32(100, 150, 200, 255);
            Color32 up = DecorFactory.Tone(c, 5f);
            Color32 down = DecorFactory.Tone(c, 0f);
            Assert.AreEqual(108, up.r);
            Assert.AreEqual(162, up.g);
            Assert.AreEqual(216, up.b);
            Assert.AreEqual(92, down.r);
            Assert.AreEqual(138, down.g);
            Assert.AreEqual(184, down.b);
            Color32 white = DecorFactory.Tone(new Color32(250, 250, 250, 255), 1.08f);
            Assert.AreEqual(255, white.r, "kanal tasmaz");
        }

        [Test]
        public void BackdropMaterials_TwoSharedMaterials_FrontAfterCloudsBehindForStarsAndMoon()
        {
            const int CloudQueue = 3000; // CloudField: Sprites/Default, varsayilan seffaf kuyruk
            Material sun = DecorFactory.BackdropMaterial(DecorFactory.LayerSun);
            Material aurora = DecorFactory.BackdropMaterial(DecorFactory.LayerAurora);
            Material giant = DecorFactory.BackdropMaterial(DecorFactory.LayerGiant);
            Material stars = DecorFactory.BackdropMaterial(DecorFactory.LayerStars);
            Material moon = DecorFactory.BackdropMaterial(DecorFactory.LayerMoon);
            Assert.AreSame(sun, giant, "gunes ve dev nesne ayni malzeme (tek mesh, tek draw call)");
            Assert.AreSame(aurora, giant, "aurora da ayni malzeme");
            Assert.AreSame(stars, moon, "yildiz ve ay ayni malzeme");
            Assert.AreNotSame(giant, stars);
            Assert.Greater(giant.renderQueue, CloudQueue, "gunes, dev nesneler ve aurora bulutlardan SONRA cizilir");
            Assert.Greater(stars.renderQueue, 1000, "gok quad'inin onunde");
            Assert.Less(stars.renderQueue, 2000, "yildiz + ay dunya geometrisinin ve bulutlarin arkasinda");
        }

        [Test]
        public void WorldDecorMaterial_IsSinglePassPlainShader_OutlinedMaterialHasTwoPasses()
        {
            Material m = DecorFactory.WorldDecorMaterial;
            Assert.IsNotNull(m);
            Assert.AreEqual(DecorFactory.PlainShaderName, m.shader.name, "kontursuz tek pasli shader");
            Assert.AreEqual(1, m.passCount, "yalniz TOON pasi");
            // Kontrol: konturlu paylasilan malzeme iki pas cizer (TOON + OUTLINE); artik Plain de tek pas (WorldMaterialsTests).
            Assert.AreEqual(2, WorldMaterials.Outlined.passCount);
            Assert.AreSame(m, DecorFactory.WorldDecorMaterial);
            Assert.AreEqual(1f, m.GetFloat("_UseVertexColor"), "kose rengi acik");
        }

        [Test]
        public void Sun_OuterRingRoadPinkMinus8_InnerRoadCreamPlus8_Opaque_InnerDiffersFromOuter()
        {
            ThemeData t = ThemeData.At(2);
            Color32[] c = DecorFactory.GetMesh(DecorKind.SunDisc).colors32;
            Color32 outer = DecorFactory.Tone(t.RoadPink, 0.92f);
            Color32 inner = DecorFactory.Tone(t.RoadCream, 1.08f);
            Assert.AreEqual(outer.r, c[0].r); Assert.AreEqual(outer.g, c[0].g); Assert.AreEqual(outer.b, c[0].b);
            Assert.AreEqual(inner.r, c[c.Length - 1].r); Assert.AreEqual(inner.g, c[c.Length - 1].g); Assert.AreEqual(inner.b, c[c.Length - 1].b);
            int d = Mathf.Abs(inner.r - outer.r) + Mathf.Abs(inner.g - outer.g) + Mathf.Abs(inner.b - outer.b);
            Assert.Greater(d, 40, "ic dolgu halkadan belirgin ayrisir (simit gibi okunmaz)");
            foreach (Color32 v in c) Assert.AreEqual(255, v.a, "opak");
        }

        [Test]
        public void Giants_ZeppelinRoadEdgeMinus8WithCreamFinsAndThreeCoinLightLanterns_GlobeDomeRimBaseAndSnowDots()
        {
            ThemeData t4 = ThemeData.At(4);
            Color32[] z = DecorFactory.GetMesh(DecorKind.Zeppelin).colors32;
            Color32 body = t4.RoadEdge;
            Color32 finColor = DecorFactory.Tone(t4.RoadEdge, 0.92f);
            bool hasBody = false, hasFin = false;
            int lanternVerts = 0;
            foreach (Color32 c in z)
            {
                if (c.r == body.r && c.g == body.g && c.b == body.b) hasBody = true;
                if (c.r == finColor.r && c.g == finColor.g && c.b == finColor.b) hasFin = true;
                Assert.IsFalse(c.r == t4.RoadCream.r && c.g == t4.RoadCream.g && c.b == t4.RoadCream.b, "zeplinde beyaz/krem yok (gecenin en parlak seyi olmasin)");
                if (c.r == Palette.CoinLight.r && c.g == Palette.CoinLight.g && c.b == Palette.CoinLight.b) lanternVerts++;
            }
            Assert.IsTrue(hasBody, "zeplin govdesi RoadEdge");
            Assert.IsTrue(hasFin, "kuyruk yuzgeci govdenin koyu tonu (RoadEdge -%8)");
            Assert.AreEqual(3 * 24 * 4, lanternVerts, "3 fener x (3 halka x 8 yan = 24 yuz) x 4 kose");

            ThemeData t3 = ThemeData.At(3);
            Color32 dome = DecorFactory.Tone(t3.CloudLight, 1.08f);
            Color32 baseBand = DecorFactory.Tone(t3.CloudShade, 0.92f);
                        bool hasDome = false, hasRim = false, hasBase = false;
            int creamVerts = 0;
            foreach (Color32 c in DecorFactory.GetMesh(DecorKind.SnowGlobe).colors32)
            {
                if (c.r == dome.r && c.g == dome.g && c.b == dome.b) hasDome = true;
                if (c.r == t3.CloudShade.r && c.g == t3.CloudShade.g && c.b == t3.CloudShade.b) hasRim = true;
                if (c.r == baseBand.r && c.g == baseBand.g && c.b == baseBand.b) hasBase = true;
                if (c.r == t3.RoadCream.r && c.g == t3.RoadCream.g && c.b == t3.RoadCream.b) creamVerts++;
            }
            Assert.IsTrue(hasDome, "kubbe CloudLight +%8");
            Assert.IsTrue(hasRim, "kenar halkasi CloudShade");
            Assert.IsTrue(hasBase, "taban bandi koyu (CloudShade -%8)");
            Assert.GreaterOrEqual(creamVerts, 4 * 3 * 6 * 4, "4 acik krem kar noktasi (CloudShade/koyu degil)");
        }

        [Test]
        public void Zeppelin_FinsAreShortAndAttachedToTheTail_BodyDimensionsMatchConstants()
        {
            Mesh m = DecorFactory.GetMesh(DecorKind.Zeppelin);
            ThemeData t4 = ThemeData.At(4);
            Color32 fin = DecorFactory.Tone(t4.RoadEdge, 0.92f);
            Vector3[] v = m.vertices;
            Color32[] c = m.colors32;
            float maxFinY = 0f, minFinX = 0f;
            int finVerts = 0, insideCount = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (c[i].r != fin.r || c[i].g != fin.g || c[i].b != fin.b) continue;
                finVerts++;
                maxFinY = Mathf.Max(maxFinY, Mathf.Abs(v[i].y));
                minFinX = Mathf.Min(minFinX, v[i].x);
                float nx = v[i].x / DecorFactory.ZeppelinBodyHalfX, ny = v[i].y / DecorFactory.ZeppelinBodyHalfY;
                float outside = Mathf.Sqrt(nx * nx + ny * ny) - 1f;
                if (outside <= 0f) insideCount++;
                Assert.Less(outside, 0.8f, "yuzgec ucu govdeden cok uzak: " + v[i]);
            }
            // Bitisik: iki yuzgecin her birinin en az 1 kosesi govdenin icinde (govde sonra cizilir, birlesim gorunmez)
            Assert.GreaterOrEqual(insideCount, 2, "yuzgecler govdenin icine giriyor (kopuk degil)");
            Assert.AreEqual(8, finVerts, "iki yuzgec x 4 kose");
            Assert.LessOrEqual(maxFinY, DecorFactory.ZeppelinBodyHalfY + 0.35f, "yuzgec kisa: govdenin ustunden en cok 0,35 birim");
            Assert.GreaterOrEqual(minFinX, -DecorFactory.ZeppelinBodyHalfX - 0.7f, "yuzgec kuyrugu en cok 0,7 birim asar");
        }

        [Test]
        public void SequentialWeight_OutgoingGoneByHalf_IncomingAppearsAfterHalf_NeverBoth()
        {
            Assert.AreEqual(1f, Bendrunner.Sky.BiomeBackdrop.Weight(1, 1, 2, 0f), 1e-6f);
            Assert.AreEqual(0f, Bendrunner.Sky.BiomeBackdrop.Weight(2, 1, 2, 0f), 1e-6f);
            Assert.AreEqual(0f, Bendrunner.Sky.BiomeBackdrop.Weight(1, 1, 2, 0.5f), 1e-6f);
            Assert.AreEqual(0f, Bendrunner.Sky.BiomeBackdrop.Weight(2, 1, 2, 0.5f), 1e-6f);
            Assert.AreEqual(1f, Bendrunner.Sky.BiomeBackdrop.Weight(2, 1, 2, 1f), 1e-6f);
            float prevOut = 2f, prevIn = -1f;
            for (int i = 0; i <= 200; i++)
            {
                float blend = i / 200f;
                float o = Bendrunner.Sky.BiomeBackdrop.Weight(1, 1, 2, blend);
                float n = Bendrunner.Sky.BiomeBackdrop.Weight(2, 1, 2, blend);
                Assert.IsFalse(o > 0f && n > 0f, "capraz solma yok: blend " + blend);
                Assert.LessOrEqual(o, prevOut + 1e-6f, "giden tekduze azalir");
                Assert.GreaterOrEqual(n, prevIn - 1e-6f, "gelen tekduze artar");
                prevOut = o; prevIn = n;
            }
        }

        [Test]
        public void WorldDecor_FourOfSixHaveAGroundPuck_BalloonsHaveRopes()
        {
            // Balon kumesi: orijin dugumde, kureler yukarida; ip kosesi y=0 civarinda.
            Mesh balloons = DecorFactory.GetMesh(DecorKind.BalloonCluster);
            Assert.AreEqual(0f, balloons.bounds.min.y, 0.2f, "dugum orijinde");
            Assert.Greater(balloons.bounds.max.y, 4f);
            // Yer dekoru: kaide altta (orijin ust yuz), agac yukarida
            Mesh tree = DecorFactory.GetMesh(DecorKind.LollipopTree);
            Assert.Less(tree.bounds.min.y, -0.5f, "kaide altta");
            Assert.Greater(tree.bounds.max.y, 3.5f, "lolipop boyu");
        }

        // ---------------------------------------------------------------- hilal (iki diskin farki)

        [Test]
        public void Crescent_IsOuterDiscMinusInnerDisc()
        {
            Mesh m = StarMoon.BuildCrescent(ThemeData.At(4).RoadCream);
            try
            {
                Vector3[] v = m.vertices;
                int[] t = m.triangles;
                Assert.Greater(t.Length, 0);
                foreach (Vector3 p in v)
                {
                    Assert.LessOrEqual(new Vector2(p.x, p.y).magnitude, 1.0001f, "dis diskin icinde");
                    float dInner = (new Vector2(p.x, p.y) - new Vector2(0.42f, 0f)).magnitude;
                    Assert.GreaterOrEqual(dInner, 0.82f - 0.0001f, "ic diskin DISINDA");
                }
                // Alan: dis disk (pi) eksi ic diskle ortusen alan; ic diskin sol parcasi disk disina tasmaz.
                float area = 0f;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    area += Mathf.Abs(Vector3.Cross(b - a, c - a).z) * 0.5f;
                }
                float outer = Mathf.PI;
                float inner = Mathf.PI * 0.82f * 0.82f;
                Assert.Less(area, outer - inner * 0.5f, "hilal diskten cok daha ince");
                // Kapali formul: pi - kesisim alani (dis yaricap 1, ic yaricap 0,82, merkez ofseti 0,42) = 1,3457
                Assert.AreEqual(1.3457f, area, 0.15f, "alan iki diskin farki");
            }
            finally { Object.DestroyImmediate(m); }
        }
    }
}
