using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Uzun barikat nesnesi: collider 3,4 x 0..TallBlockHeight x 1,6 (yuksek ziplama tepesi + Pufo boyu + pay ustunde),
    /// tur Block ve Tall bayragi, tek renderer ve tek pasli kabuk malzemesi, biyom basina paylasilan mesh (kenar bandi biyom tonunda), palet renkleri,
    /// kose butcesi. Normal Block ve vagon on yuzu degismez.
    /// </summary>
    public class TallBarrierFactoryTests
    {
        /// <summary>Pufo'nun yuksek ziplama tepesinde gorsel ustu ile barikat tepesi arasi en az pay (m).</summary>
        private const float HeadroomMeters = 0.4f;

        private readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _made) if (go != null) Object.DestroyImmediate(go);
            _made.Clear();
        }

        private GameObject Make(ObstacleKind kind, int biome, bool tall)
        {
            GameObject go = ObstacleFactory.Create(kind, biome, tall);
            _made.Add(go);
            return go;
        }

        // Kirilma (MUTASYON): TallBlockHeight 2,5'e inerse (ya da kutu BlockHeight ile kurulursa) kirmizi.
        [Test]
        public void TallBox_ClearsHighJumpApexPlusPufoPlusMargin()
        {
            float pufoHeight = 2f * PufoTuning.BodyHalfY * PufoTuning.VisualScale;
            float need = PowerUpConfig.HighJumpApex + pufoHeight + HeadroomMeters;
            Assert.GreaterOrEqual(WorldLayout.TallBlockHeight, need - 1e-4f, "barikat boyu");
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                BoxCollider box = Make(ObstacleKind.Block, b, true).GetComponent<BoxCollider>();
                Assert.IsTrue(box.isTrigger);
                Assert.AreEqual(WorldLayout.ObstacleWidth, box.size.x, 1e-4f, "G");
                Assert.AreEqual(ChunkLibrary.BlockDepth, box.size.z, 1e-4f, "D: Block ile ayni");
                Assert.AreEqual(0f, box.center.y - box.size.y * 0.5f, 1e-4f, "alt y 0");
                Assert.GreaterOrEqual(box.center.y + box.size.y * 0.5f, need - 1e-4f, "kutu tepesi b" + b);
                Assert.AreEqual(0f, box.center.z - box.size.z * 0.5f, 1e-4f, "on yuz z 0");
            }
        }

        [Test]
        public void TallObject_IsBlockWithTallFlag_NormalBlockAndOthersUnchanged()
        {
            GameObject tall = Make(ObstacleKind.Block, 2, true);
            ObstacleInfo info = tall.GetComponent<ObstacleInfo>();
            Assert.AreEqual(ObstacleKind.Block, info.Kind);
            Assert.IsTrue(ObstacleFlags.IsTallBlock(info.Kind, info.Flags));
            Assert.AreEqual(2, info.Biome);
            Assert.AreEqual(ObstacleFactory.ObstacleTag, tall.tag);
            Assert.AreEqual(1, tall.GetComponentsInChildren<BoxCollider>(true).Length, "tek collider (kokte)");

            GameObject block = Make(ObstacleKind.Block, 2, false);
            Assert.AreEqual(WorldLayout.BlockHeight, block.GetComponent<BoxCollider>().size.y, 1e-4f, "normal Block 2,5 kalir");
            Assert.IsFalse(ObstacleFlags.IsTallBlock(ObstacleKind.Block, block.GetComponent<ObstacleInfo>().Flags));
            Assert.AreNotSame(block.GetComponentInChildren<MeshFilter>().sharedMesh, tall.GetComponent<MeshFilter>().sharedMesh);

            GameObject low = Make(ObstacleKind.Low, 2, true);
            Assert.AreEqual(WorldLayout.LowHeight, low.GetComponent<BoxCollider>().size.y, 1e-4f, "Tall yalniz Block'u etkiler");
            Assert.AreEqual(2.5f, PassabilityTuning.DeckTopY, 1e-4f, "guverte Block'tan bagimsiz");
        }

        [Test]
        public void TallMesh_OneRendererShellMaterial_SharedAcrossBiomes_Budget()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Renderer[] rs = Make(ObstacleKind.Block, b, true).GetComponentsInChildren<Renderer>(true);
                Assert.AreEqual(1, rs.Length, "tek renderer");
                Assert.AreSame(OutlineShell.Material, rs[0].sharedMaterial, "Sabah Block/Drop ile ayni tek pasli malzeme");
                Assert.AreSame(ObstacleFactory.TallBlockMesh(b), rs[0].GetComponent<MeshFilter>().sharedMesh, "biyom basina paylasilan mesh");
            }
            Mesh shared = ObstacleFactory.TallBlockMesh(0);
            Bounds bb = shared.bounds;
            Assert.LessOrEqual(bb.max.y, WorldLayout.TallBlockHeight + 0.05f, "gorsel collider'dan yuksek degil");
            Assert.GreaterOrEqual(bb.max.y, WorldLayout.TallBlockHeight - 0.15f, "gorsel collider boyunda");
            Assert.LessOrEqual(bb.size.x, WorldLayout.ObstacleWidth + 0.05f, "serit genisliginde");
            int blockMax = 0;
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
                blockMax = Mathf.Max(blockMax, ObstacleFactory.GetMesh(ObstacleKind.Block, b).vertexCount);
            Debug.Log("[TALL] kose " + shared.vertexCount + " / en buyuk Block derisi " + blockMax);
            Assert.LessOrEqual(shared.vertexCount, Mathf.FloorToInt(blockMax * 1.5f), "kose butcesi");
            int shell = 0;
            foreach (Color32 c in shared.colors32) if (OutlineShell.IsShell(c)) shell++;
            Assert.Greater(shell, shared.vertexCount / 3, "kontur kabugu mesh'e pisirilmis");
            for (int b = 1; b < ZoneRules.BiomeCount; b++)
                Assert.AreEqual(shared.vertexCount, ObstacleFactory.TallBlockMesh(b).vertexCount, "biyomlar ayni bicim, yalniz ton farkli");
        }

        // Renkler paletten ya da barikatin kiraz ailesinden: kiraz + sicak krem seritli seker dikmeler, sicak tahta taban, sari lamba, biyom tonunda
        // kenar bandi (Nane'de mercan; yesil kenar degil). Adacayi yesili (Accent, Nane yol kenari) yok; en az 5 ayri govde tonu.
        [Test]
        public void TallMesh_LayeredWarmPaletteColors_BiomeTrim_NoSage()
        {
            Color32 naneEdge = Bendrunner.Theme.ThemeData.At(1).RoadEdge;
            var trims = new HashSet<Color32>();
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                Color32 trim = ObstacleFactory.TallTrim(b);
                trims.Add(trim);
                var allowed = new HashSet<Color32>
                {
                    Palette.RoadCream, ObstacleFactory.TallCherry, ObstacleFactory.TallCherryDark, ObstacleFactory.TallCherryLight, DecorFactory.Tone(Palette.WagonWood, 0.92f), DecorFactory.Tone(Palette.WagonWood, 1.08f),
                    Palette.CoinBody, Palette.CoinLight, Palette.CoinDark, trim
                };
                var seen = new HashSet<Color32>();
                foreach (Color32 c in ObstacleFactory.TallBlockMesh(b).colors32)
                {
                    if (OutlineShell.IsShell(c)) continue;
                    Color32 opaque = new Color32(c.r, c.g, c.b, 255);
                    Assert.IsTrue(allowed.Contains(opaque), "b" + b + " palet disi renk " + c);
                    seen.Add(opaque);
                }
                Assert.IsFalse(seen.Contains(Palette.Accent), "adacayi yesili yok");
                Assert.IsFalse(seen.Contains(naneEdge), "yesil yol kenari yok");
                Assert.IsTrue(seen.Contains(ObstacleFactory.TallCherry) && seen.Contains(Palette.RoadCream), "kiraz / sicak krem seritler");
                Assert.IsFalse(seen.Contains(Palette.WagonCandy), "vagon ahududusundan ayri ton");
                Assert.IsTrue(seen.Contains(Palette.CoinBody) && seen.Contains(Palette.CoinLight), "parlak tepeli uyari lambasi");
                Assert.IsTrue(seen.Contains(trim), "biyom tonunda kenar bandi");
                Assert.GreaterOrEqual(seen.Count, 6, "b" + b + ": katmanli renk (tek duz renk degil)");
            }
            Assert.GreaterOrEqual(trims.Count, 4, "kenar bandi biyoma gore ton degistirir");
        }
    }
}
