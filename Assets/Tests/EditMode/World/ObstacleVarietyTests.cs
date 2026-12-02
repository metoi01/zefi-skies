using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using Bendrunner.Theme;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Dunya cesitliligi EditMode: collider olculeri tasarim tablosuyla (G x Y x D) birebir, etiketler, biyom
    /// derileri (her tur her biyomda; renkler palet/tema alanlari +-%8), kapali yay cozumu, uzakliga bagli hareket.
    /// </summary>
    public class ObstacleVarietyTests
    {
        private readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _made) if (go != null) Object.DestroyImmediate(go);
            _made.Clear();
        }

        private GameObject Make(ObstacleKind kind, int biome)
        {
            GameObject go = ObstacleFactory.Create(kind, biome);
            _made.Add(go);
            return go;
        }

        private static void AssertBox(BoxCollider box, float w, float bottom, float top, float d, string what)
        {
            const float e = 1e-4f;
            Assert.IsTrue(box.isTrigger, what + " trigger");
            Assert.AreEqual(w, box.size.x, e, what + " G");
            Assert.AreEqual(top - bottom, box.size.y, e, what + " Y");
            Assert.AreEqual(d, box.size.z, e, what + " D");
            Assert.AreEqual(bottom, box.center.y - box.size.y * 0.5f, e, what + " alt");
            Assert.AreEqual(0f, box.center.z - box.size.z * 0.5f, e, what + " on yuz z = 0");
            Assert.AreEqual(0f, box.center.x, e, what + " serit ortasi");
        }

        [Test]
        public void Colliders_MatchDesignSizes_InEveryBiome()
        {
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                AssertBox(Make(ObstacleKind.Block, b).GetComponent<BoxCollider>(), 3.4f, 0f, 2.5f, 1.6f, "Block b" + b);
                AssertBox(Make(ObstacleKind.Low, b).GetComponent<BoxCollider>(), 3.4f, 0f, 0.8f, 0.7f, "Low b" + b);
                AssertBox(Make(ObstacleKind.High, b).GetComponent<BoxCollider>(), 3.4f, 1.2f, 2.0f, 0.6f, "High b" + b);
                AssertBox(Make(ObstacleKind.MovingBlock, b).GetComponent<BoxCollider>(), 3.4f, 0f, 2.5f, 1.6f, "MovingBlock b" + b);
                AssertBox(Make(ObstacleKind.SpringPad, b).GetComponent<BoxCollider>(), 2.4f, 0f, 0.3f, 1.2f, "SpringPad b" + b);
                AssertBox(Make(ObstacleKind.Ramp, b).GetComponent<BoxCollider>(), 12f, 0f, 0.6f, 4f, "Ramp b" + b);
                AssertBox(Make(ObstacleKind.BoostPad, b).GetComponent<BoxCollider>(), 3.4f, 0f, 0.2f, 2f, "BoostPad b" + b);

                GameObject swing = Make(ObstacleKind.SwingBar, b);
                SwingBarMotion s = swing.GetComponent<SwingBarMotion>();
                s.Configure(ObstacleKind.Low, 20f);
                AssertBox(s.Box, 3.4f, 0f, 0.8f, 0.7f, "SwingBar-Low b" + b);
                Assert.IsFalse(s.Box.enabled, "SwingBar kutusu kilitten once kapali");
                s.Pose(19f, false);
                Assert.IsTrue(s.Box.enabled, "SwingBar kutusu kilitte acik");
                s.Configure(ObstacleKind.High, 20f);
                AssertBox(s.Box, 3.4f, 1.2f, 2.0f, 0.6f, "SwingBar-High b" + b);

                foreach (float g in new[] { 4f, 5f })
                {
                    GameObject gap = Make(ObstacleKind.Gap, b);
                    ObstacleFactory.SetLength(gap, g);
                    BoxCollider gb = gap.GetComponent<BoxCollider>();
                    Assert.IsTrue(gb.isTrigger);
                    Assert.AreEqual(new Vector3(4f, 0.5f, g - 1.2f).ToString(), gb.size.ToString(), "Gap algilayici (uclardan 0,6 kisa)");
                    Assert.AreEqual(new Vector3(0f, -0.25f, g * 0.5f).ToString(), gb.center.ToString());
                }
                foreach (float len in new[] { 6f, 12f })
                {
                    GameObject tunnel = Make(ObstacleKind.Tunnel, b);
                    ObstacleFactory.SetLength(tunnel, len);
                    BoxCollider[] boxes = tunnel.GetComponents<BoxCollider>();
                    Assert.AreEqual(3, boxes.Length, "Tunnel: tavan + 2 yan duvar");
                    AssertBox(boxes[0], 3.4f, 1.2f, 2.0f, len, "Tunnel tavan L " + len);
                    for (int k = 1; k <= 2; k++)
                    {
                        Assert.IsTrue(boxes[k].isTrigger);
                        Assert.AreEqual(new Vector3(0.3f, 2.0f, len), boxes[k].size, "Tunnel yan duvar G x Y x D");
                        Assert.AreEqual(0f, boxes[k].center.y - 1f, 1e-4f, "duvar y 0-2");
                        Assert.AreEqual(1.85f, Mathf.Abs(boxes[k].center.x), 1e-4f, "duvar tavanin hemen disinda");
                    }
                }
            }
        }

        [Test]
        public void Tags_HazardsAreObstacle_PadsAndGapAreNot()
        {
            foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.MovingBlock, ObstacleKind.SwingBar, ObstacleKind.Tunnel })
                Assert.AreEqual(ObstacleFactory.ObstacleTag, Make(k, 2).tag, k.ToString());
            foreach (ObstacleKind k in new[] { ObstacleKind.Gap, ObstacleKind.SpringPad, ObstacleKind.Ramp, ObstacleKind.BoostPad })
                Assert.AreNotEqual(ObstacleFactory.ObstacleTag, Make(k, 2).tag, k + " oldurmemeli");
        }

        [Test]
        public void Skins_BlockLowHigh_DifferPerBiome_AndEveryKindHasAMeshInEveryBiome()
        {
            foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High })
            {
                var seen = new HashSet<Mesh>();
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    Mesh m = ObstacleFactory.GetMesh(k, b);
                    Assert.IsNotNull(m);
                    Assert.Greater(m.vertexCount, 0);
                    Assert.IsTrue(seen.Add(m), k + " biyom " + b + " ayri deri olmali");
                }
            }
            foreach (ObstacleKind k in new[] { ObstacleKind.Gap, ObstacleKind.SpringPad, ObstacleKind.Ramp, ObstacleKind.MovingBlock, ObstacleKind.SwingBar, ObstacleKind.Tunnel, ObstacleKind.BoostPad })
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                    Assert.Greater(ObstacleFactory.GetMesh(k, b).vertexCount, 0, k + " b" + b);
        }

        [Test]
        public void SabahSkins_KeepTheirMeshNames_AndDefaultBiomeIsSabah()
        {
            // Sabah (biyom 0) derileri 2026-12-01'de yenilendi (EarlyObstacleTests: collider ayni, kose butcesi, tek pas);
            // adlar ve varsayilan biyom ayni kaldi.
            Assert.AreEqual("Block", ObstacleFactory.GetMesh(ObstacleKind.Block).name);
            Assert.AreEqual("Low", ObstacleFactory.GetMesh(ObstacleKind.Low).name);
            Assert.AreEqual("High", ObstacleFactory.GetMesh(ObstacleKind.High).name);
            Assert.AreSame(ObstacleFactory.GetMesh(ObstacleKind.Block, 0), ObstacleFactory.GetMesh(ObstacleKind.Block));
        }

        // Renkler: Palette ya da ThemeData alanlari, en cok +-%8 parlaklikla (yeni hex yok).
        [Test]
        public void SkinColors_ComeFromPaletteOrThemeFields_WithinEightPercentTone()
        {
            var bases = new List<Color32>
            {
                Palette.ObstacleLavender, Palette.ObstacleDark, Palette.RoadCream, Palette.RoadEdge, Palette.RoadPink,
                Palette.CoinBody, Palette.CoinLight, Palette.CoinDark, Palette.CloudLight, Palette.CloudBase, Palette.CloudMid,
                Palette.CloudShade, Palette.Shadow
            };
            foreach (ThemeData t in ThemeData.All)
                bases.AddRange(new[] { t.RoadPink, t.RoadCream, t.RoadEdge, t.CloudLight, t.CloudBase, t.CloudMid });

            ObstacleKind[] kinds =
            {
                ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.Gap, ObstacleKind.SpringPad,
                ObstacleKind.Ramp, ObstacleKind.SwingBar, ObstacleKind.Tunnel, ObstacleKind.BoostPad
            };
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                foreach (ObstacleKind k in kinds)
                {
                    Color32[] cols = ObstacleFactory.GetMesh(k, b).colors32;
                    var distinct = new HashSet<Color32>(cols);
                    foreach (Color32 c in distinct)
                        if (!(b == 0 && OutlineShell.IsShell(c))) // yalniz Sabah: pisirilmis kontur kabugu (Ink, alfa 0) govde rengi degil
                            Assert.IsTrue(IsToneOfAny(c, bases), k + " b" + b + " renk " + c + " palet/tema disi");
                }
            }
        }

        private static bool IsToneOfAny(Color32 c, List<Color32> bases)
        {
            foreach (Color32 b in bases)
            {
                for (float k = 0.92f; k <= 1.0801f; k += 0.01f)
                {
                    Color32 t = DecorFactory.Tone(b, k);
                    if (Mathf.Abs(t.r - c.r) <= 2 && Mathf.Abs(t.g - c.g) <= 2 && Mathf.Abs(t.b - c.b) <= 2) return true;
                }
            }
            return false;
        }

        // Kapali cozum, ince adimli Spring ile ayni yolu verir (model ayni; elle egri yok).
        [Test]
        public void SpringPath_MatchesFineSteppedSpring_ForPresets()
        {
            foreach (SpringPreset p in new[] { SpringPreset.LightSnappy, SpringPreset.SoftSlowHeavy, SpringPreset.Firm })
            {
                Spring s = SpringPresets.Create(p, 1f);
                for (int i = 1; i <= 2000; i++)
                {
                    s.Step(0f, 1f / 4000f);
                    if (i % 100 != 0) continue;
                    float x, v;
                    SpringPath.Evaluate(p, 1f, 0f, i / 4000f, out x, out v);
                    Assert.AreEqual(s.Value, x, 3e-3f, p + " x @" + i);
                    Assert.AreEqual(s.Velocity, v, 0.08f, p + " v @" + i);
                }
            }
        }

        [Test]
        public void MovingBlock_PoseIsFunctionOfDistanceOnly_AndSettlesOnTargetLane()
        {
            GameObject go = Make(ObstacleKind.MovingBlock, 2);
            MovingBlockMotion m = go.GetComponent<MovingBlockMotion>();
            float trig = PassabilityRules.RequiredTriggerDistance(24f);
            m.Configure(0f, 4f, trig);
            m.Pose(trig + 5f, 24f);
            Assert.AreEqual(0f, go.transform.localPosition.x, 1e-5f, "tetikten once yerinde");
            Assert.AreEqual(0f, m.LateralVelocity, 1e-5f);

            m.Pose(trig - 3f, 24f);
            float x1 = go.transform.localPosition.x;
            m.Pose(trig - 7f, 24f);
            m.Pose(trig - 3f, 24f); // geri ayni uzakliga: ayni konum (gecmis/zaman yok)
            Assert.AreEqual(x1, go.transform.localPosition.x, 1e-5f);
            Assert.Greater(x1, 0f);

            m.Pose(trig - 24f * 0.6f, 24f); // ~0,6 model sn sonra oturmus
            Assert.AreEqual(4f, go.transform.localPosition.x, 0.04f, "hedef seritte");
            Assert.AreEqual(0f, go.transform.localPosition.x + m.Rail.localPosition.x, 1e-4f, "ray dunyada yerinde (baslangic seridi)");
        }

        [Test]
        public void SwingBar_LocksAtFinalHeight_AndSwingIsDistanceDriven()
        {
            GameObject go = Make(ObstacleKind.SwingBar, 3);
            SwingBarMotion s = go.GetComponent<SwingBarMotion>();
            s.Configure(ObstacleKind.High, 21.2f);
            s.Pose(40f, false);
            Quaternion r40 = s.Pivot.localRotation;
            s.Pose(55f, false);
            s.Pose(40f, false);
            Assert.AreEqual(0f, Quaternion.Angle(r40, s.Pivot.localRotation), 1e-3f, "ayni uzaklik = ayni aci");
            s.Pose(21.2f - 24f, false); // 1 model sn sonra
            Assert.AreEqual(SwingBarMotion.HighBarY, s.BarY, 0.02f);
            Assert.AreEqual(SwingBarMotion.HighBarY, s.Bar.position.y, 0.05f, "cubuk dunyada kilit yuksekliginde");
            Assert.Less(Quaternion.Angle(Quaternion.identity, s.Pivot.localRotation), 0.5f, "kilitte salinim durur");

            s.Configure(ObstacleKind.Low, 21.2f);
            s.Pose(40f, true);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, s.Pivot.localRotation), 1e-4f, "hareketi azalt: salinim yok");
            s.Pose(21.2f - 24f, true);
            Assert.AreEqual(SwingBarMotion.LowBarY, s.BarY, 0.02f, "kilit yine olur");
        }
    }
}
