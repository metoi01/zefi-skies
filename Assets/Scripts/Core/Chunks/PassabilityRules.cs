using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Gecilebilirlik kurali (saf hesap). Model:
    ///  - Oyuncu bir seritte "yerlesik" gider; komsu seride gecis speed x switchSeconds metre alir.
    ///    Gecisin ilk SourceLaneClearFraction kesrinde kaynak, son (1 - DestLaneClearStartFraction) kesrinde
    ///    hedef serit engelsiz olmali (oyuncu govdesi o sirada o seridin engel izinde).
    ///  - Block engeller (oyuncu payi ObstacleMarginMeters ile) seridi kapatir. Low/High tek basina
    ///    kapatmaz; ayni seritte yakin Low+High (bosluk &lt; speed x ActionGapSeconds) birlikte kapatir.
    ///  - Zaman ekseni parca basindan EdgeWindowMeters ONCE baslar (oyuncu onceki parcanin sonundaki
    ///    guvenli seritte yerlesik; o pencerede yalnizca onceki parcanin ExitSafeMask seritleri acik)
    ///    ve parca sonundan EdgeWindowMeters ONCE biter; oyuncu orada bu parcanin ExitSafeMask
    ///    seritlerinden birinde yerlesik olmali.
    ///  - Hesap izgarali ve muhafazakar yuvarlar: "gecilebilir" diyorsa gercekten gecilebilir.
    /// Dunya cesitliligi (bolum 2) eklemeleri:
    ///  - Ziplama eylemleri (Low, Gap, SwingBar-Low) ve egilme eylemleri (High, Tunnel, SwingBar-High).
    ///    Iki ziplama (seritten bagimsiz: a'yi ziplayan oyuncu havada serit degistirse de havadadir): arasi
    ///    &gt;= v (T_air + JumpChainPad) ya da tek ziplamaya sigar (zEnd2 - zStart1 &lt;= v_lo T_air - 1); degilse ikinci
    ///    engel kendi seridinde Block sayilir (oyuncu havada serit degistirip bos seride inebilir). Ziplama ile egilme arasi &lt; v x ActionGapSeconds: ayni parcadaysa ikisi birlikte
    ///    (eski kural), onceki parcadan geliyorsa ikinci engel Block sayilir. Tunnel girisi onunde
    ///    [z - v TunnelLeadSeconds, z] ziplama eylemi varsa tunel Block sayilir.
    ///  - Gap: G + 1 + 0,3 v &lt;= v T_air saglanmazsa Block sayilir. Gap ve Tunnel seridine yanal giris ve
    ///    cikis yok (ikinci maske noEnter).
    ///  - MovingBlock iki serit de Block; MovingBlock/SwingBar TriggerDistance &lt; v (React + Switch) + 2 ise
    ///    parca gecersiz. SwingBar FinalKind Low ya da High degilse gecersiz.
    ///  - Hava pencereleri (SpringPad, Ramp, BoostPad; ayrica ChunkMeta.AirWindows): parca disina tasarsa ya da
    ///    icinde herhangi bir engel varsa parca gecersiz.
    ///  - Eylem kurallari parca sinirini gorur: IsPassableAfter onceki parcalarin eylem engellerini
    ///    (MaxLookbackMeters kadar geriye) hesaba katar; IsPairPassable yalniz bir onceki parcayi.
    /// Yuksek rotalar: izgara durumu (serit, katman); katman 0 yer, 1 guverte (ChunkMeta.Decks).
    ///  - Wagon yer katmaninda seridini kapatir ([ZStart - pay, ZEnd + pay]; on rampali vagonda ZStart'tan).
    ///  - Yer -&gt; guverte yalniz RampFront hucrelerinde, ayni seritte (yandan binis YASAK: yan yuz Stumble).
    ///  - Guverte -&gt; guverte (yanal): komsu seritte esit yukseklikte guverte, serit degisimi boyunca ikisi de dolu.
    ///  - Guverte -&gt; yer (uc): RampBack ise rampadan iner; rampasiz ucta dusus, inis penceresi
    ///    [ZEnd, ZEnd + v (DeckDropSeconds + GlideSecondsPad) + AirWindowPad] tum seritlerde engelsiz (hava penceresi) ve
    ///    seridinde bos; inis parca izgarasinin icinde olmali.
    ///  - Guverte -&gt; yer (yanal): hedef seritte [z, z + v (DeckDropSeconds + GlideSecondsPad + SwitchSeconds) + AirWindowPad]
    ///    yer katmani bos ve yanal girise acik (Not: tasarimdaki 0,35 sn'ye suzulme payi eklendi).
    ///  - OnDeck bayrakli engel (guverte ustu engel) MVP'de yok: parca gecersiz sayilir.
    /// Tumevarim: her parca cifti IsPairPassable ise, oyuncu hangi guvenli seritte olursa olsun
    /// butun dizilim gecilebilir (eylem zincirleri icin IsPassableAfter ile tum gecmis).
    /// </summary>
    public static class PassabilityRules
    {
        private const double Eps = 1e-4;

        /// <summary>Bir serit degisimi icin gereken mesafe (metre) = hiz x SwitchSeconds.</summary>
        public static float SwitchDistance(float speed, float switchSeconds)
        {
            return speed * switchSeconds;
        }

        /// <summary>Gap kurali: G + GapTakeoffMeters + GapReactSeconds x v &lt;= v x T_air.</summary>
        public static bool IsGapJumpable(float gapMeters, float speed)
        {
            return gapMeters + PassabilityTuning.GapTakeoffMeters + PassabilityTuning.GapReactSeconds * speed
                   <= speed * PassabilityTuning.JumpAirTime + Eps;
        }

        /// <summary>Hareketli engelin en kisa tetik uzakligi: v x (ReactSeconds + DefaultSwitchSeconds) + TriggerPadMeters.</summary>
        public static float RequiredTriggerDistance(float speed)
        {
            return speed * (PassabilityTuning.ReactSeconds + PassabilityTuning.DefaultSwitchSeconds) + PassabilityTuning.TriggerPadMeters;
        }

        /// <summary>Eylem kurallarinin geriye bakma mesafesi (m): en uzun kural araligi.</summary>
        public static float MaxLookbackMeters(float speed)
        {
            float chain = speed * (PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad);
            float action = speed * PassabilityTuning.ActionGapSeconds;
            float tunnel = speed * PassabilityTuning.TunnelLeadSeconds;
            return Math.Max(chain, Math.Max(action, tunnel));
        }

        /// <summary>Ziplama eylemi mi (Low, Gap, SwingBar-Low)?</summary>
        public static bool IsJumpAction(ChunkObstacle o)
        {
            return o.Kind == ObstacleKind.Low || o.Kind == ObstacleKind.Gap
                   || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.Low);
        }

        /// <summary>Egilme eylemi mi (High, Tunnel, SwingBar-High)?</summary>
        public static bool IsDuckAction(ChunkObstacle o)
        {
            return o.Kind == ObstacleKind.High || o.Kind == ObstacleKind.Tunnel
                   || (o.Kind == ObstacleKind.SwingBar && o.FinalKind == ObstacleKind.High);
        }

        /// <summary>
        /// Engelin hizdaki engelsiz penceresi (tum seritler): SpringPad/Ramp [zEnd, zEnd + v (T(v0) + GlideSecondsPad) + AirWindowPad],
        /// BoostPad [zEnd, zStart + vc x BoostCorridorSeconds] (vc = 1,3 v; v &gt; BoostMaxSpeed ise v). Digerleri false.
        /// </summary>
        public static bool TryGetClearWindow(ChunkObstacle o, float speed, out AirWindow window)
        {
            switch (o.Kind)
            {
                case ObstacleKind.SpringPad:
                    window = new AirWindow(o.ZEnd, o.ZEnd + speed * (PassabilityTuning.AirTime(PassabilityTuning.SpringV0) + PassabilityTuning.GlideSecondsPad) + PassabilityTuning.AirWindowPad);
                    return true;
                case ObstacleKind.Ramp:
                    window = new AirWindow(o.ZEnd, o.ZEnd + speed * (PassabilityTuning.AirTime(PassabilityTuning.RampV0) + PassabilityTuning.GlideSecondsPad) + PassabilityTuning.AirWindowPad);
                    return true;
                case ObstacleKind.BoostPad:
                    float vc = speed > PassabilityTuning.BoostMaxSpeed ? speed : speed * PassabilityTuning.BoostFactor;
                    window = new AirWindow(o.ZEnd, Math.Max(o.ZEnd, o.ZStart + vc * PassabilityTuning.BoostCorridorSeconds));
                    return true;
                case ObstacleKind.Wagon:
                    if (o.HasFlag(ObstacleFlags.RampBack)) break;
                    window = new AirWindow(o.ZEnd, o.ZEnd + DeckEndLandingMeters(speed));
                    return true;
            }
            window = default(AirWindow);
            return false;
        }

        /// <summary>Rampasiz guverte ucundan inis penceresi uzunlugu: v (DeckDropSeconds + GlideSecondsPad) + AirWindowPad.</summary>
        public static float DeckEndLandingMeters(float speed)
        {
            return speed * (PassabilityTuning.DeckDropSeconds + PassabilityTuning.GlideSecondsPad) + PassabilityTuning.AirWindowPad;
        }

        /// <summary>Guverteden yana inis uzunlugu: v (DeckDropSeconds + GlideSecondsPad + switchSeconds) + AirWindowPad.</summary>
        public static float DeckSideLandingMeters(float speed, float switchSeconds)
        {
            return speed * (PassabilityTuning.DeckDropSeconds + PassabilityTuning.GlideSecondsPad + switchSeconds) + PassabilityTuning.AirWindowPad;
        }

        /// <summary>Engellerin verilen hizdaki engelsiz pencereleri (ChunkMeta.AirWindows icin).</summary>
        public static List<AirWindow> ComputeAirWindows(IReadOnlyList<ChunkObstacle> obstacles, float speed)
        {
            List<AirWindow> result = new List<AirWindow>();
            ComputeAirWindows(obstacles, speed, result);
            return result;
        }

        /// <summary>Ayirmasiz bicim: pencereleri into listesine ekler.</summary>
        public static void ComputeAirWindows(IReadOnlyList<ChunkObstacle> obstacles, float speed, List<AirWindow> into)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                AirWindow w;
                if (TryGetClearWindow(obstacles[i], speed, out w)) into.Add(w);
            }
        }

        /// <summary>
        /// Hava penceresi ihlali: hizdaki (ve kayitli ChunkMeta.AirWindows) pencerelerden biri parca disina tasiyor
        /// ya da icinde (herhangi seritte) bir engel var.
        /// </summary>
        public static bool HasAirWindowViolation(ChunkMeta chunk, float speed)
        {
            IReadOnlyList<ChunkObstacle> obs = chunk.Obstacles;
            for (int i = 0; i < obs.Count; i++)
            {
                AirWindow w;
                if (TryGetClearWindow(obs[i], speed, out w) && WindowViolated(chunk, w)) return true;
            }
            IReadOnlyList<AirWindow> stored = chunk.AirWindows;
            for (int i = 0; i < stored.Count; i++)
                if (WindowViolated(chunk, stored[i])) return true;
            return false;
        }

        private static bool WindowViolated(ChunkMeta chunk, AirWindow w)
        {
            if (w.ZEnd > chunk.Length + Eps || w.ZStart < -Eps) return true;
            IReadOnlyList<ChunkObstacle> obs = chunk.Obstacles;
            for (int j = 0; j < obs.Count; j++)
            {
                if (obs[j].ZStart < w.ZEnd - Eps && obs[j].ZEnd > w.ZStart + Eps) return true;
            }
            return false;
        }

        /// <summary>
        /// (a) Tek parcada en az bir gecilebilir yol var mi? Onceki parca "acik" (tum seritler guvenli) varsayilir;
        /// herhangi bir baslangic seridinden parca sonundaki guvenli bir seride ulasilabiliyorsa true.
        /// </summary>
        public static bool HasPassablePath(ChunkMeta chunk, float speed, float switchSeconds = PassabilityTuning.DefaultSwitchSeconds)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            ValidateSpeed(speed, switchSeconds);

            Grid grid = BuildGrid(chunk, ChunkMeta.AllLanesMask, speed, switchSeconds, null);
            if (grid == null) return false;
            int ds = SwitchCells(speed, switchSeconds);
            return Run(grid, ChunkMeta.AllLanesMask, ds, chunk.ExitSafeMask, grid.Reach) != 0;
        }

        /// <summary>
        /// (b) prev'in cikis guvenli seritlerinin HER BIRINDEN baslayip next'i sonuna kadar gecmek mumkun mu?
        /// prev null ise (oyun basi) onceki parca acik sayilir. prev'in guvenli seridi yoksa false.
        /// prev'in eylem engelleri (ziplama zinciri, ziplama/egilme araligi) parca siniri boyunca hesaba katilir.
        /// </summary>
        public static bool IsPairPassable(ChunkMeta prev, ChunkMeta next, float speed, float switchSeconds = PassabilityTuning.DefaultSwitchSeconds)
        {
            return IsPassableAfter(prev == null ? null : new ChunkMeta[] { prev }, next, speed, switchSeconds);
        }

        /// <summary>
        /// IsPairPassable'in tum gecmisli bicimi: history eskiden yeniye dizili (son eleman = onceki parca).
        /// Eylem kurallari MaxLookbackMeters kadar geriye bakar (hizli kosuda 2-3 parca).
        /// </summary>
        public static bool IsPassableAfter(IReadOnlyList<ChunkMeta> history, ChunkMeta next, float speed, float switchSeconds = PassabilityTuning.DefaultSwitchSeconds)
        {
            if (next == null) throw new ArgumentNullException("next");
            ValidateSpeed(speed, switchSeconds);

            ChunkMeta prev = history == null || history.Count == 0 ? null : history[history.Count - 1];
            int prevExit = prev == null ? ChunkMeta.AllLanesMask : prev.ExitSafeMask;
            if (prevExit == 0) return false;

            Grid grid = BuildGrid(next, prevExit, speed, switchSeconds, history);
            if (grid == null) return false;
            int ds = SwitchCells(speed, switchSeconds);
            int[] reach = grid.Reach;
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                if (!ChunkMeta.HasLane(prevExit, lane)) continue;
                if (Run(grid, 1 << lane, ds, next.ExitSafeMask, reach) == 0)
                    return false;
            }
            return true;
        }

        // Hesap tamponlari (izgara basina yeniden ayirma yok; kural yeniden girisli degil, is parcacigi basina tek).
        private sealed class Grid
        {
            public int Cells;
            public int[][] FreeRun = new int[PassabilityTuning.LaneCount][];    // [serit][i] = i'den itibaren ardisik bos hucre sayisi
            public int[][] OpenRun = new int[PassabilityTuning.LaneCount][];    // [serit][i] = i'den itibaren ardisik bos VE yanal gecise acik hucre sayisi
            public int[] Blocked = new int[0];
            public int[] NoEnter = new int[0];
            // Yalniz guverteli parcada: Any[i] = hucreye degen HER TUR engelin seritleri (pay dahil); ClearRun[serit][i] =
            // i'den itibaren hicbir engel olmayan (ve kapali olmayan) ardisik hucre sayisi (guverteden yana inis icin).
            public int[] Any = new int[0];
            public int[][] ClearRun = new int[PassabilityTuning.LaneCount][];
            public int[] Reach = new int[0];
            public readonly List<Action> Actions = new List<Action>();

            // Guverte katmani. DeckId[serit][i] = hucre i'ye degen guvertenin ChunkMeta.Decks dizini, yoksa -1.
            public int[][] DeckId = new int[PassabilityTuning.LaneCount][];
            public int DeckCount;
            public int[] DeckFirst = new int[4];     // guvertenin ilk ve son hucresi (son, izgara disinda olabilir)
            public int[] DeckLast = new int[4];
            public int[] RampEnd = new int[4];       // on rampali: yer -> guverte girisi i &lt; RampEnd; rampasiz: -1
            public int[] LandFrom = new int[4];      // uc inisi: [LandFrom, LandTo) yer hucreleri bos olmali; varis LandTo
            public int[] LandTo = new int[4];
            public float[] DeckTop = new float[4];
            public int SideCells;                    // yanal inis: [i, i + SideCells) hedef seritte bos ve acik; varis i + SideCells

            public void Reset(int n)
            {
                Cells = n;
                if (Blocked.Length < n)
                {
                    int size = Math.Max(n, Blocked.Length * 2);
                    Blocked = new int[size];
                    NoEnter = new int[size];
                    Any = new int[size];
                    Reach = new int[size + 1];
                    for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
                    {
                        FreeRun[lane] = new int[size + 1];
                        OpenRun[lane] = new int[size + 1];
                        ClearRun[lane] = new int[size + 1];
                        DeckId[lane] = new int[size + 1];
                    }
                }
                Array.Clear(Blocked, 0, n);
                Array.Clear(NoEnter, 0, n);
                Array.Clear(Any, 0, n);
                Actions.Clear();
            }

            public void EnsureDecks(int count)
            {
                if (DeckFirst.Length >= count) return;
                int size = Math.Max(count, DeckFirst.Length * 2);
                DeckFirst = new int[size];
                DeckLast = new int[size];
                RampEnd = new int[size];
                LandFrom = new int[size];
                LandTo = new int[size];
                DeckTop = new float[size];
            }
        }

        // Izgara durumu = serit + LaneCount x katman (0 yer, 1 guverte); reach bit'i 1 &lt;&lt; durum.
        private const int States = 2 * PassabilityTuning.LaneCount;
        private const int GroundMask = (1 << PassabilityTuning.LaneCount) - 1;

        // On rampali vagonun yer blogu ZStart'in hemen arkasindan baslar: rampa ayagindaki hucreye yerden varilir.
        private const double RampFootEps = 1e-3;

        [ThreadStatic] private static Grid _scratch;

        private struct Action
        {
            public int Lane;
            public double ZStart;
            public double ZEnd;
            public bool Jump;
            public bool InNext;
            public bool Legacy;   // Low ya da High (eski kural)
            public bool Tunnel;
        }

        private static void ValidateSpeed(float speed, float switchSeconds)
        {
            if (!(speed > 0f))
                throw new ArgumentOutOfRangeException("speed", "Hiz > 0 olmali.");
            if (!(switchSeconds >= 0f))
                throw new ArgumentOutOfRangeException("switchSeconds", "SwitchSeconds >= 0 olmali.");
        }

        private static int SwitchCells(float speed, float switchSeconds)
        {
            double cells = Math.Ceiling(SwitchDistance(speed, switchSeconds) / (double)PassabilityTuning.GridStepMeters - 1e-9);
            return cells < 1 ? 1 : (int)cells;
        }

        // null: parca gecersiz (hava penceresi ihlali, eksik tetik uzakligi, gecersiz SwingBar).
        private static Grid BuildGrid(ChunkMeta chunk, int prevExitMask, float speed, float switchSeconds, IReadOnlyList<ChunkMeta> history)
        {
            if (HasAirWindowViolation(chunk, speed)) return null;
            IReadOnlyList<ChunkObstacle> all = chunk.Obstacles;
            for (int i = 0; i < all.Count; i++)
                if (all[i].HasFlag(ObstacleFlags.OnDeck)) return null; // MVP: guverte ustu engel yok

            double step = PassabilityTuning.GridStepMeters;
            double window = PassabilityTuning.EdgeWindowMeters;
            double margin = PassabilityTuning.ObstacleMarginMeters;

            int n = (int)Math.Ceiling(chunk.Length / step - 1e-9);
            if (n < 1) n = 1;
            Grid grid = _scratch ?? (_scratch = new Grid());
            grid.Reset(n);
            int[] blocked = grid.Blocked;
            int[] noEnter = grid.NoEnter;

            // Onceki parcada guvenli olmayan seritler: giris penceresi + onceki engelin tasma payi boyunca kapali.
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                if (!ChunkMeta.HasLane(prevExitMask, lane))
                    Mark(blocked, lane, -window, margin, window, step);
            }

            float trigger = RequiredTriggerDistance(speed);
            bool hasDecks = chunk.Decks.Count > 0;
            IReadOnlyList<ChunkObstacle> obs = chunk.Obstacles;
            List<Action> actions = grid.Actions;
            for (int i = 0; i < obs.Count; i++)
            {
                ChunkObstacle o = obs[i];
                switch (o.Kind)
                {
                    case ObstacleKind.Block:
                    case ObstacleKind.Drop:
                        Mark(blocked, o.Lane, o.ZStart - margin, o.ZEnd + margin, window, step);
                        break;
                    case ObstacleKind.MovingBlock:
                        if (o.TriggerDistance < trigger - Eps) return null;
                        Mark(blocked, o.Lane, o.ZStart - margin, o.ZEnd + margin, window, step);
                        Mark(blocked, o.ToLane, o.ZStart - margin, o.ZEnd + margin, window, step);
                        break;
                    case ObstacleKind.SwingBar:
                        if (o.TriggerDistance < trigger - Eps) return null;
                        if (o.FinalKind != ObstacleKind.Low && o.FinalKind != ObstacleKind.High) return null;
                        break;
                    case ObstacleKind.Gap:
                        if (!IsGapJumpable(o.ZEnd - o.ZStart, speed))
                            Mark(blocked, o.Lane, o.ZStart - margin, o.ZEnd + margin, window, step);
                        break;
                    case ObstacleKind.Wagon:
                        // Yer katmani: govde seridi kapatir. On rampada oyuncu rampaya cikar (yer -> guverte gecisi Run'da).
                        Mark(blocked, o.Lane, o.HasFlag(ObstacleFlags.RampFront) ? o.ZStart + RampFootEps : o.ZStart - margin,
                            o.ZEnd + margin, window, step);
                        break;
                }
                if (o.Kind == ObstacleKind.Gap || o.Kind == ObstacleKind.Tunnel || o.HasFlag(ObstacleFlags.NoEnter))
                    Mark(noEnter, o.Lane, o.ZStart - margin, o.ZEnd + margin, window, step);
                if (hasDecks) MarkAny(grid.Any, o, margin, window, step);
                AddAction(actions, o, 0.0, true);
            }

            // Onceki parcalarin eylem engelleri (parca siniri boyunca zincir/aralik kurallari).
            if (history != null)
            {
                double lookback = MaxLookbackMeters(speed);
                double offset = 0.0;
                for (int h = history.Count - 1; h >= 0 && offset <= lookback; h--)
                {
                    ChunkMeta c = history[h];
                    offset += c.Length;
                    IReadOnlyList<ChunkObstacle> hobs = c.Obstacles;
                    for (int i = 0; i < hobs.Count; i++)
                    {
                        if (hobs[i].ZEnd - offset > -lookback - margin)
                            AddAction(actions, hobs[i], -offset, false);
                    }
                }
            }

            double chainGap = speed * (double)(PassabilityTuning.JumpAirTime + PassabilityTuning.JumpChainPad);
            double singleJump = PassabilityTuning.VLo * (double)PassabilityTuning.JumpAirTime - PassabilityTuning.SingleJumpPadMeters;
            double minGap = speed * (double)PassabilityTuning.ActionGapSeconds;
            double tunnelLead = speed * (double)PassabilityTuning.TunnelLeadSeconds;
            for (int i = 0; i < actions.Count; i++)
            {
                for (int j = 0; j < actions.Count; j++)
                {
                    if (i == j) continue;
                    Action a = actions[i];
                    Action b = actions[j];
                    if (!b.InNext) continue;
                    // a, b'den once baslar (esitlikte dizin sirasi).
                    if (a.ZStart > b.ZStart || (a.ZStart == b.ZStart && i > j)) continue;

                    // Ziplama zinciri SERITTEN BAGIMSIZ: a'yi ziplayan oyuncu havada serit degistirse de havadadir;
                    // b (hangi seritte olursa olsun) ona Block sayilir (bagimsiz oyuncu benzetimi bu acigi buldu).
                    if (a.Lane != b.Lane && !(a.Jump && b.Jump)) continue;

                    if (a.Jump && b.Jump)
                    {
                        bool spaced = b.ZStart - a.ZEnd >= chainGap - Eps;
                        bool single = b.ZEnd - a.ZStart <= singleJump + Eps;
                        if (!spaced && !single)
                            Mark(blocked, b.Lane, b.ZStart - margin, b.ZEnd + margin, window, step);
                    }
                    else if (a.Jump != b.Jump)
                    {
                        if (b.Tunnel && a.Jump && a.ZEnd > b.ZStart - tunnelLead - Eps)
                            Mark(blocked, b.Lane, b.ZStart - margin, b.ZEnd + margin, window, step);
                        if (b.ZStart - a.ZEnd < minGap)
                        {
                            if (a.InNext && a.Legacy && b.Legacy)
                                Mark(blocked, a.Lane, a.ZStart - margin, Math.Max(a.ZEnd, b.ZEnd) + margin, window, step);
                            else
                                Mark(blocked, b.Lane, b.ZStart - margin, b.ZEnd + margin, window, step);
                        }
                    }
                }
            }

            BuildDecks(grid, chunk, speed, switchSeconds);

            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                int[] free = grid.FreeRun[lane];
                int[] open = grid.OpenRun[lane];
                free[n] = 0;
                open[n] = 0;
                int fc = 0, oc = 0;
                int bit = 1 << lane;
                for (int i = n - 1; i >= 0; i--)
                {
                    bool isFree = (blocked[i] & bit) == 0;
                    fc = isFree ? fc + 1 : 0;
                    oc = isFree && (noEnter[i] & bit) == 0 ? oc + 1 : 0;
                    free[i] = fc;
                    open[i] = oc;
                }
                if (!hasDecks) continue;
                int[] clear = grid.ClearRun[lane];
                clear[n] = 0;
                int cc = 0;
                for (int i = n - 1; i >= 0; i--)
                {
                    cc = (blocked[i] & bit) == 0 && (noEnter[i] & bit) == 0 && (grid.Any[i] & bit) == 0 ? cc + 1 : 0;
                    clear[i] = cc;
                }
            }
            return grid;
        }

        private static void AddAction(List<Action> actions, ChunkObstacle o, double offset, bool inNext)
        {
            bool jump = IsJumpAction(o);
            if (!jump && !IsDuckAction(o)) return;
            Action a = new Action();
            a.Lane = o.Lane;
            a.ZStart = o.ZStart + offset;
            a.ZEnd = o.ZEnd + offset;
            a.Jump = jump;
            a.InNext = inNext;
            a.Legacy = o.Kind == ObstacleKind.Low || o.Kind == ObstacleKind.High;
            a.Tunnel = o.Kind == ObstacleKind.Tunnel;
            actions.Add(a);
        }

        // Her tur engel (pay dahil) seridinde; MovingBlock hedef seridinde de, tam genislik Ramp tum seritlerde.
        private static void MarkAny(int[] any, ChunkObstacle o, double margin, double window, double step)
        {
            double a = o.ZStart - margin, b = o.ZEnd + margin;
            if (o.Kind == ObstacleKind.Ramp)
            {
                for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++) Mark(any, lane, a, b, window, step);
                return;
            }
            Mark(any, o.Lane, a, b, window, step);
            if (o.ToLane != o.Lane) Mark(any, o.ToLane, a, b, window, step);
        }

        // (a, b) araligina degen her hucreyi isaretle. Hucre i, [-window + i*step, -window + (i+1)*step] kapsar.
        private static void Mark(int[] blocked, int lane, double a, double b, double window, double step)
        {
            int first = (int)Math.Floor((a + window) / step);
            int last = (int)Math.Ceiling((b + window) / step) - 1;
            int cells = _scratch.Cells;
            if (first < 0) first = 0;
            if (last > cells - 1) last = cells - 1;
            for (int i = first; i <= last; i++)
                blocked[i] |= 1 << lane;
        }

        // Guverte katmani: hucre dizinleri, rampa girisi, uc inisi ve yanal inis uzunlugu (hiz ve SwitchSeconds'a gore).
        private static void BuildDecks(Grid grid, ChunkMeta chunk, float speed, float switchSeconds)
        {
            int size = grid.Blocked.Length + 1;
            for (int lane = 0; lane < PassabilityTuning.LaneCount; lane++)
            {
                if (grid.DeckId[lane] == null || grid.DeckId[lane].Length < size) grid.DeckId[lane] = new int[size];
                else if (grid.DeckCount > 0) Array.Clear(grid.DeckId[lane], 0, grid.DeckId[lane].Length);
            }
            IReadOnlyList<Deck> decks = chunk.Decks;
            grid.DeckCount = decks.Count;
            if (decks.Count == 0) return;

            double step = PassabilityTuning.GridStepMeters, window = PassabilityTuning.EdgeWindowMeters;
            double margin = PassabilityTuning.ObstacleMarginMeters;
            int n = grid.Cells;
            grid.EnsureDecks(decks.Count);
            grid.SideCells = (int)Math.Ceiling(DeckSideLandingMeters(speed, switchSeconds) / step - 1e-9);
            for (int d = 0; d < decks.Count; d++)
            {
                Deck k = decks[d];
                int first = (int)Math.Floor((k.ZStart + window) / step);
                int last = (int)Math.Ceiling((k.ZEnd + window) / step) - 1;
                if (first < 0) first = 0;
                grid.DeckFirst[d] = first;
                grid.DeckLast[d] = last;
                grid.DeckTop[d] = k.TopY;
                int[] ids = grid.DeckId[k.Lane];
                for (int i = first; i <= Math.Min(last, n); i++) ids[i] = d + 1;
                grid.RampEnd[d] = k.RampFrontLen > 0f
                    ? (int)Math.Ceiling((k.ZStart + k.RampFrontLen + window) / step - 1e-9)
                    : -1;
                // Uc: wagon yer blogu ZEnd + pay'da biter (Mark ile ayni yuvarlama); rampali uc oradan yere iner.
                int from = (int)Math.Ceiling((k.ZEnd + margin + window) / step);
                int to = k.RampBackLen > 0f
                    ? from
                    : (int)Math.Ceiling((k.ZEnd + DeckEndLandingMeters(speed) + window) / step - 1e-9);
                grid.LandFrom[d] = from;
                grid.LandTo[d] = Math.Max(from, to);
            }
        }

        // startMask seritlerinden yerlesik baslayip son dugume (parca sonu - window) ulasilabilen,
        // exitMask icindeki seritlerin maskesini dondurur.
        private static int Run(Grid grid, int startMask, int ds, int exitMask, int[] reach)
        {
            return Run(grid, startMask, ds, exitMask, reach, null);
        }

        // pred != null: pred[j * States + durum] = (i * States + onceki durum), ilk bulunan (once seritte kalma).
        private static int Run(Grid grid, int startMask, int ds, int exitMask, int[] reach, int[] pred)
        {
            int n = grid.Cells;
            // Gecis ds hucre surer: ilk srcCells hucrede kaynak serit, son (ds - dstStart) hucrede hedef serit bos olmali.
            int srcCells = (int)Math.Ceiling(ds * (double)PassabilityTuning.SourceLaneClearFraction - 1e-9);
            if (srcCells < 1) srcCells = 1;
            int dstStart = (int)Math.Floor(ds * (double)PassabilityTuning.DestLaneClearStartFraction + 1e-9);
            if (dstStart > ds - 1) dstStart = ds - 1;
            int dstCells = ds - dstStart;

            Array.Clear(reach, 0, n + 1);
            reach[0] = startMask & GroundMask;
            int lanes = PassabilityTuning.LaneCount;
            bool decks = grid.DeckCount > 0;

            for (int i = 0; i < n; i++)
            {
                int cur = reach[i];
                if (cur == 0) continue;
                if (decks)
                {
                    // Yer -> guverte: yalniz on rampa hucrelerinde, ayni seritte (ayni dugumde gecis).
                    for (int lane = 0; lane < lanes; lane++)
                    {
                        if ((cur & (1 << lane)) == 0) continue;
                        int d = grid.DeckId[lane][i] - 1;
                        if (d >= 0 && CanBoard(grid, d, i, false))
                            Reach(reach, pred, i, lane, i, lane + lanes);
                    }
                    cur = reach[i];
                }
                for (int lane = 0; lane < lanes; lane++)
                {
                    if ((cur & (1 << lane)) == 0) continue;
                    int free = grid.FreeRun[lane][i];
                    if (free >= 1)
                        Reach(reach, pred, i, lane, i + 1, lane);
                    // Yanal cikis: kaynak serit bos ve noEnter degil (Gap/Tunnel icinden serit degistirilmez).
                    // Hedef yer katmani: guverte seridine yandan binis yok (vagon yer blogu CanEnter'i kapatir).
                    if (grid.OpenRun[lane][i] >= srcCells)
                    {
                        if (lane > 0 && CanEnter(grid, lane - 1, i + dstStart, dstCells))
                            Reach(reach, pred, i, lane, i + ds, lane - 1);
                        if (lane < lanes - 1 && CanEnter(grid, lane + 1, i + dstStart, dstCells))
                            Reach(reach, pred, i, lane, i + ds, lane + 1);
                        // Yer -> guverte (yanal): CanBoard yanal binise hep hayir der (kural tek yerde, mutasyonla sinanir).
                        if (decks && i + ds <= n)
                        {
                            for (int side = -1; side <= 1; side += 2)
                            {
                                int t = lane + side;
                                if (t < 0 || t >= lanes) continue;
                                int dt = grid.DeckId[t][i + ds] - 1;
                                if (dt >= 0 && CanBoard(grid, dt, i + ds, true))
                                    Reach(reach, pred, i, lane, i + ds, t + lanes);
                            }
                        }
                    }
                }
                if (!decks) continue;
                for (int lane = 0; lane < lanes; lane++)
                {
                    if ((cur & (1 << (lane + lanes))) == 0) continue;
                    int d = grid.DeckId[lane][i] - 1;
                    if (d < 0) continue;
                    int last = grid.DeckLast[d];
                    int self = lane + lanes;
                    if (i + 1 <= last) Reach(reach, pred, i, self, i + 1, self);
                    else
                    {
                        // Uc: rampali iner, rampasiz duser; inis seridinde [LandFrom, LandTo) bos, varis izgara icinde.
                        int from = grid.LandFrom[d], to = grid.LandTo[d];
                        if (to <= n && (to <= from || grid.FreeRun[lane][from] >= to - from))
                            Reach(reach, pred, i, self, to, lane);
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int other = lane + side;
                        if (other < 0 || other >= lanes) continue;
                        // Guverte -> guverte: komsu seritte esit yukseklikte guverte, gecis boyunca ikisi de dolu.
                        int d2 = grid.DeckId[other][i] - 1;
                        if (d2 >= 0 && grid.DeckTop[d2] == grid.DeckTop[d] && grid.DeckFirst[d2] <= i
                            && i + ds <= Math.Min(n, Math.Min(last, grid.DeckLast[d2])))
                            Reach(reach, pred, i, self, i + ds, other + lanes);
                        // Guverte -> yer (yanal): ayrilirken guvertede; hedef seritte inis boyunca HICBIR tur engel yok
                        // (dusen/suzulen oyuncu ziplayamaz, egilemez: Low/High/pad de engeldir).
                        int sc = grid.SideCells;
                        if (i + srcCells - 1 <= last && i + sc <= n && grid.ClearRun[other][i] >= sc)
                            Reach(reach, pred, i, self, i + sc, other);
                    }
                }
            }
            return reach[n] & exitMask;
        }

        // Yer -> guverte binisi: yalniz ayni seritten (yanal degil) ve on rampa hucresinde. Yandan binis YASAK (yan yuz Stumble).
        private static bool CanBoard(Grid grid, int deck, int cell, bool lateral)
        {
            return !lateral && cell < grid.RampEnd[deck];
        }

        private static void Reach(int[] reach, int[] pred, int i, int state, int j, int toState)
        {
            if (pred != null && (reach[j] & (1 << toState)) == 0) pred[j * States + toState] = i * States + state;
            reach[j] |= 1 << toState;
        }

        /// <summary>Izgara cozucusunun buldugu yolun bir parcasi: [ZStart, ZEnd] boyunca Lane'de (Lane == ToLane,
        /// Layer == ToLayer) ya da Lane/Layer'dan ToLane/ToLayer'a gecis. Layer: 0 yer, 1 guverte (vagon ustu).</summary>
        public struct PathStep
        {
            public float ZStart;
            public float ZEnd;
            public int Lane;
            public int ToLane;
            public int Layer;
            public int ToLayer;
        }

        /// <summary>
        /// Tek parcada startLane'den (parca basindan EdgeWindowMeters once yerlesik, yer katmani) cikis guvenli bir seride
        /// gecilebilir yol (oncelik: seritte kalmak; guverte inisi yerde kalmaya yegdir). Yol parca koordinatinda adimlar
        /// olarak into'ya eklenir (z &lt; 0 dahil). Yoksa false.
        /// </summary>
        public static bool TryFindPath(ChunkMeta chunk, int startLane, float speed, List<PathStep> into,
            float switchSeconds = PassabilityTuning.DefaultSwitchSeconds)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            if (into == null) throw new ArgumentNullException("into");
            if (startLane < 0 || startLane >= PassabilityTuning.LaneCount) throw new ArgumentOutOfRangeException("startLane");
            ValidateSpeed(speed, switchSeconds);

            Grid grid = BuildGrid(chunk, ChunkMeta.AllLanesMask, speed, switchSeconds, null);
            if (grid == null) return false;
            int lanes = PassabilityTuning.LaneCount;
            int n = grid.Cells;
            int[] pred = new int[(n + 1) * States];
            for (int k = 0; k < pred.Length; k++) pred[k] = -1;
            int ds = SwitchCells(speed, switchSeconds);
            int end = Run(grid, 1 << startLane, ds, chunk.ExitSafeMask, grid.Reach, pred);
            if (end == 0) return false;

            // Cikis seritlerinden en az serit degisimli yolu sec (esitlikte baslangic seridi, sonra kucuk serit).
            List<PathStep> best = null;
            int bestSwitches = int.MaxValue;
            for (int k = 0; k < lanes; k++)
            {
                int endLane = (startLane + k) % lanes;
                if ((end & (1 << endLane)) == 0) continue;
                int switches;
                List<PathStep> rev = Backtrack(grid, pred, n, endLane, out switches);
                if (switches < bestSwitches)
                {
                    best = rev;
                    bestSwitches = switches;
                }
            }
            for (int k = best.Count - 1; k >= 0; k--) into.Add(best[k]);
            return true;
        }

        // Sondan basa: oncelik seritte kalmak (onceki hucre ayni durumda erisilebilir ve gecis gecerliyse), degilse kayitli
        // gecis. Kayitli gecis guverteden inisse ona uyulur (coin izi guverteyi izler).
        private static List<PathStep> Backtrack(Grid grid, int[] pred, int n, int lane, out int switches)
        {
            int lanes = PassabilityTuning.LaneCount;
            List<PathStep> rev = new List<PathStep>();
            double step = PassabilityTuning.GridStepMeters, window = PassabilityTuning.EdgeWindowMeters;
            int[] reach = grid.Reach;
            int cell = n, state = lane;
            switches = 0;
            while (cell > 0)
            {
                int l = state % lanes, layer = state / lanes;
                int p = pred[cell * States + state];
                bool landing = p >= 0 && layer == 0 && (p % States) >= lanes;
                int pc, ps;
                if (!landing && CanStay(grid, reach, cell, l, layer))
                {
                    pc = cell - 1;
                    ps = state;
                }
                else
                {
                    pc = p / States;
                    ps = p % States;
                }
                int pl = ps % lanes, player = ps / lanes;
                PathStep s = new PathStep();
                s.ZStart = (float)(-window + pc * step);
                s.ZEnd = (float)(-window + cell * step);
                s.Lane = pl;
                s.ToLane = l;
                s.Layer = player;
                s.ToLayer = layer;
                if (pl != l) switches++;
                // Ayni serit ve katmandaki ardisik hucreleri birlestir.
                PathStep prevStep = rev.Count > 0 ? rev[rev.Count - 1] : default(PathStep);
                if (rev.Count > 0 && ps == state && prevStep.Lane == l && prevStep.ToLane == l
                    && prevStep.Layer == layer && prevStep.ToLayer == layer)
                {
                    prevStep.ZStart = s.ZStart;
                    rev[rev.Count - 1] = prevStep;
                }
                else rev.Add(s);
                cell = pc;
                state = ps;
            }
            return rev;
        }

        private static bool CanStay(Grid grid, int[] reach, int cell, int lane, int layer)
        {
            int lanes = PassabilityTuning.LaneCount;
            if ((reach[cell - 1] & (1 << (lane + layer * lanes))) == 0) return false;
            if (layer == 0) return grid.FreeRun[lane][cell - 1] >= 1;
            int d = grid.DeckId[lane][cell - 1] - 1;
            return d >= 0 && cell <= grid.DeckLast[d];
        }

        // Hedef serit, from hucresinden itibaren cells hucre bos ve yanal girise acik mi (izgara sinirini asmadan)?
        private static bool CanEnter(Grid grid, int lane, int from, int cells)
        {
            return from <= grid.Cells && grid.OpenRun[lane][from] >= cells;
        }
    }
}
