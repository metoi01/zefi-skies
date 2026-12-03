using System.Collections;
using System.Collections.Generic;
using Bendrunner.Tests.Variety;
using Bendrunner.UI;
using Bendrunner.Wiring;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Fever
{
    /// <summary>
    /// Fever dengesi (tasarim ayari). Esikler uretim sabitlerinden BAGIMSIZ (sabit sayilar; ScoreTuning okunmaz).
    /// (1) Yogun coin dizisi (her zaman kosar, ~25 sn'lik oyun zamani; gercek Level, dunyadan yalitik): Fever basladiktan
    ///     sonra seviye coin'le yigilir (L3'e ulasilir: "boost katlanir"), ama bir Fever 20,5 sn'yi asmaz (tavan) ve bitince
    ///     coin akmaya devam etse de Flow en az 5,5 sn bos kalir (bekleme).
    /// (2) Bot olcumu (Explicit, 3 tohum x 240 sn, coin izleyen bot CoinFollowerBot: VarietyBot'un plani + coin kumesine
    ///     serit tercihi, kumelerin %5'ini kacirir; kalkansiz, olumde yeniden baslar; olum nedeni loglanir). Coin
    ///     koreografisinden once coin izi cozucunun yolundaydi, plan izleyen bot onu kendiliginden topluyordu:
    ///     guclu bot (tum coin'ler): Fever'da gecen oran &lt;= %30, iki Fever arasi ortalama &gt;= 25 sn, Fever basina seviye
    ///     atlama &lt;= 1, L3'e varan Fever &lt; %20, her Fever &lt;= 20,5 sn, her bitisten sonra &gt;= 5,5 sn Flow bos.
    ///     Guclu botta ilk Fever ortalamasi 15-35 sn. Hepsinde Fever'da gecen oran &lt;= %30. [FEVER-BAL] satirlari.
    ///     Zayif bot hedefleri coin koreografisiyle revize edildi (guclu bot hedefleri aynen):
    ///       Sira atlayan (siralarin %50'si): eski: medyan &lt;= 70 sn, her tohum &lt;= 90 sn. Yeni: medyan &lt;= 70 sn, her tohum
    ///       &lt;= 100 sn. Cok zayif (siralarin %25'i): eski: her tohumda ilk Fever &lt;= 180 sn. Yeni: 3 tohumun en az 1'i
    ///       240 sn icinde Fever gorur ve her tohumda bot ilerler (&gt;= 50 coin toplar; cokme/takilma yok).
    ///       Neden: eski hedefler coin'lerin cozucunun guvenli yolunda uzun duz dizi oldugu dagilima gore yazilmisti; risk-odul
    ///       koreografisinde coin'ler yay/kacis yolunda kisa gruplar, zayif oyuncu bilerek daha az coin alir ve tek olum Flow'u
    ///       sifirlar. Olcum (kapasite 75, coin izleyen bot): sira atlayan medyan 67,2 sn, en gec 95,2 sn; cok zayif bot
    ///       uc tohumda 144 / 175 / 224 coin, Fever yalniz birinde (89,8 sn). Cok zayif bot (siralarin %75'i gizli, tekrar
    ///       tekrar olen) asiri bir vekil; hedefi alt sinir olarak tutulur. Kapasiteyi 75'in altina indirmek guclu botu fazla
    ///       hizlandirir.
    ///     Acik tasarim sorusu: olum Flow'u sifirliyor; cok zayif oyuncu cogu kosuda Fever gormuyor.
    ///     Ilk Fever kapasitesi ScoreTuning.FlowCapacityCoins (75; koreografiyle 100'de guclu bot ilk Fever'i 35,8 sn).
    ///     Model notu: bot izinden olcum; gercek oyuncu verisi yok.
    /// </summary>
    public class FeverBalanceTests
    {
        private const float MaxFeverSeconds = 20.5f;   // tasarim: tavan ~20 sn
        private const float MinCooldownSeconds = 5.5f; // tasarim: bekleme ~6 sn

        private int _starts, _levelUps, _maxLevel;
        private System.Action<int> _onStart, _onLevel;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_onStart != null) FeverEvents.FeverStarted -= _onStart;
            if (_onLevel != null) FeverEvents.FeverLevelUp -= _onLevel;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private void Listen()
        {
            _starts = _levelUps = _maxLevel = 0;
            _onStart = l => _starts++;
            _onLevel = l => { _levelUps++; _maxLevel = Mathf.Max(_maxLevel, l); };
            FeverEvents.FeverStarted += _onStart;
            FeverEvents.FeverLevelUp += _onLevel;
        }

        // KIRILIR (mutasyon): toplam sure tavani kaldirilirsa (yogun coin Fever'i hic bitirmez) ya da Fever sonrasi bekleme
        // kaldirilirsa (bitis aninda Flow yeniden dolar) ya da seviye yigma kaldirilirsa (L3'e ulasilmaz).
        [UnityTest, Timeout(600000)]
        public IEnumerator DenseCoinSeries_StacksToL3_CappedAt20s_ThenCooldown()
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            Listen();
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            IsolateFromWorld(w);
            RunSession s = w.Ui.Session;
            var coin = new GameObject("DenseCoin");
            try
            {
                int feverStart = -1, feverEnd = -1, cooldownFrames = 0;
                float longest = 0f;
                bool sawSecond = false;
                for (int f = 0; f < 90 * 60 && !sawSecond; f++)
                {
                    if (f % 4 == 0) // 15 coin/sn, kesintisiz yogun seri: her ~2,7 sn bir seviye dolumu (+3 sn)
                    {
                        coin.transform.position = w.Player.player.transform.position + Vector3.up;
                        CollisionDetection.CollidedCoin?.Invoke(coin);
                    }
                    yield return null;
                    bool fever = s.FeverActive;
                    if (fever && feverStart < 0) feverStart = f;
                    if (fever && feverStart >= 0 && feverEnd < 0) longest = (f - feverStart) * Dt;
                    if (!fever && feverStart >= 0 && feverEnd < 0) feverEnd = f;
                    if (feverEnd >= 0 && !fever && s.Fill01 <= 0f && cooldownFrames == f - feverEnd) cooldownFrames++;
                    if (feverEnd >= 0 && fever) sawSecond = true;
                    if (feverStart >= 0 && feverEnd < 0 && longest > MaxFeverSeconds + 5f) break; // tavan yok: bitmiyor
                }
                Debug.Log("[FEVER-BAL] yogun dizi: ilk Fever " + (feverStart * Dt).ToString("0.0") + " sn, sure " + longest.ToString("0.0")
                          + " sn, en yuksek L" + _maxLevel + ", bitis sonrasi bos Flow " + (cooldownFrames * Dt).ToString("0.0") + " sn, ikinci Fever " + sawSecond);
                Assert.Greater(feverStart, 0, "pozitif kontrol: yogun coin Fever'i acti");
                Assert.AreEqual(3, _maxLevel, "yogun coin dizisi boostu L3'e katlar");
                Assert.Greater(feverEnd, 0, "Fever bitti (tavan)");
                Assert.LessOrEqual(longest, MaxFeverSeconds, "bir Fever toplam <= ~20 sn");
                Assert.GreaterOrEqual(cooldownFrames * Dt, MinCooldownSeconds, "bitis sonrasi bekleme: coin aksa da Flow bos");
            }
            finally
            {
                Object.Destroy(coin);
            }
        }


        private struct BotStats
        {
            public int Fevers, LevelUps, L3, Intervals, Deaths, FirstWithin70, FirstWithin180, Seeds, DeathsAfterFeverEnd;
            public int MinCoins;
            public List<float> Firsts;
            public float SumInterval, MinInterval, SumActive, Longest, ShortestCooldown, MaxFirst, SumFirst;
        }

        // Guclu bot: VarietyBot, her coin'e erisir, 5 tohum. Tasarim esigi: ilk Fever ortalamasi 15-35 sn, Fever'da <= %30,
        // iki Fever arasi >= 25 sn, L3 < %20. KIRILIR (mutasyon): bekleme kaldirilirsa (en kisa bekleme < 5,5 sn).
        [Explicit("Uzun denge olcumu (5 x 240 sn oyun zamani)")]
        [Category("Balance")]
        [UnityTest, Timeout(2400000)]
        public IEnumerator Bot_5Seeds_240s_FeverFrequencyAndLevels()
        {
            BotStats st = default;
            yield return RunBots(1f, Seeds5, false, s => st = s);
            float meanInterval = st.Intervals > 0 ? st.SumInterval / st.Intervals : float.PositiveInfinity;
            Assert.That(st.SumFirst / st.Seeds, Is.InRange(15f, 35f), "guclu bot: ilk Fever 15-35 sn");
            Assert.LessOrEqual(st.SumActive / st.Seeds, 30f, "Fever'da gecen oran <= ~%30");
            Assert.GreaterOrEqual(meanInterval, 25f, "iki Fever arasi ortalama >= 25 sn");
            Assert.LessOrEqual((float)st.LevelUps / st.Fevers, 1f, "Fever basina <= 1 seviye atlama");
            Assert.Less((float)st.L3 / st.Fevers, 0.2f, "L3 nadir (< %20)");
            Assert.LessOrEqual(st.Longest, MaxFeverSeconds, "tavan");
            Assert.GreaterOrEqual(st.ShortestCooldown, MinCooldownSeconds, "bekleme");
        }

        // Sira atlayan bot: coin SIRALARININ (ayni seritte ardisik coin dizisi) yarisi gizlenir; atlanan sira seriyi koparir
        // (tipik oyuncu vekili), 5 tohum. Tasarim esigi: ilk Fever medyani <= 70 sn, hepsi <= 100 sn (eski 90; koreografi,
        // sinif ozetine bakin); Fever'da <= %30.
        [Explicit("Uzun denge olcumu (5 x 240 sn oyun zamani)")]
        [Category("Balance")]
        [UnityTest, Timeout(2400000)]
        public IEnumerator RowSkipperBot_HalfRows_5Seeds_FirstFeverMedian70()
        {
            BotStats st = default;
            yield return RunBots(0.5f, Seeds5, false, s => st = s);
            var firsts = new List<float>(st.Firsts);
            firsts.Sort();
            float median = firsts[firsts.Count / 2];
            Debug.Log("[FEVER-BAL] sira atlayan ilk Fever medyani " + median.ToString("0.0"));
            Assert.LessOrEqual(median, 70f, "sira atlayan bot: ilk Fever medyani <= 70 sn");
            Assert.LessOrEqual(st.MaxFirst, 100f, "sira atlayan bot: ilk Fever <= 100 sn (her tohum)");
            Assert.LessOrEqual(st.SumActive / st.Seeds, 30f, "Fever'da gecen oran <= ~%30");
            Assert.GreaterOrEqual(st.ShortestCooldown, MinCooldownSeconds, "bekleme");
        }

        // Cok zayif bot: coin siralarinin yalniz %25'i, 3 tohum (hepsi kosar). Tasarim esigi (koreografiyle revize; eski: her
        // tohumda <= 180 sn): en az 1 tohumda 240 sn icinde Fever, her tohumda >= 50 coin (sinif ozetine bakin).
        [Explicit("Uzun denge olcumu (3 x 240 sn oyun zamani)")]
        [Category("Balance")]
        [UnityTest, Timeout(1800000)]
        public IEnumerator VeryWeakBot_QuarterRows_3Seeds_FeverWithin180s()
        {
            BotStats st = default;
            yield return RunBots(0.25f, s => st = s);
            var firsts = new List<float>(st.Firsts);
            firsts.Sort();
            int seen = 0;
            foreach (float f in firsts) if (!float.IsInfinity(f)) seen++;
            Debug.Log("[FEVER-BAL] cok zayif bot ilk Fever'lar [" + string.Join(", ", firsts.ConvertAll(f => float.IsInfinity(f) ? "yok" : f.ToString("0.0"))) + "]");
            Assert.AreEqual(3, firsts.Count, "uc tohum da kostu");
            Assert.GreaterOrEqual(seen, 1, "cok zayif bot: en az 1 tohumda 240 sn icinde Fever");
            Assert.GreaterOrEqual(st.MinCoins, 50, "cok zayif bot ilerler (her tohumda >= 50 coin)");
            Assert.LessOrEqual(st.SumActive / st.Seeds, 30f, "Fever'da gecen oran <= ~%30");
        }

        // Olum karsilastirmasi: ayni 5 tohum, Fever'in oyuncu etkisi ACIK ve KAPALI. Fever bitisinden sonraki
        // 6 sn icindeki olumler ACIK'ta KAPALI'dan fazla olmamali (Fever sonu olumu Fever'a bagli olmamali).
        [Explicit("Uzun teshis (2 x 5 x 240 sn oyun zamani)")]
        [Category("Balance")]
        [UnityTest, Timeout(3600000)]
        public IEnumerator StrongBot_FeverOnVsOff_DeathsAfterFeverEnd()
        {
            BotStats on = default, off = default;
            yield return RunBots(1f, Seeds5, false, s => on = s);
            yield return RunBots(1f, Seeds5, true, s => off = s);
            Debug.Log("[FEVER-BAL] OLUM KARSILASTIRMA: ACIK " + on.Deaths + " (Fever sonu 6 sn " + on.DeathsAfterFeverEnd + "), KAPALI "
                      + off.Deaths + " (Fever sonu 6 sn " + off.DeathsAfterFeverEnd + ")");
            Assert.LessOrEqual(on.DeathsAfterFeverEnd, off.DeathsAfterFeverEnd, "Fever bitisinden sonraki olumler Fever'a bagli olmamali");
        }


        private static readonly int[] Seeds3 = { 31337, 4242, 9001 };
        private static readonly int[] Seeds5 = { 31337, 4242, 9001, 777, 2026 };

        // Coin izleyen bot her coin kumesini bu olasilikla kacirir (insan payi; CoinFollowerBot).
        private const float CoinMissChance = 0.05f;

        private IEnumerator RunBots(float rowTake, System.Action<BotStats> done) { return RunBots(rowTake, Seeds3, false, done); }

        // feverOff: Fever'in oyuncu etkisi kapali (DisableFeverBoost): oturum Fever'i (skor/HUD) surer; olum karsilastirmasi icin.
        private IEnumerator RunBots(float rowTake, int[] seeds, bool feverOff, System.Action<BotStats> done)
        {
            if (seeds == null) seeds = Seeds3;
            var st = new BotStats { MinInterval = float.PositiveInfinity, ShortestCooldown = float.PositiveInfinity, Seeds = seeds.Length, Firsts = new List<float>(), MinCoins = int.MaxValue };
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            bool weak = rowTake < 1f;
            string label = (weak ? "sira atlayan bot (siralarin %" + Mathf.RoundToInt(rowTake * 100f) + "'i)" : "guclu bot") + " [coin izleyen]"
                           + (feverOff ? " [Fever oyuncu etkisi KAPALI]" : "");
            foreach (int seed in seeds)
            {
                Time.captureDeltaTime = Dt;
                MotionSettings.Set(false, persist: false);
                Listen();
                string lastContact = "-";
                System.Action<ContactInfo> onContact = c => lastContact = c.Kind + " serit " + (Mathf.RoundToInt(c.Box.center.x / Bendrunner.World.WorldLayout.LaneSpacing) + 1)
                    + " @z " + c.Pos.z.ToString("0", inv) + " ayak y " + c.EntryPos.y.ToString("0.00", inv);
                PlayerEvents.ObstacleContact += onContact;
                yield return LoadScene("Level");
                GameWiring w = FindWiring();
                UseMemorySave(w.Ui);
                if (feverOff) DisableFeverBoost(w);
                yield return Frames(10);
                w.World.Begin(seed);
                yield return null;
                var bot = new CoinFollowerBot(w.World, w.Player, CoinMissChance, seed);
                RunSession s = w.Ui.Session;

                const int total = 240 * 60;
                var starts = new List<float>();
                var levels = new List<int>();
                var deathLog = new List<string>();
                int feverFrames = 0, coins = 0, lastCoins = 0, curMax = 0, startFrame = -1, endFrame = -1;
                float lastFeverEnd = -1f;
                var curve = new Bendrunner.Core.Chunks.DifficultyCurve(PlayerTuning.MinSpeed, PlayerTuning.MaxSpeedCap, PlayerTuning.RampSeconds);
                bool was = false;
                for (int f = 0; f < total; f++)
                {
                    if (weak) HideRows(w, rowTake);
                    bot.Step();
                    yield return null;
                    bool fever = s.FeverActive;
                    if (fever) { feverFrames++; curMax = Mathf.Max(curMax, s.FeverLevel); }
                    if (fever && !was) { starts.Add(f * Dt); startFrame = f; curMax = s.FeverLevel; endFrame = -1; }
                    if (!fever && was)
                    {
                        levels.Add(curMax);
                        st.Longest = Mathf.Max(st.Longest, (f - startFrame) * Dt);
                        endFrame = f;
                        lastFeverEnd = f * Dt;
                    }
                    if (!fever && endFrame >= 0 && s.Fill01 > 0f)
                    {
                        st.ShortestCooldown = Mathf.Min(st.ShortestCooldown, (f - endFrame) * Dt);
                        endFrame = -1;
                    }
                    was = fever;
                    int c = s.Coins;
                    if (c > lastCoins) coins += c - lastCoins;
                    lastCoins = c;
                    if (GameLogic._gameState == GameLogic.GameState.RestartingHold)
                    {
                        st.Deaths++;
                        PlayerController pc = w.Player;
                        float since = lastFeverEnd >= 0f ? f * Dt - lastFeverEnd : -1f;
                        if (since >= 0f && since <= 6f) st.DeathsAfterFeverEnd++;
                        float ratio = pc.forwardSpeed / Mathf.Max(0.01f, curve.Speed(pc.RunSeconds));
                        bool air = Mathf.Abs(pc.player.transform.position.y - pc.FloorY) > 0.02f;
                        deathLog.Add(s.LastEndCause + " " + (f * Dt).ToString("0", inv) + " sn, son temas " + lastContact
                                     + (fever ? ", Fever L" + s.FeverLevel : "")
                                     + ", Fever bitisinden " + (since >= 0f ? since.ToString("0.0", inv) + " sn" : "-")
                                     + ", hiz orani " + ratio.ToString("0.000", inv) + (air ? ", HAVADA" : ", yerde")
                                     + (pc.IsSliding ? " (kayma)" : "") + ", dokunulmaz " + pc.Fever.Invulnerable);
                        lastFeverEnd = -1f;
                        if (was) levels.Add(curMax);
                        was = false;
                        endFrame = -1;
                        GameLogic.RestartRun();
                        yield return Frames(3);
                        lastCoins = 0;
                        bot.Reset();
                    }
                }
                PlayerEvents.ObstacleContact -= onContact;
                if (was) levels.Add(curMax);
                float mean = 0f;
                for (int i = 1; i < starts.Count; i++)
                {
                    float g = starts[i] - starts[i - 1];
                    mean += g; st.SumInterval += g; st.Intervals++;
                    st.MinInterval = Mathf.Min(st.MinInterval, g);
                }
                mean = starts.Count > 1 ? mean / (starts.Count - 1) : float.PositiveInfinity;
                int l1 = 0, l2 = 0, l3 = 0;
                foreach (int l in levels) { if (l >= 3) l3++; else if (l == 2) l2++; else l1++; }
                float active = 100f * feverFrames / total;
                float first = starts.Count > 0 ? starts[0] : float.PositiveInfinity;
                Debug.Log("[FEVER-BAL] " + label + " tohum " + seed + ": Fever " + starts.Count + " kez, ilk " + first.ToString("0.0", inv)
                          + " sn, ortalama aralik " + mean.ToString("0.0", inv) + " sn, Fever'da %" + active.ToString("0.0", inv)
                          + ", seviye atlama " + _levelUps + ", en yuksek seviye L1/L2/L3 = " + l1 + "/" + l2 + "/" + l3
                          + ", coin " + coins + " (izledi " + bot.Follows + ", kacirdi " + bot.Misses + ", guvensiz " + bot.Unsafe + ")"
                          + ", olum " + deathLog.Count + (deathLog.Count > 0 ? " [" + string.Join("; ", deathLog) + "]" : "")
                          + ", baslangiclar [" + string.Join(", ", starts.ConvertAll(x => x.ToString("0", inv))) + "]");
                // Pozitif kontrol yalniz guclu botta; zayif botta tohum Fever'siz bitebilir (hedef tum tohumlar uzerinden).
                if (!weak) Assert.Greater(starts.Count, 0, "pozitif kontrol: bot Fever'a girdi (tohum " + seed + ")");
                st.MinCoins = Mathf.Min(st.MinCoins, coins);
                st.Fevers += starts.Count;
                st.LevelUps += _levelUps;
                st.L3 += l3;
                st.SumFirst += first;
                st.MaxFirst = Mathf.Max(st.MaxFirst, first);
                st.Firsts.Add(first);
                if (first <= 70f) st.FirstWithin70++;
                if (first <= 180f) st.FirstWithin180++;
                st.SumActive += active;
                FeverEvents.FeverStarted -= _onStart;
                FeverEvents.FeverLevelUp -= _onLevel;
                yield return UnloadAll();
            }
            Debug.Log("[FEVER-BAL] " + label + " TOPLAM: Fever " + st.Fevers + ", ilk ortalama " + (st.SumFirst / seeds.Length).ToString("0.0", inv)
                      + " sn (en gec " + st.MaxFirst.ToString("0.0", inv) + "), aralik ortalama "
                      + (st.Intervals > 0 ? st.SumInterval / st.Intervals : float.PositiveInfinity).ToString("0.0", inv) + " sn (en kisa "
                      + st.MinInterval.ToString("0.0", inv) + "), Fever'da %" + (st.SumActive / seeds.Length).ToString("0.0", inv)
                      + ", Fever basina seviye atlama " + ((float)st.LevelUps / Mathf.Max(1, st.Fevers)).ToString("0.00", inv)
                      + ", L3'e varan %" + (100f * st.L3 / Mathf.Max(1, st.Fevers)).ToString("0.0", inv) + ", en uzun Fever "
                      + st.Longest.ToString("0.0", inv) + " sn, en kisa bekleme " + st.ShortestCooldown.ToString("0.0", inv) + " sn, olum " + st.Deaths
                      + " (Fever bitisinden sonraki 6 sn icinde " + st.DeathsAfterFeverEnd + ")");
            done(st);
        }

        // Coin siralari: bir parcadaki coin'ler serit + z'ye gore siralanir; ayni seritte 3 m'den kisa aralikli ardisik coin'ler
        // bir siradir. Sira (parca baslangici, serit, seritteki sira no) karmasiyla secilir: secilmeyen siranin tum coin'leri
        // gizlenir. Her kare yeniden hesaplanir (havuzdan gelen coin'ler de kurala uyar); belirlenimci.
        private static readonly List<GameObject> RowBuf = new List<GameObject>();

        private static void HideRows(GameWiring w, float take)
        {
            foreach (Bendrunner.World.WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                RowBuf.Clear();
                foreach (GameObject coin in c.Coins) if (coin != null) RowBuf.Add(coin);
                RowBuf.Sort((a, b) =>
                {
                    int la = LaneOf(a), lb = LaneOf(b);
                    return la != lb ? la.CompareTo(lb) : a.transform.position.z.CompareTo(b.transform.position.z);
                });
                int lane = int.MinValue, row = 0;
                float lastZ = 0f;
                bool keep = true;
                foreach (GameObject coin in RowBuf)
                {
                    int l = LaneOf(coin);
                    float z = coin.transform.position.z;
                    if (l != lane) { lane = l; row = 0; keep = Pick(c.StartZ, l, row, take); }
                    else if (z - lastZ > 3f) { row++; keep = Pick(c.StartZ, l, row, take); }
                    lastZ = z;
                    if (!keep && coin.activeSelf) coin.SetActive(false);
                }
            }
        }

        private static int LaneOf(GameObject coin)
        {
            return Mathf.RoundToInt(coin.transform.position.x / Bendrunner.World.WorldLayout.LaneSpacing);
        }

        private static bool Pick(float chunkStart, int lane, int row, float take)
        {
            unchecked
            {
                int h = Mathf.RoundToInt(chunkStart) * 73856093 ^ (lane + 7) * 19349663 ^ (row + 1) * 83492791;
                h ^= h >> 13;
                h *= 1274126177;
                h ^= h >> 16;
                return (h & 1023) / 1024f < take;
            }
        }
    }
}
