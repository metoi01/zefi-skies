using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Dunya cesitliligi veri modeli ve gecilebilirlik kurallari (yeni engel turleri). Her test, kural kaldirilinca ya da
    /// sabit degisince kirmizi olacak bir karsi ornek icerir (aciklama: "Kirilma").
    /// </summary>
    public class WorldVarietyRulesTests
    {
        private const float Len = 19f;

        private static ChunkMeta Chunk(float length, params ChunkObstacle[] obstacles)
        {
            return new ChunkMeta("T", length, obstacles, 0);
        }

        private static ChunkObstacle Ob(int lane, float z0, float z1, ObstacleKind kind)
        {
            return new ChunkObstacle(lane, z0, z1, kind);
        }

        private static ChunkObstacle Low(int lane, float z) { return Ob(lane, z, z + ChunkLibrary.LowDepth, ObstacleKind.Low); }

        private static ChunkObstacle Gap(int lane, float z, float g)
        {
            return new ChunkObstacle(lane, z, z + g, ObstacleKind.Gap, lane, ObstacleKind.Gap, 0f, ObstacleFlags.NoEnter);
        }

        private static ChunkObstacle Spring(int lane, float z)
        {
            return new ChunkObstacle(lane, z, z + PassabilityTuning.SpringPadDepth, ObstacleKind.SpringPad, lane, ObstacleKind.SpringPad, 0f, ObstacleFlags.AirLaunch);
        }

        private static ChunkObstacle LowRow(List<ChunkObstacle> list, float z)
        {
            for (int lane = 0; lane < 3; lane++) list.Add(Low(lane, z));
            return list[0];
        }

        // ---- veri modeli ----

        // Kirilma: enum degerleri kayarsa (serilestirme) ya da eski kurucu yeni alanlari dogru doldurmazsa.
        [Test]
        public void DataModel_EnumValuesAndDefaults()
        {
            Assert.AreEqual(0, (int)ObstacleKind.Block);
            Assert.AreEqual(2, (int)ObstacleKind.High);
            Assert.AreEqual(3, (int)ObstacleKind.Gap);
            Assert.AreEqual(4, (int)ObstacleKind.SpringPad);
            Assert.AreEqual(5, (int)ObstacleKind.Ramp);
            Assert.AreEqual(6, (int)ObstacleKind.MovingBlock);
            Assert.AreEqual(7, (int)ObstacleKind.SwingBar);
            Assert.AreEqual(8, (int)ObstacleKind.Tunnel);
            Assert.AreEqual(9, (int)ObstacleKind.BoostPad);
            Assert.AreEqual(10, (int)ObstacleKind.Drop);
            Assert.AreEqual(1, ObstacleFlags.NoEnter);
            Assert.AreEqual(2, ObstacleFlags.AirLaunch);
            Assert.AreEqual(4, ObstacleFlags.Telegraphed);

            ChunkObstacle o = new ChunkObstacle(2, 5f, 6f, ObstacleKind.Low);
            Assert.AreEqual(2, o.ToLane);
            Assert.AreEqual(ObstacleKind.Low, o.FinalKind);
            Assert.AreEqual(0f, o.TriggerDistance);
            Assert.AreEqual(0, o.Flags);

            ChunkMeta legacy = new ChunkMeta("L", 19f, new[] { o }, 1);
            Assert.AreEqual(0, legacy.Biome);
            Assert.AreEqual(1, legacy.MinZone);
            Assert.AreEqual("L", legacy.PatternId);
            Assert.AreEqual(0, legacy.AirWindows.Count);

            ChunkMeta full = new ChunkMeta("F", 57f, new ChunkObstacle[0], 2, 3, 4, new[] { new AirWindow(5f, 40f) }, "P");
            Assert.AreEqual(57f, full.Length);
            Assert.AreEqual(3, full.Biome);
            Assert.AreEqual(4, full.MinZone);
            Assert.AreEqual("P", full.PatternId);
            Assert.AreEqual(40f, full.AirWindows[0].ZEnd);
        }

        // Tasarim sabitleri ve turetilmis degerler.
        // Kirilma: bir sabit tasarim degerinden saparsa (v_lo, v_hi, T_air, firlatma sureleri, d_trig).
        [Test]
        public void Tuning_MatchesDesignDoc()
        {
            Assert.AreEqual(9.81f, PassabilityTuning.Gravity);
            Assert.AreEqual(5.4f, PassabilityTuning.JumpV0); // 6 -> 5,4: daha kisa ziplama (tepe 1,49 m)
            Assert.AreEqual(0.45f, PassabilityTuning.ReactSeconds);
            Assert.AreEqual(0.65f, PassabilityTuning.StumbleSpeedFactor);
            Assert.AreEqual(1.3f, PassabilityTuning.BoostFactor);
            Assert.AreEqual(5f, PassabilityTuning.GapMaxMeters);
            Assert.AreEqual(0.2f, PassabilityTuning.JumpChainPad);
            Assert.AreEqual(3f, PassabilityTuning.AirWindowPad);
            Assert.AreEqual(0.5f, PassabilityTuning.GlideSecondsPad);
            Assert.AreEqual(7.8f, PassabilityTuning.VLo, 1e-4f);
            Assert.AreEqual(35.1f, PassabilityTuning.VHi, 1e-4f); // MaxRunSpeed 24 -> 27: 27 x 1,3
            Assert.AreEqual(2f * PassabilityTuning.JumpV0 / PassabilityTuning.Gravity, PassabilityTuning.JumpAirTime, 1e-6f);
            Assert.AreEqual(1.101f, PassabilityTuning.JumpAirTime, 1e-3f);
            Assert.AreEqual(1.81f, PassabilityTuning.AirTime(PassabilityTuning.SpringV0), 5e-3f);
            Assert.AreEqual(1.56f, PassabilityTuning.AirTime(PassabilityTuning.RampV0), 5e-3f);
            Assert.AreEqual(21.2f, PassabilityRules.RequiredTriggerDistance(24f), 1e-3f);
            Assert.AreEqual(5f, PassabilityTuning.PhraseWindowStart);
            Assert.AreEqual(14f, PassabilityTuning.PhraseWindowEnd);
        }

        // v_lo'da en uzun gecilebilir Gap v_lo T_air - 1 - 0,3 v_lo (JumpV0 5,4 ile ~5,25 m; 6 ile 6,2 idi);
        // GapMaxMeters (5) v_lo'da ziplanir. Kirilma (MUTASYON): GapMaxMeters 5 -> 9 ya da JumpV0 5,4 -> 5,0 ile kirmizi.
        [Test]
        public void Gap_VLo_MaxGapJumpable_AndLimitFromJumpV0()
        {
            Assert.IsTrue(PassabilityRules.IsGapJumpable(PassabilityTuning.GapMaxMeters, PassabilityTuning.VLo),
                "GapMaxMeters v_lo'da ziplanamiyor");
            Assert.IsTrue(PassabilityRules.IsGapJumpable(PassabilityTuning.GapMinMeters, PassabilityTuning.VLo));
            float limit = PassabilityTuning.VLo * PassabilityTuning.JumpAirTime - PassabilityTuning.GapTakeoffMeters
                          - PassabilityTuning.GapReactSeconds * PassabilityTuning.VLo;
            Assert.AreEqual(5.25f, limit, 0.01f);
            Assert.IsTrue(PassabilityRules.IsGapJumpable(limit - 0.01f, PassabilityTuning.VLo));
            Assert.IsFalse(PassabilityRules.IsGapJumpable(limit + 0.01f, PassabilityTuning.VLo));
            Assert.IsTrue(PassabilityRules.IsGapJumpable(PassabilityTuning.GapMaxMeters, PassabilityTuning.VHi));

            // Kural ozeti: 3 seritte 7 m Gap v_lo'da gecilemez; GapMaxMeters'lik Gap gecilir.
            ChunkMeta wide = Chunk(Len, Gap(0, 6f, 7f), Gap(1, 6f, 7f), Gap(2, 6f, 7f));
            Assert.IsFalse(PassabilityRules.HasPassablePath(wide, PassabilityTuning.VLo));
            float g = PassabilityTuning.GapMaxMeters;
            ChunkMeta ok = Chunk(Len, Gap(0, 6f, g), Gap(1, 6f, g), Gap(2, 6f, g));
            Assert.IsTrue(PassabilityRules.HasPassablePath(ok, PassabilityTuning.VLo));
        }

        // Kutuphanedeki her Gap (tum varyantlar) GapMaxMeters icinde ve v_lo'da ziplanir.
        // Kirilma (MUTASYON): GapMaxMeters 5 -> 9 ile B2_Gap5 9 m olur ve bu test kirmizi olur.
        [Test]
        public void Gap_VLo_EveryLibraryGapJumpable()
        {
            int gaps = 0;
            foreach (Phrase p in PatternLibrary.All)
            {
                foreach (Phrase v in PatternLibrary.Variants(p))
                {
                    foreach (PhraseItem it in v.Items)
                    {
                        if (it.Kind != ObstacleKind.Gap) continue;
                        gaps++;
                        Assert.GreaterOrEqual(it.Depth, PassabilityTuning.GapMinMeters, v.Id);
                        Assert.IsTrue(PassabilityRules.IsGapJumpable(it.Depth, PassabilityTuning.VLo),
                            v.Id + ": " + it.Depth + " m Gap v_lo'da ziplanamiyor");
                    }
                }
            }
            Assert.Greater(gaps, 0);
        }

        // Gap seridine yanal giris yok: serit 1'e ancak Gap boyunca girilebilecek kurulumda gecilemez;
        // ayni kurulum Gap'siz gecilir.
        // Kirilma: noEnter maskesi CanEnter'da yok sayilirsa ilk assert true doner.
        [Test]
        public void Gap_NoEnter_LateralEntryForbidden()
        {
            ChunkMeta prev = Chunk(Len, Ob(1, 15f, 17f, ObstacleKind.Block), Ob(2, 15f, 17f, ObstacleKind.Block));
            Assert.AreEqual(1, prev.ExitSafeMask);
            ChunkObstacle[] common =
            {
                Ob(1, 0f, 3f, ObstacleKind.Block),
                Ob(0, 9f, 10.6f, ObstacleKind.Block),
                Ob(2, 0f, 19f, ObstacleKind.Block)
            };
            List<ChunkObstacle> withGap = new List<ChunkObstacle>(common);
            withGap.Add(Gap(1, 4f, PassabilityTuning.GapMaxMeters));
            Assert.IsFalse(PassabilityRules.IsPairPassable(prev, Chunk(Len, withGap.ToArray()), 10f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(prev, Chunk(Len, common), 10f));
        }

        // Tunnel girisi onunde [z - v 0,8, z] ayni seritte ziplama varsa tunel kapali.
        // Kirilma: on-kural kaldirilirsa v = 10'da da true doner.
        [Test]
        public void Tunnel_LeadRule_AndDuckThrough()
        {
            ChunkObstacle tunnel = new ChunkObstacle(1, 8f, 14f, ObstacleKind.Tunnel, 1, ObstacleKind.Tunnel, 0f, ObstacleFlags.NoEnter);
            ChunkObstacle[] walls = { Ob(0, 8f, 14f, ObstacleKind.Block), Ob(2, 8f, 14f, ObstacleKind.Block) };
            List<ChunkObstacle> list = new List<ChunkObstacle>(walls);
            list.Add(tunnel);
            ChunkMeta duck = Chunk(Len, list.ToArray());
            Assert.IsTrue(PassabilityRules.HasPassablePath(duck, 10f), "tunel egilerek gecilir");

            list.Add(Low(1, 1f));
            ChunkMeta lowAhead = Chunk(Len, list.ToArray());
            Assert.IsFalse(PassabilityRules.HasPassablePath(lowAhead, 10f), "giris onunde v 0,8 icinde Low");
            Assert.IsTrue(PassabilityRules.HasPassablePath(lowAhead, 2f), "dusuk hizda on-kural araligi kisa");
        }

        // Ziplama zinciri: arasi >= v (T_air + 0,2) ya da tek ziplamaya sigar (zEnd2 - zStart1 <= v_lo T_air - 1).
        // Kirilma: zincir kurali kaldirilirsa v = 10'da true; tek-ziplama istisnasi kaldirilirsa son assert false.
        [Test]
        public void JumpChain_SpacingOrSingleJump()
        {
            List<ChunkObstacle> far = new List<ChunkObstacle>();
            LowRow(far, 5f);
            LowRow(far, 13f);
            ChunkMeta twoRows = Chunk(Len, far.ToArray());
            Assert.IsTrue(PassabilityRules.HasPassablePath(twoRows, 5f));
            Assert.IsFalse(PassabilityRules.HasPassablePath(twoRows, 10f));

            // Ikinci sira tek ziplama menzilinin hemen icinde (v_lo T_air - 1 = 7,59 m; v0 6 ile 8,54 idi, sabit 12 m disarida kalirdi).
            float single = PassabilityTuning.VLo * PassabilityTuning.JumpAirTime - PassabilityTuning.SingleJumpPadMeters;
            List<ChunkObstacle> near = new List<ChunkObstacle>();
            LowRow(near, 5f);
            LowRow(near, 5f + single - ChunkLibrary.LowDepth - 0.05f);
            Assert.IsTrue(PassabilityRules.HasPassablePath(Chunk(Len, near.ToArray()), 10f), "tek ziplamaya sigar");
        }

        // Zincir parca sinirini gorur: onceki parcanin sonundaki Low sirasi + bu parcanin basindaki Low sirasi.
        // IsPassableAfter iki parca gerideki Low'u da gorur.
        // Kirilma: gecmis parcalarin eylemleri hesaba katilmazsa ilk iki false assert'ten biri true olur.
        [Test]
        public void JumpChain_AcrossChunkBoundary_AndHistory()
        {
            List<ChunkObstacle> a = new List<ChunkObstacle>();
            LowRow(a, 13.2f);
            ChunkMeta lowEnd = Chunk(Len, a.ToArray());
            Assert.AreEqual(7, lowEnd.ExitSafeMask);
            List<ChunkObstacle> b = new List<ChunkObstacle>();
            LowRow(b, 5f);
            ChunkMeta lowStart = Chunk(Len, b.ToArray());
            ChunkMeta empty = ChunkMeta.CreateEmpty(Len);

            Assert.IsFalse(PassabilityRules.IsPairPassable(lowEnd, lowStart, 24f));
            Assert.IsFalse(PassabilityRules.IsPassableAfter(new[] { lowEnd, empty }, lowStart, 24f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(empty, lowStart, 24f));
            Assert.IsTrue(PassabilityRules.IsPassableAfter(new[] { empty, empty }, lowStart, 24f));
            Assert.IsTrue(PassabilityRules.IsPassableAfter(new[] { lowEnd, empty, empty }, lowStart, 24f), "zincir menzili disinda");
        }

        // Zincir seritten bagimsiz: serit 1'de Low ziplayan oyuncu havada serit 0'a gecse de havadadir; 24 m/sn'de
        // yeniden ziplayamaz; ikinci Low (hangi seritte olursa olsun) Block sayilir. Bagimsiz oyuncu benzetimi bu acigi
        // composer ciktisinda buldu (C10_Corridor -> B1_LowRow, 24 m/sn). Bu ornek kuralin kendisini sinar.
        // Kirilma: zincir yalniz ayni seritte uygulanirsa ilk assert true doner.
        [Test]
        public void JumpChain_IsLaneIndependent()
        {
            // prev: cikista yalniz serit 1 guvenli; serit 1'de Low (z 13). next: serit 0'da Low, 1 ve 2'de Block (z 8).
            ChunkMeta prev = Chunk(Len, Low(1, 13f), Ob(0, 15f, 17f, ObstacleKind.Block), Ob(2, 15f, 17f, ObstacleKind.Block));
            ChunkMeta prevNoLow = Chunk(Len, Ob(0, 15f, 17f, ObstacleKind.Block), Ob(2, 15f, 17f, ObstacleKind.Block));
            Assert.AreEqual(2, prev.ExitSafeMask);
            ChunkMeta next = Chunk(Len, Low(0, 8f), Ob(1, 8f, 9.6f, ObstacleKind.Block), Ob(2, 8f, 9.6f, ObstacleKind.Block));
            Assert.IsFalse(PassabilityRules.IsPairPassable(prev, next, 24f));
            Assert.IsTrue(PassabilityRules.IsPairPassable(prevNoLow, next, 24f));
        }

        // MovingBlock iki seridi de kapatir; TriggerDistance < v (React + Switch) + 2 ise parca gecersiz.
        [Test]
        public void MovingBlock_BothLanes_AndTriggerDistance()
        {
            float trig = PassabilityRules.RequiredTriggerDistance(10f);
            ChunkObstacle mover = new ChunkObstacle(0, 8f, 9.6f, ObstacleKind.MovingBlock, 1, ObstacleKind.MovingBlock, trig, 0);
            Assert.IsTrue(PassabilityRules.HasPassablePath(Chunk(Len, mover), 10f));
            Assert.IsFalse(PassabilityRules.HasPassablePath(Chunk(Len, mover, Ob(2, 8f, 9.6f, ObstacleKind.Block)), 10f), "hedef serit de Block");

            ChunkObstacle shortTrig = new ChunkObstacle(0, 8f, 9.6f, ObstacleKind.MovingBlock, 1, ObstacleKind.MovingBlock, trig - 0.5f, 0);
            Assert.IsFalse(PassabilityRules.HasPassablePath(Chunk(Len, shortTrig), 10f), "tetik kisa");
        }

        // SwingBar FinalKind'a gore ziplama/egilme sayilir; Low+High kurali gecerli; gecersiz FinalKind reddedilir.
        [Test]
        public void SwingBar_FinalKindRules()
        {
            float trig = PassabilityRules.RequiredTriggerDistance(10f);
            List<ChunkObstacle> mixed = new List<ChunkObstacle>();
            for (int lane = 0; lane < 3; lane++)
            {
                mixed.Add(new ChunkObstacle(lane, 8f, 8.7f, ObstacleKind.SwingBar, lane, ObstacleKind.Low, trig, 0));
                mixed.Add(new ChunkObstacle(lane, 9f, 9.6f, ObstacleKind.SwingBar, lane, ObstacleKind.High, trig, 0));
            }
            Assert.IsFalse(PassabilityRules.HasPassablePath(Chunk(Len, mixed.ToArray()), 10f));

            ChunkObstacle single = new ChunkObstacle(1, 8f, 8.7f, ObstacleKind.SwingBar, 1, ObstacleKind.Low, trig, 0);
            Assert.IsTrue(PassabilityRules.HasPassablePath(Chunk(Len, single), 10f));
            ChunkObstacle bad = new ChunkObstacle(1, 8f, 8.7f, ObstacleKind.SwingBar, 1, ObstacleKind.Block, trig, 0);
            Assert.IsFalse(PassabilityRules.HasPassablePath(Chunk(Len, bad), 10f));
        }

        // Hava penceresi: icinde herhangi engel ya da parca disina tasma = gecersiz.
        // Kirilma (MUTASYON): hava penceresi kontrolu kapatilinca ilk iki assert true doner.
        [Test]
        public void AirWindow_ObstacleInsideOrOverflow_Invalid()
        {
            ChunkMeta inside = Chunk(57f, Spring(1, 5f), Ob(0, 20f, 21.6f, ObstacleKind.Block));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, inside, 10f), "pencere icinde Block");
            ChunkMeta overflow = Chunk(Len, Spring(1, 5f));
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, overflow, 10f), "pencere parca disina tasiyor");
            ChunkMeta clear = Chunk(57f, Spring(1, 5f), Ob(0, 40f, 41.6f, ObstacleKind.Block));
            Assert.IsTrue(PassabilityRules.IsPairPassable(null, clear, 10f));
            Assert.IsTrue(PassabilityRules.HasAirWindowViolation(inside, 10f));
            Assert.IsFalse(PassabilityRules.HasAirWindowViolation(clear, 10f));

            // Kayitli pencere de kontrol edilir.
            ChunkMeta stored = new ChunkMeta("S", 38f, new[] { Ob(0, 20f, 21.6f, ObstacleKind.Block) }, 0, 0, 1,
                new[] { new AirWindow(10f, 30f) }, "S");
            Assert.IsFalse(PassabilityRules.IsPairPassable(null, stored, 10f));
        }

        // Pencere uzunluklari: tasarim (Ramp 24 m/sn'de ~40,4 m; Spring v 1,81 + 3) + suzulme payi v x 0,5 (tasarim ayari);
        // BoostPad 1,3 v 1,5 (v > 20 ise v 1,5), suzulme payi yok (firlatma degil).
        // Kirilma (MUTASYON): GlideSecondsPad pencereden cikarilinca ilk iki uzunluk assert'i kirmizi.
        [Test]
        public void AirWindow_Lengths_MatchDoc_PlusGlidePad()
        {
            AirWindow w;
            ChunkObstacle ramp = new ChunkObstacle(1, 0f, 4f, ObstacleKind.Ramp, 1, ObstacleKind.Ramp, 0f, ObstacleFlags.AirLaunch);
            Assert.IsTrue(PassabilityRules.TryGetClearWindow(ramp, 24f, out w));
            Assert.AreEqual(40.4f + 24f * 0.5f, w.ZEnd - w.ZStart, 0.2f);
            Assert.IsTrue(PassabilityRules.TryGetClearWindow(Spring(0, 0f), 10f, out w));
            Assert.AreEqual(10f * (1.81f + 0.5f) + 3f, w.ZEnd - w.ZStart, 0.1f);
            ChunkObstacle boost = new ChunkObstacle(1, 0f, 2f, ObstacleKind.BoostPad);
            Assert.IsTrue(PassabilityRules.TryGetClearWindow(boost, 12f, out w));
            Assert.AreEqual(1.3f * 12f * 1.5f, w.ZEnd, 1e-3f);
            Assert.IsTrue(PassabilityRules.TryGetClearWindow(boost, 24f, out w));
            Assert.AreEqual(24f * 1.5f, w.ZEnd, 1e-3f);
            Assert.IsFalse(PassabilityRules.TryGetClearWindow(Low(0, 0f), 10f, out w));
        }

        // Eski kurallar degismedi: Low+High ayni parcada (eski isaretleme), Block.
        [Test]
        public void LegacyRules_Unchanged_ForOldKinds()
        {
            foreach (ChunkMeta c in ChunkLibrary.All)
            {
                foreach (float v in new[] { 10f, 17f, 24f })
                {
                    Assert.IsTrue(PassabilityRules.HasPassablePath(c, v), c.Id + " @" + v);
                    Assert.IsTrue(PassabilityRules.IsPairPassable(ChunkLibrary.Entry, c, v), c.Id + " @" + v);
                }
            }
        }
    }
}
