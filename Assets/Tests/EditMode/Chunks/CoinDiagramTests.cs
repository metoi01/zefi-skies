using System;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Ustten coin diyagrami (gorsel kanit; [Explicit], esik yok): her bolge icin 6 kalip, solda eski coin izi, sagda
    /// koreografi. Panel: ustte serit x mesafe izgarasi (engeller renkli kutu, coin'ler nokta), altta yandan gorunus
    /// (coin yuksekligi; ziplama yayi). Cikti: proje kokunde Logs/coin-diagrams/ (git disi).
    /// Renkler: Block koyu gri, Drop turuncu, MovingBlock mor (iki serit), Low yesil, High mavi, Gap siyah, Tunnel lacivert,
    /// SwingBar camgobegi, SpringPad sari, Ramp kahve (tam genislik), BoostPad altin, vagon kiremit (rampa acik);
    /// coin: yerde sari, havada (yay) kirmizi-turuncu, egilme cizgisi camgobegi, guvertede pembe.
    /// </summary>
    public partial class CoinChoreographyTests
    {
        private const int PxPerMeter = 14;
        private const int LanePx = 34;
        private const int SidePx = 70;
        private const int Margin = 10;

        [Test, Explicit("gorsel kanit")]
        public void Diagrams_OldVsNew_SixPatternsPerZone()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "coin-diagrams");
            Directory.CreateDirectory(dir);
            World oldW = Get(true), newW = Get(false);
            int written = 0;
            for (int z = 1; z <= Zones; z++)
            {
                List<int> picks = new List<int>();
                HashSet<string> seen = new HashSet<string>();
                List<Sample> list = newW.ByZone[z];
                for (int i = 0; i < list.Count && picks.Count < 6; i++)
                {
                    ChunkMeta m = list[i].Chunk;
                    if (m.Obstacles.Count == 0 || list[i].Coins.Count == 0) continue;
                    string key = string.Join("+", new List<string>(Bases(m)).ToArray());
                    if (seen.Add(key)) picks.Add(i);
                }
                float maxLen = 0f;
                foreach (int i in picks) maxLen = Math.Max(maxLen, list[i].Chunk.Length);
                int panelW = (int)(maxLen * PxPerMeter) + 2 * Margin, panelH = 3 * LanePx + SidePx + 3 * Margin;
                Texture2D sheet = NewTexture(2 * panelW + Margin, picks.Count * panelH, Color.white);
                for (int r = 0; r < picks.Count; r++)
                {
                    int i = picks[r];
                    Sample oldS = oldW.ByZone[z][i], newS = list[i];
                    Assert.AreEqual(oldS.Chunk.Id, newS.Chunk.Id, "eski ve yeni dunya ayni parcalari kurmali");
                    int y0 = (picks.Count - 1 - r) * panelH; // Texture2D y yukari; ilk kalip ustte
                    DrawPanel(sheet, 0, y0, panelW, panelH, oldS);
                    DrawPanel(sheet, panelW + Margin, y0, panelW, panelH, newS);
                    string id = string.Join("+", new List<string>(Bases(newS.Chunk)).ToArray());
                    Texture2D single = NewTexture(2 * panelW + Margin, panelH, Color.white);
                    DrawPanel(single, 0, 0, panelW, panelH, oldS);
                    DrawPanel(single, panelW + Margin, 0, panelW, panelH, newS);
                    File.WriteAllBytes(Path.Combine(dir, "zone" + z + "_" + (r + 1) + "_" + id + "_v" + newS.Speed.ToString("0") + ".png"), single.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(single);
                    written++;
                }
                File.WriteAllBytes(Path.Combine(dir, "zone" + z + "_compare.png"), sheet.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheet);
            }
            TestContext.Out.WriteLine("[DIYAGRAM] " + written + " kalip, klasor " + dir);
            Assert.Greater(written, 0);
        }

        private static Texture2D NewTexture(int w, int h, Color c)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGB24, false);
            Color[] px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            return t;
        }

        private static void DrawPanel(Texture2D t, int x0, int y0, int w, int h, Sample s)
        {
            ChunkMeta m = s.Chunk;
            int roadW = (int)(m.Length * PxPerMeter);
            int ox = x0 + Margin;
            int topY = y0 + h - Margin;                  // ust kenar (serit 0 ustte)
            int sideBase = y0 + Margin;                  // yandan gorunus tabani (y = 0)
            // Yol ve seritler.
            Rect(t, ox, topY - 3 * LanePx, roadW, 3 * LanePx, new Color(0.91f, 0.91f, 0.89f));
            for (int l = 1; l < 3; l++) Rect(t, ox, topY - l * LanePx, roadW, 1, new Color(0.75f, 0.75f, 0.72f));
            for (float zm = 0f; zm <= m.Length; zm += 5f) Rect(t, ox + (int)(zm * PxPerMeter), topY - 3 * LanePx - 4, 1, 4, Color.gray);
            // Yandan gorunus zemini ve 1 m cizgileri.
            Rect(t, ox, sideBase, roadW, 1, Color.gray);
            for (int ym = 1; ym <= 4; ym++) Rect(t, ox, sideBase + ym * SidePx / 5, roadW, 1, new Color(0.93f, 0.93f, 0.93f));

            foreach (ChunkObstacle o in m.Obstacles)
            {
                Color c = KindColor(o);
                int zx = ox + (int)(o.ZStart * PxPerMeter), zw = Math.Max(2, (int)((o.ZEnd - o.ZStart) * PxPerMeter));
                if (o.Kind == ObstacleKind.Ramp)
                {
                    Rect(t, zx, topY - 3 * LanePx, zw, 3 * LanePx, c);
                }
                else
                {
                    LaneBox(t, zx, zw, topY, o.Lane, c);
                    if (o.Kind == ObstacleKind.MovingBlock && o.ToLane != o.Lane) LaneBox(t, zx, zw, topY, o.ToLane, Color.Lerp(c, Color.white, 0.5f));
                    if (o.Kind == ObstacleKind.Wagon)
                        LaneBox(t, zx, (int)(PassabilityTuning.DeckRampMeters * PxPerMeter), topY, o.Lane, Color.Lerp(c, Color.white, 0.45f));
                }
                float bottom, top;
                Extent(o, out bottom, out top);
                if (top > bottom) Outline(t, zx, sideBase + (int)(bottom * SidePx / 5f), zw, Math.Max(2, (int)((top - bottom) * SidePx / 5f)), c);
            }
            foreach (CoinSpot c in s.Coins)
            {
                Color col = CoinColor(m, c);
                int cx = ox + (int)(c.Z * PxPerMeter);
                float lanePos = c.Lane + c.Shift;
                int cy = topY - (int)((lanePos + 0.5f) * LanePx);
                Disc(t, cx, cy, 4, col);
                Disc(t, cx, sideBase + (int)(c.Y * SidePx / 5f), 3, col);
            }
        }

        private static void Extent(ChunkObstacle o, out float bottom, out float top)
        {
            ObstacleKind k = o.Kind == ObstacleKind.SwingBar ? o.FinalKind : o.Kind;
            switch (k)
            {
                case ObstacleKind.Low: bottom = 0f; top = 0.8f; return;
                case ObstacleKind.High:
                case ObstacleKind.Tunnel: bottom = 1.2f; top = 2f; return;
                case ObstacleKind.Block:
                case ObstacleKind.Drop:
                case ObstacleKind.MovingBlock:
                case ObstacleKind.Wagon: bottom = 0f; top = 2.5f; return;
                default: bottom = 0f; top = 0f; return;
            }
        }

        private static Color KindColor(ChunkObstacle o)
        {
            switch (o.Kind)
            {
                case ObstacleKind.Block: return new Color(0.33f, 0.33f, 0.33f);
                case ObstacleKind.Drop: return new Color(0.88f, 0.44f, 0.12f);
                case ObstacleKind.MovingBlock: return new Color(0.5f, 0.25f, 0.75f);
                case ObstacleKind.Low: return new Color(0.23f, 0.6f, 0.23f);
                case ObstacleKind.High: return new Color(0.19f, 0.38f, 0.82f);
                case ObstacleKind.Gap: return new Color(0.07f, 0.07f, 0.07f);
                case ObstacleKind.Tunnel: return new Color(0.13f, 0.19f, 0.5f);
                case ObstacleKind.SwingBar: return new Color(0.12f, 0.63f, 0.63f);
                case ObstacleKind.SpringPad: return new Color(0.88f, 0.76f, 0.12f);
                case ObstacleKind.Ramp: return new Color(0.63f, 0.38f, 0.19f);
                case ObstacleKind.BoostPad: return new Color(0.94f, 0.69f, 0f);
                case ObstacleKind.Wagon: return new Color(0.69f, 0.25f, 0.25f);
                default: return Color.black;
            }
        }

        private static Color CoinColor(ChunkMeta m, CoinSpot c)
        {
            float ground = GroundField.HeightAt(m.Decks, c.X, c.Z);
            if (ground > 1e-3f) return new Color(0.9f, 0.2f, 0.7f);
            if (c.Y < 0.8f) return new Color(0f, 0.69f, 0.82f);
            if (c.Y > 1.3f) return new Color(1f, 0.3f, 0f);
            return new Color(0.95f, 0.76f, 0f);
        }

        private static void LaneBox(Texture2D t, int zx, int zw, int topY, int lane, Color c)
        {
            int half = (int)(PassabilityTuning.DeckHalfWidth / PassabilityTuning.LaneSpacing * LanePx);
            int cy = topY - (int)((lane + 0.5f) * LanePx);
            Rect(t, zx, cy - half, zw, 2 * half, c);
        }

        private static void Rect(Texture2D t, int x, int y, int w, int h, Color c)
        {
            for (int i = Math.Max(0, x); i < Math.Min(t.width, x + w); i++)
                for (int j = Math.Max(0, y); j < Math.Min(t.height, y + h); j++)
                    t.SetPixel(i, j, c);
        }

        private static void Outline(Texture2D t, int x, int y, int w, int h, Color c)
        {
            Rect(t, x, y, w, 1, c);
            Rect(t, x, y + h - 1, w, 1, c);
            Rect(t, x, y, 1, h, c);
            Rect(t, x + w - 1, y, 1, h, c);
        }

        private static void Disc(Texture2D t, int cx, int cy, int r, Color c)
        {
            for (int i = -r; i <= r; i++)
                for (int j = -r; j <= r; j++)
                    if (i * i + j * j <= r * r && cx + i >= 0 && cx + i < t.width && cy + j >= 0 && cy + j < t.height)
                        t.SetPixel(cx + i, cy + j, c);
        }
    }
}
