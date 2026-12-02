using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Bolum 3 ilerleme tablosu ve bonus siklik tablosu (bolum 7 hediye/tehlike dahil), birebir.
    /// Kirilma: bolge/biyom eslemesi, acilis bolgeleri, araliklar ya da tavanlar degisirse ilgili test kirmizi olur.
    /// </summary>
    public class ZoneRulesTests
    {
        [Test]
        public void Zone_Is600m_BiomeCycles_LoopFrom6()
        {
            Assert.AreEqual(600f, ZoneRules.ZoneMeters);
            Assert.AreEqual(1, ZoneRules.ZoneAt(0f));
            Assert.AreEqual(1, ZoneRules.ZoneAt(599.9f));
            Assert.AreEqual(2, ZoneRules.ZoneAt(600f));
            Assert.AreEqual(5, ZoneRules.ZoneAt(2999f));
            Assert.AreEqual(6, ZoneRules.ZoneAt(3000f));
            Assert.AreEqual(1, ZoneRules.ZoneAt(-5f));

            int[] expectedBiome = { 0, 1, 2, 3, 4, 0, 1, 2, 3, 4, 0 };
            for (int zone = 1; zone <= 11; zone++)
                Assert.AreEqual(expectedBiome[zone - 1], ZoneRules.BiomeOfZone(zone), "bolge " + zone);

            Assert.AreEqual(6, ZoneRules.LoopStartZone);
            Assert.IsFalse(ZoneRules.IsLoop(5));
            Assert.IsTrue(ZoneRules.IsLoop(6));
            Assert.AreEqual(0, ZoneRules.LoopOf(5));
            Assert.AreEqual(1, ZoneRules.LoopOf(6));
            Assert.AreEqual(2, ZoneRules.LoopOf(11));
        }

        // Tablo "Yeni engel" sutunu: B1 Block/Low/High (tier <= 1) + Drop (2026-11-30: ucaktan dusen engel oyunun
        // basindan), B2 Gap+SpringPad, B3 Ramp+MovingBlock, B4 SwingBar+Tunnel, B5 BoostPad (+Slalom kalibi).
        // Kirilma (MUTASYON): DropMinZone 3'e geri alinirsa Drop assert'i kirmizi.
        [Test]
        public void UnlockZones_MatchTable()
        {
            Assert.AreEqual(1, ZoneRules.UnlockZone(ObstacleKind.Block));
            Assert.AreEqual(1, ZoneRules.UnlockZone(ObstacleKind.Low));
            Assert.AreEqual(1, ZoneRules.UnlockZone(ObstacleKind.High));
            Assert.AreEqual(2, ZoneRules.UnlockZone(ObstacleKind.Gap));
            Assert.AreEqual(2, ZoneRules.UnlockZone(ObstacleKind.SpringPad));
            Assert.AreEqual(3, ZoneRules.UnlockZone(ObstacleKind.Ramp));
            Assert.AreEqual(3, ZoneRules.UnlockZone(ObstacleKind.MovingBlock));
            Assert.AreEqual(1, ZoneRules.UnlockZone(ObstacleKind.Drop));
            Assert.AreEqual(1, ZoneRules.DropMinZone);
            Assert.AreEqual(4, ZoneRules.UnlockZone(ObstacleKind.SwingBar));
            Assert.AreEqual(4, ZoneRules.UnlockZone(ObstacleKind.Tunnel));
            Assert.AreEqual(5, ZoneRules.UnlockZone(ObstacleKind.BoostPad));
            Assert.AreEqual(2, ZoneRules.UnlockZone(ObstacleKind.Wagon), "vagon bolge 2 (Nane)");
            Assert.AreEqual(6, ZoneRules.WagonTutorialMinChunk);

            Assert.AreEqual(1, ZoneRules.MaxTier(1));
            Assert.AreEqual(2, ZoneRules.MaxTier(2));
            Assert.AreEqual(2, ZoneRules.MaxTier(7));
        }

        // Dongu: tier 2 orani +%10/dongu, en cok %55.
        [Test]
        public void Tier2Share_PlusTenPercentPerLoop_CappedAt55()
        {
            Assert.AreEqual(0.2, ZoneRules.Tier2Share(0.2, 3), 1e-9);
            Assert.AreEqual(0.3, ZoneRules.Tier2Share(0.2, 6), 1e-9);
            Assert.AreEqual(0.4, ZoneRules.Tier2Share(0.2, 11), 1e-9);
            Assert.AreEqual(0.55, ZoneRules.Tier2Share(0.2, 31), 1e-9);
            Assert.AreEqual(0.6, ZoneRules.Tier2Share(0.6, 31), 1e-9); // taban zaten ustundeyse dokunulmaz
        }

        // Bonus tablosu: Coin Rain B2+ / 8 parca; Rainbow B3+ / 12 parca, bolge basina <= 2; Fever B4+ / 15 parca;
        // dongude aralik -1 parca/dongu (en az 6); ilk 300 m yok.
        [Test]
        public void BonusTable_ZonesGapsAndLoopReduction()
        {
            Assert.AreEqual(2, ZoneRules.BonusMinZone(BonusKind.CoinRain));
            Assert.AreEqual(3, ZoneRules.BonusMinZone(BonusKind.RainbowBridge));
            Assert.AreEqual(4, ZoneRules.BonusMinZone(BonusKind.FeverGate));

            Assert.AreEqual(8, ZoneRules.BonusMinGapChunks(BonusKind.CoinRain, 2));
            Assert.AreEqual(12, ZoneRules.BonusMinGapChunks(BonusKind.RainbowBridge, 3));
            Assert.AreEqual(15, ZoneRules.BonusMinGapChunks(BonusKind.FeverGate, 5));
            Assert.AreEqual(7, ZoneRules.BonusMinGapChunks(BonusKind.CoinRain, 6));
            Assert.AreEqual(11, ZoneRules.BonusMinGapChunks(BonusKind.RainbowBridge, 6));
            Assert.AreEqual(14, ZoneRules.BonusMinGapChunks(BonusKind.FeverGate, 6));
            Assert.AreEqual(6, ZoneRules.BonusMinGapChunks(BonusKind.CoinRain, 11));
            Assert.AreEqual(6, ZoneRules.BonusMinGapChunks(BonusKind.CoinRain, 100));
            Assert.AreEqual(6, ZoneRules.BonusMinGapChunks(BonusKind.FeverGate, 100));
            Assert.AreEqual(2, ZoneRules.RainbowMaxPerZone);
            Assert.AreEqual(1, ZoneRules.CoinRainMinPerZone);
            Assert.AreEqual(38f, ZoneRules.RainbowBridgeLength);

            Assert.IsFalse(ZoneRules.BonusAllowed(BonusKind.CoinRain, 2, 299.9f));
            Assert.IsTrue(ZoneRules.BonusAllowed(BonusKind.CoinRain, 2, 300f));
            Assert.IsFalse(ZoneRules.BonusAllowed(BonusKind.CoinRain, 1, 500f));
            Assert.IsFalse(ZoneRules.BonusAllowed(BonusKind.RainbowBridge, 2, 1000f));
            Assert.IsFalse(ZoneRules.BonusAllowed(BonusKind.FeverGate, 3, 1500f));
            Assert.IsTrue(ZoneRules.BonusAllowed(BonusKind.FeverGate, 4, 1900f));
        }

        // Coin Rain uzunlugu ceil(v x 4 / 19) parca.
        [Test]
        // Not (tasarim ayari): sure 4 sn yerine 2,5 sn -> ceil(v x 2,5 / 19) parca (24 m/sn'de 4).
        public void CoinRainLength_CeilV25Over19()
        {
            Assert.AreEqual(2.5f, ZoneRules.CoinRainSeconds);
            Assert.AreEqual(2, ZoneRules.CoinRainChunks(12f));
            Assert.AreEqual(3, ZoneRules.CoinRainChunks(19f));
            Assert.AreEqual(4, ZoneRules.CoinRainChunks(24f));
            Assert.AreEqual(2, ZoneRules.CoinRainChunks(7.8f));
            Assert.AreEqual(1, ZoneRules.CoinRainMaxPerZone);
            Assert.AreEqual(100f, ZoneRules.BonusBudgetMeters);
            Assert.AreEqual(140f, ZoneRules.SetPieceBudgetMeters, 1e-3f);

            // Bonus bolge kapisini asmaz: 24 m/sn'de Coin Rain (oncu + 4 + arka) = 6 x 19 = 114 m.
            Assert.IsTrue(ZoneRules.BonusFitsInZone(BonusKind.CoinRain, 600f + 486f, 24f));
            Assert.IsFalse(ZoneRules.BonusFitsInZone(BonusKind.CoinRain, 600f + 487f, 24f));
            Assert.IsTrue(ZoneRules.BonusFitsInZone(BonusKind.RainbowBridge, 1200f - 38f, 24f));
            Assert.IsFalse(ZoneRules.BonusFitsInZone(BonusKind.RainbowBridge, 1200f - 37f, 24f));
        }

        // Gem %4/parca, acima 25, 5 coin; hediye B1+ (2026-11-30), en cok 8 parcada bir, acima 14;
        // tehlike (Drop) B1+ (2026-11-30), ilk 250 m yok, bolge 1'de en cok 4, bolge 2+'da 3 parcada bir, bolge basindaki ilk 2 parcada yok.
        [Test]
        public void CollectibleAndHazardCadence_MatchTable()
        {
            Assert.AreEqual(2, ZoneRules.GemMinZone);
            Assert.AreEqual(0.04, ZoneRules.GemChancePerChunk, 1e-12);
            Assert.AreEqual(25, ZoneRules.GemPityChunks);
            Assert.AreEqual(5, ZoneRules.GemCoinValue);
            Assert.AreEqual(1, ZoneRules.GiftMinZone);
            Assert.AreEqual(8, ZoneRules.GiftMinGapChunks);
            Assert.AreEqual(14, ZoneRules.GiftPityChunks);

            Assert.AreEqual(250f, ZoneRules.NoDropBeforeMeters);
            Assert.IsFalse(ZoneRules.DropAllowed(1, 12, 100, 249.9f), "ilk 250 m Drop yok");
            Assert.IsTrue(ZoneRules.DropAllowed(1, 13, 100, 250f), "bolge 1'de 250 m'den sonra Drop");
            Assert.IsFalse(ZoneRules.DropAllowed(1, 20, 3, 400f), "bolge 1'de aralik 4");
            Assert.IsTrue(ZoneRules.DropAllowed(1, 20, 4, 400f));
            Assert.IsTrue(ZoneRules.DropAllowed(2, 10, 100, 800f), "bolge 2'de Drop");
            Assert.IsTrue(ZoneRules.DropAllowed(5, 2, 100, 40f), "250 m kurali yalniz bolge 1'in (zorlanan bolge kosusu)");
            Assert.IsFalse(ZoneRules.DropAllowed(3, 0, 100, 1200f));
            Assert.IsFalse(ZoneRules.DropAllowed(3, 1, 100, 1219f));
            Assert.IsTrue(ZoneRules.DropAllowed(3, 2, 3, 1238f));
            Assert.IsFalse(ZoneRules.DropAllowed(3, 2, 2, 1238f));
            Assert.AreEqual(4, ZoneRules.DropMinGap(1));
            Assert.AreEqual(3, ZoneRules.DropMinGap(2));
            Assert.AreEqual(3, ZoneRules.DropMinGap(3));
            // Dongu bolge 6 (Sabah biyomu) bolge 2+ sayilir: aralik 3.
            Assert.AreEqual(3, ZoneRules.DropMinGap(6));
            // Not: dongude Drop araligi degismez (tasarimdaki -1 uygulanmaz); karar acik.
            // Kirilma (MUTASYON): dongude -1 uygulanirsa bu assert'ler kirmizi.
            Assert.AreEqual(3, ZoneRules.DropMinGap(8));
            Assert.AreEqual(3, ZoneRules.DropMinGap(13));
        }

        // Olay dagiticisi 12 bolge boyunca (300 tohum, v = 20): tablo kurallarinin hicbiri ihlal edilmez.
        // Kirilma: araliklar, tek-bonus kurali, acima ya da Fever kosulu bozulursa.
        [Test]
        public void EventSchedule_300Seeds_RespectsAllRules()
        {
            const float speed = 20f;
            int rainCount = 0, rainbowCount = 0, feverCount = 0, gemCount = 0, giftCount = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                ZoneEventSchedule s = new ZoneEventSchedule(seed);
                float meters = 0f;
                int zone = 0, chunkInZone = 0;
                Dictionary<BonusKind, int> lastStartNormal = new Dictionary<BonusKind, int>();
                int normal = 0;                // bonus olmayan parca sayaci
                int sinceGem = 0, sinceGift = 0, lastGift = -100, chunk = 0;
                int rainInZone = 0, rainbowInZone = 0;
                BonusKind prevBonus = BonusKind.None;
                bool prevCalm = false;
                int rainRun = 0;
                bool fever = false;
                while (zone <= 12)
                {
                    int z = ZoneRules.ZoneAt(meters);
                    if (z != zone)
                    {
                        if (zone >= 2 && zone <= 12)
                            Assert.GreaterOrEqual(rainInZone, 1, "acima: bolgede Coin Rain yok, seed " + seed + " bolge " + zone);
                        zone = z;
                        chunkInZone = 0;
                        rainInZone = 0;
                        rainbowInZone = 0;
                    }
                    fever = (chunk / 40) % 2 == 1; // Fever surerken Fever Gate yok
                    ChunkEvents e = s.Next(zone, chunkInZone, meters, speed, fever);

                    bool start = e.Bonus != BonusKind.None && e.Bonus != prevBonus;
                    if (e.Bonus != BonusKind.None)
                    {
                        Assert.GreaterOrEqual(meters, ZoneRules.NoBonusBeforeMeters, "ilk 300 m");
                        Assert.GreaterOrEqual(zone, ZoneRules.BonusMinZone(e.Bonus));
                        Assert.IsFalse(e.Gift, "bonus parcasinda hediye");
                        Assert.IsFalse(e.Calm);
                    }
                    if (e.Bonus == BonusKind.CoinRain)
                    {
                        if (prevBonus != BonusKind.CoinRain)
                        {
                            Assert.IsTrue(prevCalm, "Coin Rain onunde tier 0 parca yok");
                            rainRun = 0;
                        }
                        rainRun++;
                        Assert.LessOrEqual(rainRun, ZoneRules.CoinRainChunks(speed));
                    }
                    if (prevBonus == BonusKind.CoinRain && e.Bonus != BonusKind.CoinRain)
                    {
                        Assert.AreEqual(ZoneRules.CoinRainChunks(speed), rainRun, "Coin Rain uzunlugu");
                        Assert.IsTrue(e.Calm, "Coin Rain arkasinda tier 0 parca yok");
                    }
                    if (prevBonus != BonusKind.None && e.Bonus != BonusKind.None && e.Bonus != prevBonus)
                        Assert.Fail("ayni anda/art arda iki farkli bonus, seed " + seed);
                    if (start)
                    {
                        Assert.GreaterOrEqual(chunkInZone, ZoneRules.ZoneStartCalmChunks);
                        int last;
                        if (lastStartNormal.TryGetValue(e.Bonus, out last))
                        {
                            // Iki baslangic arasindaki normal parca sayisi >= aralik.
                            int gap = normal - last;
                            Assert.GreaterOrEqual(gap, ZoneRules.BonusMinGapChunks(e.Bonus, zone), e.Bonus + " araligi, seed " + seed);
                        }
                        lastStartNormal[e.Bonus] = normal;
                        if (e.Bonus == BonusKind.CoinRain)
                        {
                            rainCount++;
                            rainInZone++;
                            Assert.LessOrEqual(rainInZone, ZoneRules.CoinRainMaxPerZone, "bolgede en cok 1 Coin Rain");
                        }
                        if (e.Bonus == BonusKind.RainbowBridge)
                        {
                            rainbowCount++;
                            rainbowInZone++;
                            Assert.LessOrEqual(rainbowInZone, ZoneRules.RainbowMaxPerZone);
                        }
                        if (e.Bonus == BonusKind.FeverGate)
                        {
                            feverCount++;
                            Assert.IsFalse(fever, "Fever surerken Fever Gate");
                        }
                    }

                    if (zone >= ZoneRules.GemMinZone)
                    {
                        sinceGem++;
                        if (e.Gem) { gemCount++; sinceGem = 0; }
                        Assert.Less(sinceGem, ZoneRules.GemPityChunks, "Gem acimasi");
                    }
                    else Assert.IsFalse(e.Gem);
                    if (zone >= ZoneRules.GiftMinZone && e.Bonus == BonusKind.None)
                    {
                        sinceGift++;
                        if (e.Gift)
                        {
                            if (lastGift >= 0) Assert.GreaterOrEqual(sinceGift, ZoneRules.GiftMinGapChunks);
                            giftCount++;
                            sinceGift = 0;
                            lastGift = chunk;
                        }
                        Assert.Less(sinceGift, ZoneRules.GiftPityChunks, "hediye acimasi");
                    }
                    else if (zone < ZoneRules.GiftMinZone) Assert.IsFalse(e.Gift);

                    if (e.Bonus == BonusKind.None) normal++;
                    prevBonus = e.Bonus;
                    prevCalm = e.Calm;
                    meters += e.Bonus == BonusKind.RainbowBridge ? ZoneRules.RainbowBridgeLength : PassabilityTuning.DefaultChunkLength;
                    chunkInZone++;
                    chunk++;
                }
            }
            TestContext.Out.WriteLine("[OLAY] 300 tohum x 12 bolge: CoinRain " + rainCount + ", Rainbow " + rainbowCount +
                ", Fever " + feverCount + ", Gem " + gemCount + ", hediye " + giftCount);
            Assert.Greater(rainCount, 0);
            Assert.Greater(rainbowCount, 0);
            Assert.Greater(feverCount, 0);
            Assert.Greater(gemCount, 0);
            Assert.Greater(giftCount, 0);
        }

        // Madde 5: Coin Rain uzunlugu ONCU parcadaki hizla sabitlenir. Hiz, oncu ile yagmur arasinda esigi
        // (19 k / 2,5 = 15,2 ve 22,8 m/sn) gecse de yagmur uzamaz ve bolge kapisini asmaz.
        // Kirilma (MUTASYON): uzunluk yagmurun ilk parcasindaki hizla hesaplanirsa uzunluk assert'i kirmizi.
        [Test]
        public void CoinRain_LengthFixedAtLeadSpeed_NeverCrossesGate()
        {
            float[] thresholds = { 19f * 2f / ZoneRules.CoinRainSeconds, 19f * 3f / ZoneRules.CoinRainSeconds };
            int rains = 0;
            foreach (float th in thresholds)
            {
                for (int seed = 0; seed < 300; seed++)
                {
                    ZoneEventSchedule s = new ZoneEventSchedule(seed);
                    float meters = 0f, speed = th - 0.01f;
                    int zone = 0, chunkInZone = 0, leadN = 0, leadZone = 0, run = 0;
                    BonusKind prev = BonusKind.None;
                    while (meters < 8f * ZoneRules.ZoneMeters)
                    {
                        int z = ZoneRules.ZoneAt(meters);
                        if (z != zone) { zone = z; chunkInZone = 0; }
                        ChunkEvents e = s.Next(zone, chunkInZone, meters, speed, false);
                        if (e.Bonus == BonusKind.CoinRain)
                        {
                            run++;
                            Assert.LessOrEqual(meters + PassabilityTuning.DefaultChunkLength, leadZone * ZoneRules.ZoneMeters + 1e-3f, "yagmur kapiyi asti");
                        }
                        else if (prev == BonusKind.CoinRain)
                        {
                            Assert.AreEqual(leadN, run, "yagmur uzunlugu oncu hizindan, esik " + th + " seed " + seed);
                            Assert.IsTrue(e.Calm, "arka parca");
                            rains++;
                            run = 0;
                            speed = th - 0.01f;
                        }
                        else if (e.Calm)
                        {
                            // Oncu parca: karar bu hizla verildi; hemen ardindan hiz esigin ustune cikar.
                            leadN = ZoneRules.CoinRainChunks(speed);
                            leadZone = zone;
                            speed = th + 0.01f;
                        }
                        prev = e.Bonus;
                        meters += e.Bonus == BonusKind.RainbowBridge ? ZoneRules.RainbowBridgeLength : PassabilityTuning.DefaultChunkLength;
                        chunkInZone++;
                    }
                }
            }
            Assert.Greater(rains, 100);
        }

        // 12 -> 24 m/sn rampa (210 sn), bolge 1-7, 400 tohum; metreler BOLGE KAPISINDA bolunur (tasan metre gercek
        // bolgesine yazilir). Her tohum-bolgede bonus payi <= %20 ve bonus + set-piece toplami <= %40.
        // Kirilma (MUTASYON): bonus butce kontrolu kapatilinca bonus assert'i; set-piece kapi kontrolu kaldirilinca toplam
        // assert'i kirmizi.
        [Test]
        public void BonusShare_Ramp12To24_AtMost20PercentPerZone()
        {
            const int zones = 7, seeds = 400;
            DifficultyCurve curve = new DifficultyCurve(PassabilityTuning.BaseRunSpeed, PassabilityTuning.MaxRunSpeed, 210f);
            double[] bonusSum = new double[zones + 1], setSum = new double[zones + 1];
            double[] maxBonus = new double[zones + 1], maxSet = new double[zones + 1], maxBoth = new double[zones + 1];
            for (int seed = 0; seed < seeds; seed++)
            {
                PatternComposer c = new PatternComposer(seed);
                double[] b = new double[zones + 2], sp = new double[zones + 2];
                float t = 0f;
                while (c.Meters < zones * ZoneRules.ZoneMeters)
                {
                    float m0 = c.Meters;
                    float v = curve.Speed(t);
                    ChunkMeta m = c.Next(v, curve.Difficulty01(t));
                    t += m.Length / v;
                    bool bonus = PatternComposer.IsBonus(m);
                    if (!bonus && m.Length <= PassabilityTuning.DefaultChunkLength) continue;
                    for (int z = 1; z <= zones + 1; z++)
                    {
                        float lo = System.Math.Max(m0, (z - 1) * ZoneRules.ZoneMeters);
                        float hi = System.Math.Min(m0 + m.Length, z * ZoneRules.ZoneMeters);
                        if (hi <= lo) continue;
                        if (bonus) b[z] += hi - lo; else sp[z] += hi - lo;
                    }
                }
                for (int z = 1; z <= zones; z++)
                {
                    double share = b[z] / ZoneRules.ZoneMeters, set = sp[z] / ZoneRules.ZoneMeters, both = share + set;
                    if (share > 0.20 + 1e-9) Assert.Fail("bonus payi %" + (share * 100).ToString("0.0") + " seed " + seed + " bolge " + z);
                    if (both > 0.40 + 1e-9) Assert.Fail("bonus + set-piece %" + (both * 100).ToString("0.0") + " seed " + seed + " bolge " + z);
                    bonusSum[z] += share;
                    setSum[z] += set;
                    if (share > maxBonus[z]) maxBonus[z] = share;
                    if (set > maxSet[z]) maxSet[z] = set;
                    if (both > maxBoth[z]) maxBoth[z] = both;
                }
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder("[PAY] bolge | bonus ort / en cok | set-piece ort / en cok | toplam ort / en cok (kapida bolunmus, 400 tohum)\n");
            for (int z = 1; z <= zones; z++)
            {
                double bAvg = bonusSum[z] / seeds, sAvg = setSum[z] / seeds;
                sb.AppendFormat("{0} | %{1:0.0} / %{2:0.0} | %{3:0.0} / %{4:0.0} | %{5:0.0} / %{6:0.0}\n", z, bAvg * 100, maxBonus[z] * 100,
                    sAvg * 100, maxSet[z] * 100, (bAvg + sAvg) * 100, maxBoth[z] * 100);
            }
            TestContext.Out.WriteLine(sb.ToString());
        }
    }
}
