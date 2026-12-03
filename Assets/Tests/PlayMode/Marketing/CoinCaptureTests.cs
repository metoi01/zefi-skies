using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Tests.Variety;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Marketing
{
    /// <summary>
    /// Coin koreografisi gorsel kaniti (gercek Level sahnesi, sabit tohum, betikli bot; [Explicit]): bolge 1 ve 2'de, onunde
    /// yay (y &gt; 1,8) ya da serit degisimi egrisi (serit merkezinden kaymis) coin'leri gorunurken 3 telefon karesi (390 x 844)
    /// ve 1 masaustu karesi (1280 x 720). Cikti: proje kokunde Logs/coin-captures/ (git disi).
    /// </summary>
    [Explicit("Grafikli kare uretir (gorsel kanit)")]
    [Category("Capture")]
    public class CoinCaptureTests
    {
        private const float Dt = MarketingRecorder.SimDt;
        private readonly List<MarketingRecorder> _recs = new List<MarketingRecorder>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (MarketingRecorder r in _recs)
            {
                r.Dispose();
                if (Directory.Exists(r.OutDir)) Directory.Delete(r.OutDir, true);
            }
            _recs.Clear();
            Time.captureDeltaTime = 0f;
            AudioListener.volume = 1f;
            InputManager.InjectJumpHeld(false);
            yield return UnloadAll();
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator ZoneOneAndTwo_CoinArcsAndCurves()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "coin-captures");
            Directory.CreateDirectory(dir);
            int written = 0;
            for (int zone = 1; zone <= 2; zone++)
            {
                int got = 0;
                for (int attempt = 0; attempt < 4 && got < 4; attempt++)
                {
                    int count = 0;
                    yield return Shoot(zone, 700 + 10 * zone + attempt, dir, got, n => count = n);
                    got = count;
                    if (got < 4) yield return TearDown();
                }
                Assert.GreaterOrEqual(got, 4, "bolge " + zone + ": yeterli kare yok");
                written += got;
                yield return TearDown();
            }
            Debug.Log("[COINKARE] " + written + " kare -> " + dir);
        }

        // Bolgeyi tohumla kurar; bot kosarken onde risk coin'i gorundukce kare alir (3 telefon, sonra 1 masaustu).
        private IEnumerator Shoot(int zone, int seed, string dir, int already, Action<int> done)
        {
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            AudioListener.volume = 0f;
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            w.World.PowerUpsEnabled = false;
            w.World.ForceZone = zone;
            float startMeters = (zone - 1) * ZoneRules.ZoneMeters + 40f;
            float runSeconds = zone == 1 ? 10f : 45f;
            w.World.StartMeters = startMeters;
            w.World.StartRunSeconds = runSeconds;
            w.Player.DebugSetRunSeconds(runSeconds);
            w.World.Begin(seed);
            MarketingRecorder phone = Recorder("coin_z" + zone + "_phone", 390, 844, w);
            var bot = new VarietyBot(w.World, w.Player);
            yield return null;
            if (startMeters > 0f) Bump(w, startMeters);
            yield return null;

            int shots = already, frame = 0, last = -999;
            MarketingRecorder rec = phone;
            while (shots < 4 && frame < 60 * 60)
            {
                if (GameLogic._gameState != GameLogic.GameState.Playing) break;
                bot.Step();
                bool want = frame > 90 && frame - last > 75 && RiskCoinsAhead(w) >= 3;
                rec.Every = want ? 1 : int.MaxValue;
                int before = rec.Captured;
                yield return rec.Frame();
                frame++;
                if (rec.Captured > before && want)
                {
                    string name = "zone" + zone + "_" + (shots < 3 ? "phone" + (shots + 1) : "desktop") + ".png";
                    ToPng(Path.Combine(rec.RawDir, "r" + (rec.Captured - 1).ToString("D5") + ".ppm"), Path.Combine(dir, name));
                    shots++;
                    last = frame;
                    if (shots == 3)
                    {
                        rec = Recorder("coin_z" + zone + "_desktop", 1280, 720, w);
                        rec.Every = int.MaxValue;
                        yield return rec.Frame(); // ilk kare (SimFrames 0) bos gecer
                    }
                }
            }
            Debug.Log("[COINKARE] bolge " + zone + " tohum " + seed + ": " + shots + " kare, kare sayisi " + frame + ", durum " + GameLogic._gameState);
            done(shots);
        }

        private MarketingRecorder Recorder(string name, int width, int height, GameWiring w)
        {
            var r = new MarketingRecorder(name, width, height);
            r.Attach(w.Pixel, w.Sky, w.Ui);
            _recs.Add(r);
            return r;
        }

        private static void Bump(GameWiring w, float meters)
        {
            RunSession s = w.Ui.Session;
            Func<float> prev = s.SpeedProvider;
            s.SpeedProvider = () => meters / Dt;
            s.Tick(Dt);
            s.SpeedProvider = prev;
        }

        // Oyuncunun 10-35 m onunde yay (y > 1,8, yerden) ya da serit merkezinden >= 0,6 m kaymis coin sayisi; kameranin
        // onunde (oyuncunun 7 m onune dek, kendi seridinde) coin varsa 0 (kareyi kapatmasin).
        private static int RiskCoinsAhead(GameWiring w)
        {
            Vector3 p = w.Player.player.transform.position;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (GameObject coin in c.Coins)
                {
                    if (coin == null || !coin.activeSelf) continue;
                    Vector3 q = coin.transform.position;
                    if (q.z > p.z - 1f && q.z < p.z + 7f && Mathf.Abs(q.x - p.x) < 2.5f) return 0;
                }
            int n = 0;
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
            {
                foreach (GameObject coin in c.Coins)
                {
                    if (coin == null || !coin.activeSelf) continue;
                    Vector3 q = coin.transform.position;
                    if (q.z < p.z + 10f || q.z > p.z + 35f) continue;
                    float lane = q.x / WorldLayout.LaneSpacing;
                    bool shifted = Mathf.Abs(lane - Mathf.Round(lane)) * WorldLayout.LaneSpacing >= 0.6f;
                    bool arc = q.y - c.Root.transform.position.y > 1.8f && GroundField.HeightAt(c.Meta.Decks, q.x, q.z - c.StartZ) < 1e-3f;
                    if (shifted || arc) n++;
                }
            }
            return n;
        }

        // PPM (P6) -> PNG.
        private static void ToPng(string ppm, string png)
        {
            byte[] b = File.ReadAllBytes(ppm);
            int pos = 0;
            string magic = Token(b, ref pos);
            int width = int.Parse(Token(b, ref pos)), height = int.Parse(Token(b, ref pos));
            Token(b, ref pos);
            pos++; // tek bosluk
            Assert.AreEqual("P6", magic);
            var t = new Texture2D(width, height, TextureFormat.RGB24, false);
            var px = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = pos + (y * width + x) * 3;
                    px[(height - 1 - y) * width + x] = new Color32(b[i], b[i + 1], b[i + 2], 255);
                }
            t.SetPixels32(px);
            File.WriteAllBytes(png, t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        private static string Token(byte[] b, ref int pos)
        {
            while (pos < b.Length && (b[pos] == 32 || b[pos] == 10 || b[pos] == 13 || b[pos] == 9)) pos++;
            int start = pos;
            while (pos < b.Length && !(b[pos] == 32 || b[pos] == 10 || b[pos] == 13 || b[pos] == 9)) pos++;
            return System.Text.Encoding.ASCII.GetString(b, start, pos - start);
        }
    }
}
