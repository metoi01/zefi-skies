using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Kalip havuzu: ortak 12 kalip (Block/Low/High, tum biyomlar) + biyom basina 6-8 kalip
    /// (yeni mekanikler) + biyom basina ogretici kaliplar (bolge basinda, tek eleman). Varyantlar ayna ve
    /// +-1 serit kaydirma ile turetilir (sinir disina cikan elenir, ayni imzali varyant tek kalir).
    /// Standart kalip Z'leri kalip basina gore (PatternComposer [5, 14] penceresine yerlestirir);
    /// set-piece Z'leri parca basina gore.
    /// Biyom: 0 Sabah, 1 Nane, 2 Gun batimi, 3 Alacakaranlik, 4 Gece (ZoneRules.BiomeOfZone).
    /// </summary>
    public static class PatternLibrary
    {
        /// <summary>Tum biyomlar.</summary>
        public const int AllBiomesMask = (1 << ZoneRules.BiomeCount) - 1;

        private static readonly Dictionary<string, Phrase[]> VariantsById = new Dictionary<string, Phrase[]>();
        private static readonly Phrase[][] TutorialsByBiome = new Phrase[ZoneRules.BiomeCount][];

        /// <summary>Tum temel kaliplar (ogreticiler dahil; varyantlar Variants ile).</summary>
        public static readonly Phrase[] All;

        /// <summary>Kosunun ilk Drop'u (bolge 1): tek Drop, tier 0. Bolge basi ogreticilerine (Tutorials) girmez.</summary>
        public static readonly Phrase DropTutorial;

        /// <summary>
        /// Vagon ogreticisi (bolge 2, parca &gt;= ZoneRules.WagonTutorialMinChunk): orta seritte tek vagon
        /// z 6'dan 6 m rampa + 18 m guverte, rampasiz uc; yan seritler ve inis penceresi bos; coin tarifi Deck (rampa onunde 3,
        /// rampada 3, guvertede 9). Varyanti yok (hep orta serit). Bolge basi ogreticilerine (Tutorials) girmez.
        /// Not: tasarimdaki 38 m'ye inis penceresi sigmaz (v_lo'da bile 41,5 m); composer 57 m'lik parca secer,
        /// kanit hizi en cok ~19,8 m/sn (kosu hizi ~15,2) iken sigar; daha hizli kosuda ogretici cikmaz.
        /// </summary>
        public static readonly Phrase WagonTutorial;

        /// <summary>Slalom satir araligi: ayni seritte ardisik Block arasi &gt;= v_hi (Switch + React) (satir basina tek Block, serit 0,1,2,1).</summary>
        public static readonly float SlalomRowStep =
            (PassabilityTuning.VHi * (PassabilityTuning.DefaultSwitchSeconds + PassabilityTuning.ReactSeconds) + ChunkLibrary.BlockDepth) / 2f;

        /// <summary>BR_WallHop: Low iki barikatin ortasinda (dar koridorda zorunlu ziplama).</summary>
        public const float WallHopLowZ = 0.45f;

        /// <summary>BR_WallSwitch ilk duvar satirinin z'si (parca basina gore, set-piece).</summary>
        public const float WallSwitchStartZ = 6f;

        static PatternLibrary()
        {
            List<Phrase> all = new List<Phrase>();
            const int b1 = 1 << 0, b2 = 1 << 1, b3 = 1 << 2, b4 = 1 << 3, b5 = 1 << 4;
            float g4 = PassabilityTuning.GapMinMeters, g5 = PassabilityTuning.GapMaxMeters;
            float tunnel = PassabilityTuning.TunnelMinMeters;

            // ---- Ortak 12 (bolge 1'den, tum biyomlar) ----
            all.Add(Std("C01_Cube", 0, 1, AllBiomesMask, CoinRecipe.Trail, B(1, 0f)));
            all.Add(Std("C02_TwinCubes", 0, 1, AllBiomesMask, CoinRecipe.Trail, B(0, 0f), B(2, 0f)));
            all.Add(Std("C03_Hop", 0, 1, AllBiomesMask, CoinRecipe.Arc, L(1, 0f)));
            all.Add(Std("C04_Duck", 0, 1, AllBiomesMask, CoinRecipe.Trail, H(1, 0f)));
            all.Add(Std("C05_HopPair", 0, 1, AllBiomesMask, CoinRecipe.Arc, L(0, 0f), L(1, 0f)));
            all.Add(Std("C06_CubeHop", 1, 1, AllBiomesMask, CoinRecipe.Arc, B(0, 0f), L(1, 0f)));
            all.Add(Std("C07_CubeDuck", 1, 1, AllBiomesMask, CoinRecipe.Trail, B(2, 0f), H(1, 0f)));
            all.Add(Std("C08_Stagger", 1, 1, AllBiomesMask, CoinRecipe.Trail, B(0, 0f), B(1, 3f)));
            all.Add(Std("C09_HopDuckSplit", 1, 1, AllBiomesMask, CoinRecipe.Arc, L(0, 0f), H(2, 0f)));
            all.Add(Std("C10_Corridor", 1, 1, AllBiomesMask, CoinRecipe.Arc, B(0, 0f), B(2, 0f), L(1, 2.5f)));
            all.Add(Std("C11_WallHop", 2, 1, AllBiomesMask, CoinRecipe.Arc, B(0, 0f), B(1, 0f), L(2, 0f)));
            all.Add(Std("C12_Zig", 2, 1, AllBiomesMask, CoinRecipe.Trail, B(2, 0f), B(1, 3.5f), L(0, 3.5f)));

            // ---- Biyom 1 Sabah (ogretici biyom; tier <= 1) ----
            all.Add(Std("B1_LowRow", 1, 1, b1, CoinRecipe.Arc, L(0, 0f), L(1, 0f), L(2, 0f)));
            all.Add(Std("B1_HighRow", 1, 1, b1, CoinRecipe.Trail, H(0, 0f), H(1, 0f), H(2, 0f)));
            all.Add(Std("B1_SideHops", 0, 1, b1, CoinRecipe.Trail, L(0, 0f), L(2, 0f)));
            all.Add(Std("B1_DuckThenCube", 1, 1, b1, CoinRecipe.Trail, H(1, 0f), B(0, 2.5f)));
            all.Add(Std("B1_HopThenCube", 1, 1, b1, CoinRecipe.Arc, L(1, 0f), B(2, 3f)));
            all.Add(Std("B1_Pillars", 0, 1, b1, CoinRecipe.Trail, B(0, 0f), B(2, 3f)));
            // Drop B1'den (tasiyici ucak birakir); ilk Drop her zaman DropTutorial (PatternComposer).
            all.Add(Std("B1_Drop", 1, 1, b1, CoinRecipe.Trail, Drop(1, 0f)));
            all.Add(Std("B1_DropHop", 1, 1, b1, CoinRecipe.Arc, Drop(0, 0f), L(2, 2.5f)));

            // ---- Biyom 2 Nane: Gap + SpringPad ----
            all.Add(Std("B2_Gap4", 1, 2, b2, CoinRecipe.Arc, Gap(1, 0f, g4)));
            all.Add(Std("B2_Gap5", 2, 2, b2, CoinRecipe.Arc, Gap(1, 0f, g5)));
            all.Add(Std("B2_GapBeside", 1, 2, b2, CoinRecipe.Arc, Gap(0, 0f, g4), B(2, 1.2f)));
            all.Add(Std("B2_GapCube", 1, 2, b2, CoinRecipe.Trail, Gap(1, 0f, g4), B(0, 2f)));
            all.Add(Std("B2_GapLow", 1, 2, b2, CoinRecipe.Arc, Gap(0, 0f, g4), L(2, 1.5f)));
            all.Add(Std("B2_TwinGap", 2, 2, b2, CoinRecipe.Arc, Gap(0, 0f, g4), Gap(1, 0f, g4)));
            all.Add(Set("B2_SpringHop", 0, 2, b2, false, CoinRecipe.Arc, Spring(1, 0f)));
            all.Add(Std("B2_Drop", 1, 2, b2, CoinRecipe.Trail, Drop(1, 0f)));

            // ---- Biyom 3 Gun batimi: Ramp + MovingBlock (+ Drop) ----
            all.Add(Std("B3_Mover", 1, 3, b3, CoinRecipe.Trail, Mover(1, 0, 0f)));
            all.Add(Std("B3_MoverHop", 1, 3, b3, CoinRecipe.Arc, Mover(2, 1, 0f), L(0, 1f)));
            all.Add(Std("B3_MoverDuck", 1, 3, b3, CoinRecipe.Trail, Mover(0, 1, 0f), H(2, 1f)));
            all.Add(Std("B3_MoverLow", 2, 3, b3, CoinRecipe.Arc, Mover(0, 1, 0f), L(2, 0f)));
            all.Add(Std("B3_Drop", 1, 3, b3, CoinRecipe.Trail, Drop(1, 0f)));
            all.Add(Std("B3_DropBeside", 1, 3, b3, CoinRecipe.Trail, Drop(0, 0f), B(2, 2.5f)));
            all.Add(Set("B3_SkyJumpChain", 1, 3, b3, false, CoinRecipe.Arc, Ramp(0f)));
            all.Add(Set("B3_RampHopRow", 1, 3, b3, false, CoinRecipe.Arc, Ramp(0f), L(0, 40f), L(1, 40f), L(2, 40f)));

            // ---- Biyom 4 Alacakaranlik: SwingBar + Tunnel (+ Drop) ----
            all.Add(Std("B4_SwingLow", 1, 4, b4, CoinRecipe.Arc, Swing(1, 0f, ObstacleKind.Low)));
            all.Add(Std("B4_SwingHigh", 1, 4, b4, CoinRecipe.Trail, Swing(1, 0f, ObstacleKind.High)));
            all.Add(Std("B4_SwingCube", 1, 4, b4, CoinRecipe.Arc, Swing(1, 0f, ObstacleKind.Low), B(0, 0f)));
            all.Add(Std("B4_SwingPair", 2, 4, b4, CoinRecipe.Trail, Swing(0, 0f, ObstacleKind.Low), Swing(1, 0f, ObstacleKind.High)));
            all.Add(Std("B4_Tunnel", 2, 4, b4, CoinRecipe.Trail, Tunnel(1, 0f, tunnel)));
            all.Add(Std("B4_TunnelBeside", 2, 4, b4, CoinRecipe.Trail, Tunnel(0, 0f, tunnel), B(2, 2f)));
            all.Add(Std("B4_IceDrop", 1, 4, b4, CoinRecipe.Trail, Drop(2, 0f)));
            all.Add(Set("B4_FrostTunnelRun", 2, 4, b4, false, CoinRecipe.Trail,
                Tunnel(1, 6f, PassabilityTuning.TunnelMaxMeters), Tunnel(2, 24f, tunnel), B(0, 26f)));

            // ---- Biyom 5 Gece: BoostPad + Slalom (+ Drop) ----
            all.Add(Std("B5_StarCube", 1, 5, b5, CoinRecipe.Arc, B(1, 0f), L(0, 2.5f)));
            all.Add(Std("B5_StarGate", 1, 5, b5, CoinRecipe.Trail, H(0, 0f), H(2, 0f), B(1, 2.5f)));
            all.Add(Std("B5_ActionRow", 2, 5, b5, CoinRecipe.Trail, L(0, 0f), H(1, 0f), B(2, 0f)));
            all.Add(Std("B5_LanternDrop", 1, 5, b5, CoinRecipe.Trail, Drop(1, 0f)));
            all.Add(Std("B5_DoubleDrop", 2, 5, b5, CoinRecipe.Trail, Drop(0, 0f), Drop(2, 0f)));
            all.Add(Set("B5_BoostRun", 0, 5, b5, false, CoinRecipe.Trail, Boost(1, 3f)));
            all.Add(Set("B5_SlalomSprint", 2, 5, b5, false, CoinRecipe.Trail, Slalom(4)));

            // ---- Vagon (yuksek rota; bolge 2+, set-piece; PatternComposer.WagonsEnabled iken) ----
            // "Climb or Dodge": orta seritte 17 m vagon (6 m rampa + 11 m guverte; inis penceresi 24 m/sn'de de 57 m'ye
            // sigsin diye), yanlarda Low ve High. Ayna varyanti var; kaydirma seridi tasirir.
            all.Add(Set("W_ClimbOrDodge", 1, ZoneRules.WagonMinZone, b2 | b3 | b4 | b5, false, CoinRecipe.Trail,
                Wagon(1, 5f, 17f), L(0, 10f), H(2, 16f)));

            // ---- Ziplama ritmi (bolge 2+, set-piece, biyomlar arasi ortak; Phrase.JumpRhythm: Z saniye) ----
            // Tam genislik satirlar: her satir ziplama (ya da egilme) ister; satir araligi hizla olceklenir.
            // Cift ziplama: iki Low satiri arasi T_air + JumpChainPad (1,42 sn) x (vMax + pay) = her kanit hizinda ziplama
            // menzili; kosu hizinda (vMax &lt;= 1,3 v) iniste ~0,2-0,6 sn kosup yeniden ziplanir.
            // Ziplama-egilme: Low ortasindan High basina 0,5 T_air + RhythmReactSeconds (inis + 0,8 sn tepki).
            // Uclu ziplama 57 m'ye yalniz vMax &lt;= 15,4'te (v &lt; 12) sigar: oyunda cikmaz, eklenmedi.
            float jumpBeat = PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad;
            float hopDuckBeat = 0.5f * PassabilityTuning.JumpAirTime + PassabilityTuning.RhythmReactSeconds;
            int b2to5 = b2 | b3 | b4 | b5;
            all.Add(Rhythm("R_DoubleHop", 1, b2to5, L(0, 0f), L(1, 0f), L(2, 0f), L(0, jumpBeat), L(1, jumpBeat), L(2, jumpBeat)));
            all.Add(Rhythm("R_HopDuck", 1, b2to5, L(0, 0f), L(1, 0f), L(2, 0f), H(0, hopDuckBeat), H(1, hopDuckBeat), H(2, hopDuckBeat)));

            // ---- Uzun barikat (Block + ObstacleFlags.Tall; bolge 2+, biyomlar arasi ortak, yeni dunya katmaninda) ----
            // Bir sirada en cok 2 serit kapanir (en az biri acik). Barikat yuksek ziplamayla da asilmaz: cozum serit, ziplama
            // ya da egilme. Bolge 1'de ve ogreticilerde yok.
            all.Add(Std("BR_Wall2", 1, 2, b2to5, CoinRecipe.Trail, BT(0, 0f), BT(1, 0f)));
            all.Add(Std("BR_WallHop", 2, 2, b2to5, CoinRecipe.Arc, BT(0, 0f), BT(2, 0f), L(1, WallHopLowZ)));
            all.Add(Std("BR_WallDuck", 2, 3, b3 | b4 | b5, CoinRecipe.Trail, BT(1, 0f), BT(2, 0f), H(0, 0f)));
            // Iki ardisik duvar, acik serit 2 -> 1: satir araligi Slalom ile ayni (v_hi'de serit degisimi + tepki).
            all.Add(Set("BR_WallSwitch", 2, 3, b3 | b4 | b5, false, CoinRecipe.Trail,
                BT(0, WallSwitchStartZ), BT(1, WallSwitchStartZ),
                BT(0, WallSwitchStartZ + SlalomRowStep), BT(2, WallSwitchStartZ + SlalomRowStep)));

            // ---- Ogretici kaliplar (bolge basindaki ilk 2 parca; tek eleman, tier 0) ----
            all.Add(TutStd("B2_Tut_Gap", 2, b2, Gap(1, 0f, g4)));
            all.Add(Set("B2_Tut_Spring", 0, 2, b2, true, CoinRecipe.Arc, Spring(1, 0f)));
            all.Add(TutStd("B3_Tut_Mover", 3, b3, Mover(1, 0, 0f)));
            all.Add(Set("B3_Tut_Ramp", 0, 3, b3, true, CoinRecipe.Arc, Ramp(0f)));
            all.Add(TutStd("B4_Tut_Swing", 4, b4, Swing(1, 0f, ObstacleKind.Low)));
            all.Add(TutStd("B4_Tut_Tunnel", 4, b4, Tunnel(1, 0f, tunnel)));
            all.Add(Set("B5_Tut_Boost", 0, 5, b5, true, CoinRecipe.Trail, Boost(1, 3f)));
            all.Add(Set("B5_Tut_Slalom", 0, 5, b5, true, CoinRecipe.Trail, Slalom(2)));
            // Kosunun ilk Drop'u (bolge 1, ilk 250 m'den sonra): tier 0, tek serit; coin izi guvenli seritte (CoinPath).
            // Bolge basi ogreticilerinden (Tutorials) ayri tutulur: bolge basinda Drop yok.
            DropTutorial = TutStd("B1_Tut_Drop", 1, b1, Drop(1, 0f));
            all.Add(DropTutorial);
            WagonTutorial = Set("W_Tut_Wagon", 0, ZoneRules.WagonMinZone, b2, true, CoinRecipe.Deck, Wagon(1, 6f, 24f));
            all.Add(WagonTutorial);

            All = all.ToArray();

            for (int i = 0; i < All.Length; i++)
            {
                if (VariantsById.ContainsKey(All[i].Id))
                    throw new InvalidOperationException("Yinelenen kalip Id: " + All[i].Id);
                VariantsById.Add(All[i].Id, BuildVariants(All[i]));
            }

            for (int b = 0; b < ZoneRules.BiomeCount; b++)
            {
                List<Phrase> tut = new List<Phrase>();
                for (int i = 0; i < All.Length; i++)
                    if (All[i].Tutorial && All[i].InBiome(b) && All[i] != DropTutorial && All[i] != WagonTutorial) tut.Add(All[i]);
                TutorialsByBiome[b] = tut.ToArray();
            }
        }

        /// <summary>Kalibin varyantlari (ilki kalibin kendisi; ayna ve kaydirmalar, imzaca tekil).</summary>
        public static IReadOnlyList<Phrase> Variants(Phrase phrase)
        {
            if (phrase == null) throw new ArgumentNullException("phrase");
            Phrase[] v;
            if (VariantsById.TryGetValue(phrase.Id, out v)) return v;
            return BuildVariants(phrase);
        }

        /// <summary>Biyomun ogretici kaliplari (bolge basindaki parca sirasiyla).</summary>
        public static IReadOnlyList<Phrase> Tutorials(int biome)
        {
            if (biome < 0 || biome >= ZoneRules.BiomeCount) throw new ArgumentOutOfRangeException("biome");
            return TutorialsByBiome[biome];
        }

        private static Phrase[] BuildVariants(Phrase p)
        {
            if (ReferenceEquals(p, WagonTutorial)) return new[] { p }; // ogretici hep orta seritte (dis seritte yari gorunur)
            List<Phrase> result = new List<Phrase>();
            HashSet<string> seen = new HashSet<string>();
            Phrase mirrored = p.Mirrored();
            Phrase[] candidates = { p, mirrored, p.Shifted(-1), p.Shifted(1), mirrored.Shifted(-1), mirrored.Shifted(1) };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] == null) continue;
                if (seen.Add(candidates[i].Signature())) result.Add(candidates[i]);
            }
            return result.ToArray();
        }

        // ---- kurucular ----

        private static Phrase Std(string id, int tier, int minZone, int mask, CoinRecipe coins, params PhraseItem[] items)
        {
            return new Phrase(id, id, tier, minZone, mask, false, false, coins, items);
        }

        private static Phrase TutStd(string id, int minZone, int mask, params PhraseItem[] items)
        {
            return new Phrase(id, id, 0, minZone, mask, false, true, CoinRecipe.Trail, items);
        }

        private static Phrase Rhythm(string id, int tier, int mask, params PhraseItem[] items)
        {
            return new Phrase(id, id, tier, 2, mask, true, false, CoinRecipe.Arc, items, true);
        }

        private static Phrase Set(string id, int tier, int minZone, int mask, bool tutorial, CoinRecipe coins, params PhraseItem[] items)
        {
            return new Phrase(id, id, tier, minZone, mask, true, tutorial, coins, items);
        }

        private static PhraseItem Item(int lane, float z, float depth, ObstacleKind kind, byte flags)
        {
            return new PhraseItem(lane, z, depth, kind, lane, kind, flags);
        }

        private static PhraseItem B(int lane, float z) { return Item(lane, z, ChunkLibrary.BlockDepth, ObstacleKind.Block, 0); }
        private static PhraseItem BT(int lane, float z) { return Item(lane, z, ChunkLibrary.BlockDepth, ObstacleKind.Block, ObstacleFlags.Tall); }
        private static PhraseItem L(int lane, float z) { return Item(lane, z, ChunkLibrary.LowDepth, ObstacleKind.Low, 0); }
        private static PhraseItem H(int lane, float z) { return Item(lane, z, ChunkLibrary.HighDepth, ObstacleKind.High, 0); }
        private static PhraseItem Gap(int lane, float z, float g) { return Item(lane, z, g, ObstacleKind.Gap, ObstacleFlags.NoEnter); }
        private static PhraseItem Tunnel(int lane, float z, float len) { return Item(lane, z, len, ObstacleKind.Tunnel, ObstacleFlags.NoEnter); }
        private static PhraseItem Spring(int lane, float z) { return Item(lane, z, PassabilityTuning.SpringPadDepth, ObstacleKind.SpringPad, ObstacleFlags.AirLaunch); }
        private static PhraseItem Ramp(float z) { return Item(1, z, PassabilityTuning.RampDepth, ObstacleKind.Ramp, ObstacleFlags.AirLaunch); }
        private static PhraseItem Boost(int lane, float z) { return Item(lane, z, PassabilityTuning.BoostPadDepth, ObstacleKind.BoostPad, 0); }
        private static PhraseItem Drop(int lane, float z) { return Item(lane, z, PassabilityTuning.DropDepth, ObstacleKind.Drop, ObstacleFlags.Telegraphed); }
        // MVP vagonu: on rampali, rampasiz uc (dusus).
        private static PhraseItem Wagon(int lane, float z, float length) { return Item(lane, z, length, ObstacleKind.Wagon, ObstacleFlags.RampFront); }

        private static PhraseItem Mover(int lane, int toLane, float z)
        {
            return new PhraseItem(lane, z, ChunkLibrary.BlockDepth, ObstacleKind.MovingBlock, toLane, ObstacleKind.MovingBlock, 0);
        }

        private static PhraseItem Swing(int lane, float z, ObstacleKind final)
        {
            float depth = final == ObstacleKind.Low ? ChunkLibrary.LowDepth : ChunkLibrary.HighDepth;
            return new PhraseItem(lane, z, depth, ObstacleKind.SwingBar, lane, final, 0);
        }

        // Slalom: satir basina tek Block, serit 0,1,2,1,0,... satirlar PhraseWindowStart'tan SlalomRowStep arayla.
        private static PhraseItem[] Slalom(int rows)
        {
            int[] laneCycle = { 0, 1, 2, 1 };
            PhraseItem[] items = new PhraseItem[rows];
            for (int k = 0; k < rows; k++)
                items[k] = B(laneCycle[k % laneCycle.Length], PassabilityTuning.PhraseWindowStart + k * SlalomRowStep);
            return items;
        }
    }
}
