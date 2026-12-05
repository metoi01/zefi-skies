using System;
using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Yuksek rotalar: GroundField,
    /// ChunkMeta.Decks, katmanli gecilebilirlik, vagon kaliplari, CoinPath guverte yuksekligi, ustten giris sinifi.
    /// </summary>
    public class WagonTests
    {
        private const float Top = 2.5f;

        private static ChunkObstacle Wagon(int lane, float z0, float z1, byte flags = ObstacleFlags.RampFront)
        {
            return new ChunkObstacle(lane, z0, z1, ObstacleKind.Wagon, lane, ObstacleKind.Wagon, 0f, flags);
        }

        private static ChunkObstacle Block(int lane, float z)
        {
            return new ChunkObstacle(lane, z, z + ChunkLibrary.BlockDepth, ObstacleKind.Block);
        }

        private static ChunkObstacle Low(int lane, float z)
        {
            return new ChunkObstacle(lane, z, z + ChunkLibrary.LowDepth, ObstacleKind.Low);
        }

        private static ChunkObstacle High(int lane, float z)
        {
            return new ChunkObstacle(lane, z, z + ChunkLibrary.HighDepth, ObstacleKind.High);
        }

        private static ChunkObstacle Swing(int lane, float z, float trigger)
        {
            return new ChunkObstacle(lane, z, z + ChunkLibrary.LowDepth, ObstacleKind.SwingBar, lane, ObstacleKind.Low, trigger, 0);
        }

        private static ChunkObstacle[] Join(params ChunkObstacle[][] parts)
        {
            List<ChunkObstacle> all = new List<ChunkObstacle>();
            foreach (ChunkObstacle[] p in parts) all.AddRange(p);
            return all.ToArray();
        }

        private static ChunkMeta Chunk(string id, float length, params ChunkObstacle[] obs)
        {
            return new ChunkMeta(id, length, obs, 0, 1, 2, null, id);
        }

        // ---- GroundField birim ----

        // Kirilma (MUTASYON 3): Deck.ProfileAt rampada 0 donerse rampa ortasi 1,25 beklentisi kirmizi.
        [Test]
        public void GroundField_RampMid_Deck_AfterEnd_NeighborLane_HighestWins()
        {
            Deck d = Deck.FromWagon(Wagon(1, 10f, 34f));
            List<Deck> list = new List<Deck> { d };
            float x = GroundField.LaneX(1);
            Assert.AreEqual(0f, GroundField.HeightAt(list, x, 9.99f), 1e-5f, "rampa onu");
            Assert.AreEqual(1.25f, GroundField.HeightAt(list, x, 13f), 1e-5f, "rampa ortasi");
            Assert.AreEqual(Top, GroundField.HeightAt(list, x, 16f), 1e-5f, "rampa tepesi");
            Assert.AreEqual(Top, GroundField.HeightAt(list, x, 25f), 1e-5f, "guverte");
            Assert.AreEqual(Top, GroundField.HeightAt(list, x, 34f), 1e-5f, "rampasiz uc (dahil)");
            Assert.AreEqual(0f, GroundField.HeightAt(list, x, 34.01f), 1e-5f, "uc sonrasi");
            Assert.AreEqual(0f, GroundField.HeightAt(list, GroundField.LaneX(0), 25f), 1e-5f, "komsu serit");
            Assert.AreEqual(0f, GroundField.HeightAt(list, GroundField.LaneX(2), 25f), 1e-5f, "komsu serit");
            Assert.AreEqual(Top, GroundField.HeightAt(list, x + 1.7f, 25f), 1e-5f, "govde kenari (|dx| = 1,7) ustunde");
            Assert.AreEqual(0f, GroundField.HeightAt(list, x + 1.71f, 25f), 1e-5f, "govde disi");

            // Kesisen iki guverte (ayni serit): en yuksek kazanir.
            list.Add(Deck.FromWagon(Wagon(1, 30f, 50f)));
            Assert.AreEqual(Top, GroundField.HeightAt(list, x, 32f), 1e-5f, "ikinci rampanin ustunde ilk guverte (en yuksek)");
            Assert.AreEqual(Top * 5f / 6f, GroundField.HeightAt(list, x, 35f), 1e-5f, "ilki bitti: ikinci rampa");
        }

        [Test]
        public void GroundField_RampBack_WorldOffset_AndLaneX()
        {
            Assert.AreEqual(-4f, GroundField.LaneX(0));
            Assert.AreEqual(0f, GroundField.LaneX(1));
            Assert.AreEqual(4f, GroundField.LaneX(2));
            Deck back = Deck.FromWagon(Wagon(2, 0f, 20f, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack)));
            Assert.AreEqual(1.25f, back.ProfileAt(17f), 1e-5f, "arka rampa ortasi");
            Assert.AreEqual(0f, back.ProfileAt(20f), 1e-5f, "arka rampa sonu");
            Deck front = Deck.FromWagon(Wagon(0, 0f, 12f, 0));
            Assert.AreEqual(Top, front.ProfileAt(0f), 1e-5f, "rampasiz on yuz");

            GroundField field = new GroundField();
            ChunkMeta c = Chunk("W", 38f, Wagon(2, 6f, 30f));
            field.AddChunk(c, 100f);
            Assert.AreEqual(1, field.Decks.Count);
            Assert.AreEqual(1.25f, field.HeightAt(4f, 109f), 1e-5f, "dunya z'si = parca basi + z");
            Assert.AreEqual(0f, field.HeightAt(4f, 9f), 1e-5f);
            field.Clear();
            Assert.AreEqual(0f, field.HeightAt(4f, 120f));
            Assert.Throws<ArgumentException>(() => new Deck(1, 0f, 10f, Top, 6f, 6f), "rampalar boya sigmali");
        }

        // ---- veri modeli ----

        [Test]
        public void DataModel_WagonEnumFlagsTuningAndDecks()
        {
            Assert.AreEqual(11, (int)ObstacleKind.Wagon);
            Assert.AreEqual(8, ObstacleFlags.RampFront);
            Assert.AreEqual(16, ObstacleFlags.RampBack);
            Assert.AreEqual(32, ObstacleFlags.OnDeck);
            Assert.AreEqual(2.5f, PassabilityTuning.DeckTopY);
            Assert.AreEqual(6f, PassabilityTuning.DeckRampMeters);
            Assert.AreEqual(12f, PassabilityTuning.DeckMinMeters);
            Assert.AreEqual(30f, PassabilityTuning.DeckMaxMeters);
            Assert.AreEqual(0.714f, PassabilityTuning.DeckDropSeconds, 1e-3f);
            Assert.AreEqual(2, ZoneRules.UnlockZone(ObstacleKind.Wagon));
            Assert.AreEqual(3, (int)CoinRecipe.Deck);

            ChunkMeta c = Chunk("W", 57f, Block(0, 8f), Wagon(1, 6f, 30f), Wagon(2, 10f, 22f, 0));
            Assert.AreEqual(2, c.Decks.Count);
            Assert.AreEqual(1, c.Decks[0].Lane);
            Assert.AreEqual(6f, c.Decks[0].ZStart);
            Assert.AreEqual(30f, c.Decks[0].ZEnd);
            Assert.AreEqual(6f, c.Decks[0].RampFrontLen);
            Assert.AreEqual(0f, c.Decks[0].RampBackLen);
            Assert.AreEqual(0f, c.Decks[1].RampFrontLen);
            Assert.AreEqual(0, Chunk("E", 19f).Decks.Count);
            Assert.AreEqual(ChunkMeta.AllLanesMask, c.ExitSafeMask, "son 4,5 m bos");
            Assert.Throws<ArgumentException>(() => Chunk("bad", 57f, Wagon(1, 5f, 15f, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack))),
                "ChunkMeta: iki rampa (12 m) 10 m'lik vagona sigmaz");
            Assert.DoesNotThrow(() => Chunk("ok", 57f, Wagon(1, 5f, 17f, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack))));
            Assert.IsFalse(ChunkMeta.HasLane(Chunk("F", 57f, Wagon(1, 2f, 30f)).EntrySafeMask, 1), "vagon serit giris penceresinde: guvensiz");
        }

        // ---- gecilebilirlik ----

        // Ogretici geometri: rampa ile cikilir, uctan inilir; v_lo, 12, 15,6'da gecilebilir. Yol guverteden gecer (Layer 1).
        [Test]
        public void Rules_TutorialGeometry_PassableAndPathRunsOnDeck()
        {
            ChunkMeta c = Chunk("T", 57f, Wagon(1, 6f, 30f));
            foreach (float v in new[] { PassabilityTuning.VLo, 12f, 15.6f })
                Assert.IsTrue(PassabilityRules.IsPairPassable(null, c, v), "@" + v);
            List<PassabilityRules.PathStep> path = new List<PassabilityRules.PathStep>();
            Assert.IsTrue(PassabilityRules.TryFindPath(c, 1, 12f, path));
            bool onDeck = false;
            foreach (PassabilityRules.PathStep s in path)
            {
                Assert.AreEqual(1, s.Lane, "orta seritte kalir");
                if (s.Layer == 1 && s.ToLayer == 1)
                {
                    onDeck = true;
                    Assert.LessOrEqual(s.ZStart, 6.01f);
                    Assert.GreaterOrEqual(s.ZEnd, 29.7f);
                }
            }
            Assert.IsTrue(onDeck, "yol guverteden gecmeli");
        }

        // Yer -> guverte yalniz on rampadan: rampasiz on yuzlu vagon seridini tum boyunca kapatir; yan seritler duvarliysa
        // gecilemez (yandan binis yok). Rampali ayni duzen gecilebilir.
        [Test]
        public void Rules_BoardOnlyViaRamp_NoSideBoarding()
        {
            ChunkMeta noRamp = Chunk("A", 57f, Wagon(1, 8f, 32f, 0), Block(0, 26f), Block(2, 26f));
            ChunkMeta ramp = Chunk("B", 57f, Wagon(1, 8f, 32f), Block(0, 26f), Block(2, 26f));
            foreach (float v in new[] { PassabilityTuning.VLo, 12f })
            {
                Assert.IsFalse(PassabilityRules.IsPairPassable(null, noRamp, v), "rampasiz: binis yok @" + v);
                Assert.IsTrue(PassabilityRules.IsPairPassable(null, ramp, v), "rampali: binilir @" + v);
            }
            // Rampanin onu Block ile kapali: yandan rampaya girilmez.
            ChunkMeta blockedFoot = Chunk("C", 57f, Block(1, 6.5f), Wagon(1, 8f, 32f), Block(0, 26f), Block(2, 26f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, blockedFoot, 12f));
        }

        // Inis penceresi: rampasiz ucun arkasinda (herhangi seritte) engel ya da parca disina tasma -&gt; gecersiz.
        [Test]
        public void Rules_EndLandingWindow_ObstacleOrOverflow_Invalid()
        {
            float v = 12f;
            float land = PassabilityRules.DeckEndLandingMeters(v);
            Assert.AreEqual(v * (0.714f + 0.5f) + 3f, land, 0.01f);
            AirWindow w;
            Assert.IsTrue(PassabilityRules.TryGetClearWindow(Wagon(1, 5f, 20f), v, out w));
            Assert.AreEqual(20f, w.ZStart);
            Assert.AreEqual(20f + land, w.ZEnd, 1e-4f);
            Assert.IsFalse(PassabilityRules.TryGetClearWindow(Wagon(1, 5f, 20f, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack)), v, out w),
                "arka rampali uc dusurmez");

            Assert.IsTrue(PassabilityRules.IsPairPassable(null, Chunk("ok", 57f, Wagon(1, 5f, 20f)), v));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, Chunk("in", 57f, Wagon(1, 5f, 20f), Block(0, 30f)), v), "pencerede Block");
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, Chunk("out", 38f, Wagon(1, 5f, 22f)), v), "pencere parca disinda");
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, Chunk("deck", 57f,
                new ChunkObstacle(1, 10f, 11f, ObstacleKind.Low, 1, ObstacleKind.Low, 0f, ObstacleFlags.OnDeck), Wagon(1, 5f, 20f)), v),
                "MVP: guverte ustu engel yok");
        }

        // Guverteden yana inis: hedef seritte v (T_drop + 0,5 + 0,35) + 3 boyunca yer bos olmali.
        [Test]
        public void Rules_SideExit_NeedsClearLanding_DeckToDeck()
        {
            float v = 12f;
            float side = PassabilityRules.DeckSideLandingMeters(v, PassabilityTuning.DefaultSwitchSeconds);
            Assert.AreEqual(v * (0.714f + 0.5f + 0.35f) + 3f, side, 0.01f);
            // Uc inisi parca izgarasina sigmaz (38 + 17,6 > 57 - 4,5; pencere parcada); yalniz yandan inilerek gecilir.
            ChunkMeta sideOnly = Chunk("S", 57f, Wagon(1, 6f, 38f), Block(0, 2f), Block(2, 2f));
            Assert.IsTrue(PassabilityRules.HasPassablePath(sideOnly, v), "yandan inis");
            ChunkMeta noSide = Chunk("S0", 57f, Wagon(1, 6f, 38f), Block(0, 2f), Block(2, 2f),
                Block(0, 20f), Block(2, 20f), Block(0, 30f), Block(2, 30f));
            Assert.IsFalse(PassabilityRules.HasPassablePath(noSide, v), "yan inis bolgeleri dolu, uc inisi izgara disi: gecilemez");
            // Guverteden guverteye: iki komsu vagon; ikinci serit sonra duvarla kapali degil.
            ChunkMeta roof = Chunk("R", 57f, Wagon(0, 6f, 30f), Wagon(1, 6f, 30f), Block(2, 5f), Block(1, 4f));
            List<PassabilityRules.PathStep> path = new List<PassabilityRules.PathStep>();
            Assert.IsTrue(PassabilityRules.TryFindPath(roof, 0, v, path), "sol vagon gecilebilir");
        }

        // Guverteden yana inis yolunda HICBIR tur engel olmamali (dusen/suzulen oyuncu ziplayamaz, egilemez). Duzen: yan
        // seritler z 2 ve 12'de Block ile duvarli (yerden gecilemez), vagon 6-38 (uc inisi izgaraya sigmaz: 38 + 17,6 &gt; 52,5;
        // pencere parcada); yan inis yolunda z 20 ve 30'da Low/High (ya da SwingBar) var -&gt; gecilemez.
        // Kirilma (MUTASYON): yan inis kontrolu ClearRun yerine OpenRun'a donerse Low/High "acik" sayilir, parca gecilebilir olur.
        [Test]
        public void Rules_SideExit_AnyObstacleKindInLanding_Impassable()
        {
            float v = 12f;
            float trig = PassabilityRules.RequiredTriggerDistance(PassabilityTuning.VHi);
            ChunkObstacle[] walls = { Block(0, 2f), Block(2, 2f), Block(0, 12f), Block(2, 12f) };
            ChunkObstacle[][] fillers =
            {
                new[] { Low(0, 20f), High(2, 20f), High(0, 30f), Low(2, 30f) },
                new[] { Low(0, 20f), Low(2, 20f), Low(0, 30f), Low(2, 30f) },
                new[] { High(0, 20f), High(2, 20f), High(0, 30f), High(2, 30f) },
                new[] { Swing(0, 20f, trig), Swing(2, 20f, trig), Swing(0, 30f, trig), Swing(2, 30f, trig) },
            };
            ChunkMeta open = Chunk("open", 57f, Join(walls, new[] { Wagon(1, 6f, 38f) }));
            Assert.IsTrue(PassabilityRules.HasPassablePath(open, v), "yan inis yolu bos: gecilir (duzen gecerli)");
            for (int k = 0; k < fillers.Length; k++)
            {
                ChunkMeta c = Chunk("fill" + k, 57f, Join(walls, fillers[k], new[] { Wagon(1, 6f, 38f) }));
                Assert.IsFalse(PassabilityRules.HasPassablePath(c, v), "yan inis yolunda engel: gecilemez, duzen " + k);
                Assert.IsFalse(PassabilityRules.IsPairPassable(null, c, v), "duzen " + k);
            }
        }

        // Kural "gecilebilir" derse bagimsiz benzetim (yukseklikli PlayerSim) de yasamali; tuzaklar dahil.
        // Kirilma (MUTASYON 2): CanBoard "yalniz rampadan, ayni seritten" yerine hep true donerse kural rampasiz vagona yandan
        // binisi gecilebilir sayar; benzetimde 2,5 m yan yuze ziplanamaz (tepe 1,49) -&gt; olum -&gt; kirmizi.
        [Test]
        public void Sim_RulesPassableImpliesAlive_WagonChunksAndTraps()
        {
            List<ChunkMeta> chunks = new List<ChunkMeta>
            {
                Chunk("tut", 57f, Wagon(1, 6f, 30f)),
                Chunk("trapNoRamp", 57f, Wagon(1, 8f, 32f, 0), Block(0, 26f), Block(2, 26f)),
                Chunk("trapFoot", 57f, Block(1, 6.5f), Wagon(1, 8f, 32f), Block(0, 26f), Block(2, 26f)),
                Chunk("ramped", 57f, Wagon(1, 8f, 32f), Block(0, 26f), Block(2, 26f)),
                Chunk("climbWall", 57f, Wagon(1, 8f, 25f), Block(0, 20f), Block(2, 20f)),
                Chunk("sideOnly", 57f, Wagon(1, 6f, 38f), Block(0, 2f), Block(2, 2f)),
                Chunk("sideLate", 57f, Wagon(1, 6f, 38f), Block(0, 2f), Block(2, 2f), Block(0, 20f), Block(2, 20f)),
                Chunk("roof", 57f, Wagon(0, 6f, 30f), Wagon(1, 6f, 30f), Block(2, 5f)),
                Chunk("short", 38f, Wagon(2, 5f, 17f)),
                Chunk("lowAfter", 57f, Wagon(1, 5f, 17f), new ChunkObstacle(0, 10f, 10.5f, ObstacleKind.Low), new ChunkObstacle(2, 16f, 16.5f, ObstacleKind.High)),
            };
            foreach (Phrase p in new[] { PatternLibrary.WagonTutorial, FindPhrase("W_ClimbOrDodge") })
                foreach (Phrase variant in PatternLibrary.Variants(p))
                    chunks.Add(FromPhrase(variant, 57f));

            int proven = 0;
            Assert.IsFalse(PlayerSim.Alive(new[] { chunks[1] }, 12f), "benzetim: rampasiz vagona yandan binilmez");
            foreach (float v in new[] { PassabilityTuning.VLo, 12f, 15.6f })
            {
                foreach (ChunkMeta c in chunks)
                {
                    if (!PassabilityRules.IsPairPassable(null, c, v)) continue;
                    proven++;
                    if (!PlayerSim.Alive(new[] { c }, v))
                        Assert.Fail("kural gecilebilir dedi, benzetim oldu: " + c.Id + " @" + v);
                }
            }
            TestContext.Out.WriteLine("[VAGON BENZETIM] kuralca gecilebilir: " + proven);
            Assert.GreaterOrEqual(proven, 15);
        }

        // Benzetimin kendi yukseklik modeli: rampadan cikar, uctan duser; rampasiz on yuze kosan olur.
        [Test]
        public void Sim_Sanity_RampClimb_FrontFaceDies()
        {
            Assert.IsTrue(PlayerSim.Alive(new[] { Chunk("tut", 57f, Wagon(1, 6f, 30f)) }, 12f));
            // Uc serit de rampasiz vagonla kapali: on yuz (2,5 m) asilamaz.
            ChunkMeta wall = Chunk("wall", 57f, Wagon(0, 8f, 30f, 0), Wagon(1, 8f, 30f, 0), Wagon(2, 8f, 30f, 0));
            Assert.IsFalse(PlayerSim.Alive(new[] { wall }, 12f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, wall, 12f));
            // Uc serit rampali: hepsine cikilir.
            ChunkMeta ramps = Chunk("ramps", 57f, Wagon(0, 8f, 30f), Wagon(1, 8f, 30f), Wagon(2, 8f, 30f));
            Assert.IsTrue(PlayerSim.Alive(new[] { ramps }, 12f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(null, ramps, 12f));
        }

        // ---- kaliplar ve composer ----

        [Test]
        public void Library_WagonPatterns_Structure()
        {
            Phrase tut = PatternLibrary.WagonTutorial;
            Assert.IsTrue(tut.SetPiece && tut.Tutorial);
            Assert.AreEqual(0, tut.Tier);
            Assert.AreEqual(2, tut.MinZone);
            Assert.AreEqual(CoinRecipe.Deck, tut.Coins);
            Assert.AreEqual(1, tut.Items.Count);
            PhraseItem w = tut.Items[0];
            Assert.AreEqual(ObstacleKind.Wagon, w.Kind);
            Assert.AreEqual(1, w.Lane, "orta serit");
            Assert.AreEqual(24f, w.Depth, "6 m rampa + 18 m guverte");
            Assert.AreEqual(ObstacleFlags.RampFront, w.Flags, "rampasiz uc");
            Assert.AreEqual(1, PatternLibrary.Variants(tut).Count, "varyant yok");
            for (int b = 0; b < ZoneRules.BiomeCount; b++)
                CollectionAssert.DoesNotContain(PatternLibrary.Tutorials(b), tut, "bolge basi ogreticisi degil");

            Phrase normal = FindPhrase("W_ClimbOrDodge");
            Assert.IsTrue(normal.SetPiece);
            Assert.IsFalse(normal.Tutorial);
            Assert.AreEqual(2, normal.MinZone);
            foreach (Phrase p in PatternLibrary.All)
                foreach (PhraseItem it in p.Items)
                    if (it.Kind == ObstacleKind.Wagon)
                    {
                        Assert.GreaterOrEqual(it.Depth, PassabilityTuning.DeckMinMeters, p.Id);
                        Assert.LessOrEqual(it.Depth, PassabilityTuning.DeckMaxMeters, p.Id);
                    }
        }

        // Bolge 2, 12 m/sn: ogretici bolge ici parca >= 6'da ilk vagon olarak cikar; ondan once vagon yok; 57 m set-piece.
        // WagonsEnabled false iken hicbir bolgede vagon yok.
        // Kirilma: ogretici kapisi (parca >= 6) ya da "once ogretici" kurali kaldirilirsa.
        [Test]
        public void Composer_WagonTutorialFirst_AfterChunk6_AndGate()
        {
            int taught = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                PatternComposer c = new PatternComposer(seed, true, ZoneRules.ZoneMeters);
                c.WagonsEnabled = true;
                bool seen = false;
                for (int i = 0; i < 31; i++)
                {
                    ChunkMeta m = c.Next(12f, 0.3f, 2, i);
                    if (m.Decks.Count == 0) continue;
                    if (!seen)
                    {
                        Assert.AreEqual(PatternLibrary.WagonTutorial.Id, m.PatternId, "ilk vagon ogretici, seed " + seed);
                        Assert.GreaterOrEqual(i, ZoneRules.WagonTutorialMinChunk, "seed " + seed);
                        Assert.AreEqual(57f, m.Length);
                        seen = true;
                        taught++;
                    }
                }
            }
            TestContext.Out.WriteLine("[VAGON] bolge 2 ogretici: " + taught + "/200");
            Assert.GreaterOrEqual(taught, 180);

            for (int seed = 0; seed < 50; seed++)
            {
                PatternComposer off = new PatternComposer(seed);
                while (off.Meters < 6f * ZoneRules.ZoneMeters)
                {
                    ChunkMeta m = off.Next(14f, 0.5f);
                    Assert.AreEqual(0, m.Decks.Count, "WagonsEnabled false iken vagon");
                }
            }
        }

        // Altin dizi: main (7fcf8f7, vagonsuz cekirdek) ayni yoklamayla 20 tohum x 6 bolge = 3472 parca, FNV-1a karmasi
        // 4947597306653334944 uretti. Ziplama (JumpV0 6 -> 5,4) ve kanit tavani (MaxRunSpeed 24 -> 27) gecilebilirligi
        // degistirdiginden altin yeniden alindi: 3479 parca, 18132674921268440501. WagonsEnabled false (varsayilan ve acik
        // atama) iken ayni dunyayi uretmeli.
        // Kirilma: bayrak kapaliyken rastgele dizi, kalip havuzu sirasi ya da gecilebilirlik eski parcalarda degisirse.
        [Test]
        public void Composer_WagonsDisabled_MatchesMainGolden()
        {
            Assert.AreEqual("3479:18132674921268440501", GoldenProbe(null));
            Assert.AreEqual("3479:18132674921268440501", GoldenProbe(false));
        }

        private static string GoldenProbe(bool? wagons)
        {
            ulong h = 14695981039346656037UL;
            int chunks = 0;
            for (int seed = 0; seed < 20; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                if (wagons.HasValue) c.WagonsEnabled = wagons.Value;
                while (c.Meters < 6f * ZoneRules.ZoneMeters)
                {
                    int zone = ZoneRules.ZoneAt(c.Meters);
                    ChunkMeta m = c.Next(12f + zone, 0.6f);
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    sb.Append(m.Id).Append('|').Append(m.Length.ToString("R")).Append('|');
                    foreach (ChunkObstacle o in m.Obstacles)
                        sb.Append((int)o.Kind).Append(':').Append(o.Lane).Append('@').Append(o.ZStart.ToString("R")).Append(';');
                    foreach (char ch in sb.ToString()) { h ^= ch; h *= 1099511628211UL; }
                    chunks++;
                }
            }
            return chunks + ":" + h;
        }

        // WagonsEnabled false iken composer eski dunyayi birebir uretir (rastgele dizi degismez): ayni tohumla iki composer,
        // biri hic dokunulmamis, digeri acikca false; ayrica true acildiginda bolge 1'de (vagon yok) dizi ayni.
        [Test]
        public void Composer_WagonsDisabled_SameWorld()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                PatternComposer a = new PatternComposer(seed), b = new PatternComposer(seed);
                b.WagonsEnabled = true;
                while (a.Meters < ZoneRules.ZoneMeters - 60f)
                {
                    ChunkMeta x = a.Next(13f, 0.4f), y = b.Next(13f, 0.4f);
                    Assert.AreEqual(x.Id, y.Id, "bolge 1 ayni, seed " + seed);
                }
            }
        }

        // ---- CoinPath ----

        // Ogretici: rampa onunde 3 coin (y 1), rampada 3 coin egim boyunca (y = h + 1), guvertede 9 coin (y 3,5), baska yok.
        [Test]
        public void CoinPath_Tutorial_3Lead_3Ramp_9Deck()
        {
            ChunkMeta c = new ChunkMeta("T", 57f, new[] { Wagon(1, 6f, 30f) }, 0, 1, 2, null, "T", CoinRecipe.Deck);
            List<CoinSpot> coins = CoinPath.Build(c, 0, 12f, 1);
            int lead = 0, ramp = 0, deck = 0;
            foreach (CoinSpot s in coins)
            {
                Assert.AreEqual(1, s.Lane);
                float h = GroundField.HeightAt(c.Decks, 0f, s.Z);
                Assert.AreEqual(h + ChunkDecor.CoinY, s.Y, 1e-4f, "z " + s.Z);
                if (s.Z < 6f) lead++;
                else if (s.Z < 12f) { ramp++; Assert.Greater(s.Y, ChunkDecor.CoinY); Assert.Less(s.Y, Top + ChunkDecor.CoinY); }
                else if (s.Z <= 30f) { deck++; Assert.AreEqual(Top + ChunkDecor.CoinY, s.Y, 1e-4f); }
                else Assert.Fail("guverte sonrasi coin z " + s.Z);
            }
            Assert.AreEqual(3, lead, "rampa onu");
            Assert.AreEqual(3, ramp, "rampa");
            Assert.AreEqual(9, deck, "guverte");
        }

        // Trail tarifinde yol guverteden gecerse coinler guverte yuksekliginde; yerdeki coin vagon govdesine girmez.
        [Test]
        public void CoinPath_Trail_FollowsDeck_NoCoinInsideWagon()
        {
            ChunkMeta c = new ChunkMeta("T", 57f, new[] { Wagon(1, 5f, 22f) }, 0, 1, 2, null, "T", CoinRecipe.Trail);
            for (int lane = 0; lane < 3; lane++)
            {
                foreach (CoinSpot s in CoinPath.Build(c, lane, 12f, 3))
                {
                    if (s.Lane != 1 || s.Z < 5f - CoinPath.CoinRadius || s.Z > 22f + CoinPath.CoinRadius) continue;
                    float h = GroundField.HeightAt(c.Decks, 0f, s.Z);
                    Assert.GreaterOrEqual(s.Y - CoinPath.CoinRadius, h - 1e-3f, "coin vagonun icinde: z " + s.Z);
                }
            }
            List<CoinSpot> mid = CoinPath.Build(c, 1, 12f, 3);
            Assert.IsTrue(mid.Exists(s => s.Lane == 1 && s.Z > 12f && s.Z < 22f && Math.Abs(s.Y - (Top + ChunkDecor.CoinY)) < 1e-4f),
                "orta seritten giren yolun coinleri guvertede");
        }

        // ---- carpisma ----

        [Test]
        public void Strike_TopEntry_Stumble_SideEntryWagon_Stumble()
        {
            StrikeInput s = new StrikeInput();
            s.PrevZ = 9f; s.PlayerX = 0f; s.Radius = 0.5f; s.BoxZMin = 10f; s.BoxCenterX = 0f; s.BoxHalfWidth = 1.7f;
            s.Kind = ObstacleKind.Block;
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(s), "BoxYMax 0: eski tablo (onden Crash)");
            s.BoxYMax = 2.5f;
            s.PrevY = 2.4f;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(s), "ustten giris (prevY >= yMax - 0,1)");
            s.PrevY = 2.39f;
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(s), "sinirin alti: onden Crash");
            Assert.IsTrue(StrikeClassifier.EnteredFromTop(2.4f, 2.5f));
            Assert.IsFalse(StrikeClassifier.EnteredFromTop(5f, 0f), "yMax bilinmiyor");

            StrikeInput side = new StrikeInput();
            side.PrevZ = 15f; side.PlayerX = 2f; side.Radius = 0.5f; side.BoxZMin = 10f; side.BoxCenterX = 0f; side.BoxHalfWidth = 1.7f;
            side.Kind = ObstacleKind.Wagon; side.Flags = ObstacleFlags.RampFront; side.BoxYMax = 2.5f; side.PrevY = 0f;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(side), "yerden vagon yan yuzune giris");
            side.ShieldActive = true;
            Assert.AreEqual(StrikeResult.Absorbed, StrikeClassifier.Classify(side));
        }

        // ---- yardimcilar ----

        private static Phrase FindPhrase(string id)
        {
            foreach (Phrase p in PatternLibrary.All) if (p.Id == id) return p;
            Assert.Fail("kalip yok: " + id);
            return null;
        }

        private static ChunkMeta FromPhrase(Phrase p, float length)
        {
            List<ChunkObstacle> obs = new List<ChunkObstacle>();
            foreach (PhraseItem it in p.Items)
                obs.Add(new ChunkObstacle(it.Lane, it.Z, it.Z + it.Depth, it.Kind, it.ToLane, it.FinalKind, 0f, it.Flags));
            return new ChunkMeta(p.ChunkId, length, obs, p.Tier, 1, p.MinZone, null, p.Id, p.Coins);
        }
    }
}
