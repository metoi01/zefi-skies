using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Visual;
using Bendrunner.Render;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Variety
{
    /// <summary>
    /// Vagon gorsel kareleri ve butce olcumu (gercek Level sahnesi, GPU'lu). Oyuncu/kamera vagonla etkilesmez:
    /// vagonlar ObstacleFactory ile kodla, oyuncunun onune yerlestirilir (orta seritte 24 m, sol ve sag seritte 17 m; ekranda 3),
    /// Pufo ve oyun nesneleri gizlenir (cilpak kare). Ciktilar BENDRUNNER_SHOTS altina (docs/art/captures/subway/wagon/ icine
    /// kopyalanir): wagon_{biyom}_{ad}_{phone|desktop}.png, Pufo'lu kareler (_pufo_approach, _pufo_deck) ve vagon-Block
    /// karsilastirmasi (_vs_block). Butce: donuk karede 3 vagonu kare kare ac/kapa (Draw Calls, Batches,
    /// SetPass, Vertices farki), wagon-budget.txt ve [WAGON-BUDGET] satirlari. Grafikli:
    /// -testFilter Bendrunner.Tests.Variety.WagonCaptureTests
    /// </summary>
    [Explicit("Grafikli ekran karesi ve butce olcumu; yalniz elle/filtreyle")]
    [Category("Capture")]
    public class WagonCaptureTests
    {
        private static readonly string[] Slugs = { "sabah", "nane", "gun_batimi", "alacakaranlik", "gece" };
        private System.Func<bool> _net;
        private readonly List<GameObject> _made = new List<GameObject>();

        public static string OutputDir
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
                return string.IsNullOrEmpty(e) ? Application.temporaryCachePath : e;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_net != null) CollisionDetection.CheckInvincible -= _net;
            foreach (GameObject go in _made) if (go != null) Object.Destroy(go);
            _made.Clear();
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            yield return UnloadAll();
        }

        private GameWiring _wiring;

        private IEnumerator Setup()
        {
            Directory.CreateDirectory(OutputDir);
            Time.captureDeltaTime = Dt;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            GameWiring w = FindWiring();
            UseMemorySave(w.Ui);
            _net = () => true;
            CollisionDetection.CheckInvincible += _net;
            yield return Frames(30);
            w.enabled = false;
            if (w.Shield != null) w.Shield.gameObject.SetActive(false);
            if (w.Fever != null) w.Fever.enabled = false;
            w.Sky.Fever01 = 0f;
            w.Clouds.Fever01 = 0f;
            _wiring = w;
        }

        private static IEnumerator GoTo(GameWiring w, CharacterController cc, float distance)
        {
            Vector3 p = w.Player.player.transform.position;
            cc.enabled = false;
            w.Player.player.transform.position = new Vector3(0f, p.y, 4f + distance);
            cc.enabled = true;
            w.Theme.Distance = distance;
            yield return null;
        }

        // Oyuncunun onune 3 vagon: yanlarda (sol 17 m, sag 17 m) kamerayla ayni yanda ic yuzleri gorunur, ortada 24 m (ogretici) rampasi.
        private List<GameObject> PlaceWagons(GameWiring w, int biome)
        {
            float pz = w.Player.player.transform.position.z;
            var list = new List<GameObject>();
            var specs = new[]
            {
                new { lane = 0, z = 4f, len = 17f },
                new { lane = 2, z = 9f, len = 17f },
                new { lane = 1, z = 19f, len = 24f }
            };
            foreach (var s in specs)
            {
                GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, biome);
                ObstacleFactory.SetWagon(go, s.len, ObstacleFlags.RampFront);
                go.transform.position = new Vector3(WorldLayout.LaneX(s.lane), 0f, pz + s.z);
                _made.Add(go);
                list.Add(go);
            }
            return list;
        }

        // Tek vagon (MVP duzeni: yalniz ORTA seritte, yan seritler bos). zRel: oyuncunun z'sine gore vagon basi.
        private GameObject PlaceWagon(GameWiring w, int biome, int lane, float zRel, float length, byte flags = ObstacleFlags.RampFront)
        {
            float pz = w.Player.player.transform.position.z;
            GameObject go = ObstacleFactory.Create(ObstacleKind.Wagon, biome);
            ObstacleFactory.SetWagon(go, length, flags);
            go.transform.position = new Vector3(WorldLayout.LaneX(lane), 0f, pz + zRel);
            _made.Add(go);
            return go;
        }

        // Hemen kaldir: Object.Destroy kare sonunu bekler; ayni karede alinan sonraki karede eski vagon hala cizilirdi (vagon-Block
        // karelerinde Pufo, onceki karenin guvertesinin icinde kaliyordu).
        private void RemoveNow(GameObject go)
        {
            if (go == null) return;
            _made.Remove(go);
            go.SetActive(false);
            Object.Destroy(go);
        }

        private static List<GameObject> HideGameplay(GameWiring w, bool hidePufo = true)
        {
            var hidden = new List<GameObject>();
            foreach (WorldStreamer.ActiveChunk c in w.World.ActiveChunks)
                foreach (List<GameObject> list in new[] { c.Obstacles, c.Pads, c.Coins, c.PowerUps })
                    foreach (GameObject go in list)
                        if (go.activeSelf) { go.SetActive(false); hidden.Add(go); }
            if (hidePufo && w.Pufo != null && w.Pufo.gameObject.activeSelf) { w.Pufo.gameObject.SetActive(false); hidden.Add(w.Pufo.gameObject); }
            return hidden;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator CaptureWagons_FiveBiomes_PhoneAndDesktop_AndMeasureBudget()
        {
            yield return Setup();
            GameWiring w = _wiring;
            var cc = w.Player.player.GetComponent<CharacterController>();
            var budget = new StringBuilder();
            budget.AppendLine("biyom | vagon (kose toplami) | draw call farki | batches farki | setpass farki | kose farki (3 vagon acik - kapali, donuk kare, 40 kare)");
            var names = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Vertices Count" };
            var recs = new ProfilerRecorder[names.Length];
            for (int k = 0; k < names.Length; k++) recs[k] = ProfilerRecorder.StartNew(ProfilerCategory.Render, names[k]);
            try
            {
                int[][] sizes = { new[] { 390, 844 }, new[] { 1280, 720 } };
                string[] tags = { "phone", "desktop" };
                for (int d = 0; d < 2; d++)
                {
                    int W = sizes[d][0], H = sizes[d][1];
                    w.Pixel.Rebuild(W, H);
                    w.Pixel.enabled = false;
                    w.Sky.InternalResolution = new Vector2Int(w.Pixel.Grid.InternalWidth, w.Pixel.Grid.InternalHeight);
                    yield return GoTo(w, cc, 0f);
                    w.World.Begin(w.World.Seed);
                    yield return Frames(5);
                    for (int b = 0; b < ZoneRules.BiomeCount; b++)
                    {
                        yield return GoTo(w, cc, ThemeTuning.MetersPerTheme * b + 120f);
                        yield return Frames(240);
                        List<GameObject> hidden = HideGameplay(w);
                        List<GameObject> wagons = PlaceWagons(w, b);
                        Color32[] frame = Save(w.Pixel, W, H, "wagon_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        if (d == 0)
                        {
                            // Yalniz govde yani (rampa ve yanaklar haric): sol seritteki vagonun sag yan yuzunde, rampa bittikten 1-5 m sonraki
                            // noktalar (panel ortasi, y 1,5) ekrana izdusurulur; o satirda noktayi iceren ardisik vagon pikseli sayilir.
                            GameObject left = wagons[0];
                            int run = 0;
                            for (float dz = 1f; dz <= 5f; dz += 1f)
                            {
                                Vector3 pt = left.transform.position + new Vector3(WagonFactory.HalfWidth, 1.5f, WagonFactory.RampLength + dz);
                                int px, row;
                                if (ToPng(w.Pixel, W, H, pt, out px, out row)) run = Mathf.Max(run, SideRunAt(frame, W, H, row, px, b));
                            }
                            Debug.Log("[WAGON-SIDE] " + Slugs[b] + " telefon govde yani (z > 6) " + run + " px");
                            // Tasarim hedefi >= 36 px; esik 34: kare dithering'i 1-2 piksel oynatir, pay birakilir.
                            Assert.GreaterOrEqual(run, 34, Slugs[b] + ": telefonda govde yani >= 34 px (hedef 36)");
                        }

                        if (d == 0)
                        {
                            // Butce (telefon, donuk kare): 3 vagonu kare kare ac/kapa.
                            int verts = 0, visible = 0;
                            foreach (GameObject g in wagons) verts += g.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                            Time.timeScale = 0f;
                            yield return null;
                            yield return null;
                            foreach (GameObject g in wagons) if (g.GetComponent<MeshRenderer>().isVisible) visible++;
                            var diff = new double[names.Length];
                            yield return Toggle(recs, on => { foreach (GameObject g in wagons) g.SetActive(on); }, diff);
                            // A/B: vagonlar ayri render kuyruguna (2001) alinirsa ardisik cizilip tek toplu cizime girer mi?
                            Material shared = wagons[0].GetComponent<MeshRenderer>().sharedMaterial;
                            var qMat = new Material(shared) { name = "WagonQueueAB", renderQueue = 2001 };
                            foreach (GameObject g in wagons) g.GetComponent<MeshRenderer>().sharedMaterial = qMat;
                            var diffQ = new double[names.Length];
                            yield return Toggle(recs, on => { foreach (GameObject g in wagons) g.SetActive(on); }, diffQ);
                            foreach (GameObject g in wagons) g.GetComponent<MeshRenderer>().sharedMaterial = shared;
                            Object.Destroy(qMat);
                            Time.timeScale = 1f;
                            var inv = System.Globalization.CultureInfo.InvariantCulture;
                            string line = b + " | " + verts + " (gorunur renderer " + visible + "/3) | " + diff[0].ToString("+0.0;-0.0;0.0", inv) + " | "
                                + diff[1].ToString("+0.0;-0.0;0.0", inv) + " | " + diff[2].ToString("+0.0;-0.0;0.0", inv) + " | " + diff[3].ToString("+0;-0;0", inv)
                                + " | A/B kuyruk 2001: draw call " + diffQ[0].ToString("+0.0;-0.0;0.0", inv) + ", setpass " + diffQ[2].ToString("+0.0;-0.0;0.0", inv);
                            budget.AppendLine(line);
                            Debug.Log("[WAGON-BUDGET] " + line);
                            Assert.AreEqual(3, visible, "butce olcumunde 3 vagon ekranda (biyom " + b + ")");
                        }

                        foreach (GameObject g in wagons) { _made.Remove(g); Object.Destroy(g); }
                        foreach (GameObject g in hidden) if (g != null) g.SetActive(true);
                        yield return null;

                        // MVP duzeni, Pufo'lu kareler: yalniz orta seritte 24 m vagon (6 m rampa + 18 m guverte + rampasiz uc), yan seritler bos.
                        // Kamera/oyuncu zemini (Ground) bagli degil: Pufo transformu elle guverte yuksekligine konur
                        // (gorsel amacli) ve kamera DeckTopY kadar kaldirilir (CameraFollow.SurfaceY'nin hedefi).
                        List<GameObject> hiddenP = HideGameplay(w, false);
                        float groundY = w.Player.player.transform.position.y;
                        GameObject solo = PlaceWagon(w, b, 1, 7f, 24f);
                        Save(w.Pixel, W, H, "wagon_" + b + "_" + Slugs[b] + "_pufo_approach_" + tags[d]);
                        RemoveNow(solo);

                        solo = PlaceWagon(w, b, 1, -9f, 24f); // rampa -9..-3, guverte -3..+15: Pufo guvertede
                        Transform cam = w.Pixel.TargetCamera.transform;
                        Vector3 camPos = cam.position;
                        Vector3 pp = w.Player.player.transform.position;
                        cc.enabled = false;
                        w.Player.player.transform.position = new Vector3(pp.x, WagonFactory.TopY, pp.z);
                        cc.enabled = true;
                        cam.position = camPos + new Vector3(0f, WagonFactory.TopY, 0f);
                        Save(w.Pixel, W, H, "wagon_" + b + "_" + Slugs[b] + "_pufo_deck_" + tags[d]);
                        cam.position = camPos;
                        cc.enabled = false;
                        w.Player.player.transform.position = new Vector3(pp.x, groundY, pp.z);
                        cc.enabled = true;
                        RemoveNow(solo);
                        // Vagon-Block karsilastirmasi: sag seritte vagon, sol seritte vagon govdesinin yaninda Block (ikisi de carpilir yan
                        // yuz; vagonun ustu basilir yesil, Block'un ustu engel). Pufo orta seritte.
                        solo = PlaceWagon(w, b, 2, 8f, 24f);
                        GameObject block = ObstacleFactory.Create(ObstacleKind.Block, b);
                        block.transform.position = new Vector3(WorldLayout.LaneX(0), 0f, w.Player.player.transform.position.z + 18f);
                        _made.Add(block);
                        Save(w.Pixel, W, H, "wagon_" + b + "_" + Slugs[b] + "_vs_block_" + tags[d]);
                        RemoveNow(solo);
                        RemoveNow(block);

                        // Yan seritte vagon oyuncunun yanindan gecer: govde yani, pencereler, kusak ve boji tekerlekleri Pufo'nun yaninda.
                        solo = PlaceWagon(w, b, 0, -8f, 24f); // rampa -8..-2, govde -2..+16
                        Save(w.Pixel, W, H, "wagon_side_pass_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        RemoveNow(solo);

                        // Oyuncu sol seritteyken orta seritteki vagonun govdesi: kamera CameraFollow'un x izleme payi (SceneBuilder.CameraFollowX = 0,75) kadar kayar.
                        solo = PlaceWagon(w, b, 1, -4f, 24f); // rampa -4..+2, govde +2..+20
                        cc.enabled = false;
                        w.Player.player.transform.position = new Vector3(WorldLayout.LaneX(0), groundY, pp.z);
                        cc.enabled = true;
                        cam.position = camPos + new Vector3(WorldLayout.LaneX(0) * 0.75f, 0f, 0f);
                        Save(w.Pixel, W, H, "wagon_mid_body_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        cam.position = camPos;
                        cc.enabled = false;
                        w.Player.player.transform.position = new Vector3(pp.x, groundY, pp.z);
                        cc.enabled = true;
                        RemoveNow(solo);

                        // Rampasiz uc (arka uc ile ayni mesh parcasi): tampon ve kavrama. Ileri bakan oyun kamerasi gercek arka ucu hic gormez;
                        // ayni uc rampasiz bir vagonun onunde kameraya doner.
                        solo = PlaceWagon(w, b, 2, 6f, 17f, 0);
                        Save(w.Pixel, W, H, "wagon_rear_" + b + "_" + Slugs[b] + "_" + tags[d]);
                        RemoveNow(solo);
                        foreach (GameObject g in hiddenP) if (g != null) g.SetActive(true);
                        yield return null;
                    }
                }
            }
            finally
            {
                foreach (ProfilerRecorder r in recs) r.Dispose();
            }
            File.WriteAllText(Path.Combine(OutputDir, "wagon-budget.txt"), budget.ToString());
            Debug.Log("[WAGON-BUDGET]\n" + budget);
        }

        // Kare kare ac/kapa: (acik ortalama - kapali ortalama). Dunya donuk (timeScale 0).
        private static IEnumerator Toggle(ProfilerRecorder[] recs, System.Action<bool> set, double[] diff)
        {
            var on = new double[recs.Length];
            var off = new double[recs.Length];
            int nOn = 0, nOff = 0;
            bool state = true;
            set(true);
            yield return null;
            yield return null;
            for (int i = 0; i < 40; i++)
            {
                for (int k = 0; k < recs.Length; k++)
                {
                    double v = recs[k].LastValue;
                    if (state) on[k] += v; else off[k] += v;
                }
                if (state) nOn++; else nOff++;
                state = !state;
                set(state);
                yield return null;
            }
            set(true);
            yield return null;
            for (int k = 0; k < recs.Length; k++) diff[k] = on[k] / nOn - off[k] / nOff;
        }

        // PixelRenderer ile ayni yerlesim: yatay ekranda ortalanmis 9:16 cerceve, tamsayi olcek, yanlar Palette.SkyTop.
        private static Color32[] Save(PixelRenderer pixel, int W, int H, string name)
        {
            Camera cam = pixel.TargetCamera;
            RenderTexture rt = pixel.Texture;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            small.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            small.Apply();
            RenderTexture.active = prev;

            Color32[] src = small.GetPixels32();
            // Adacayi (Palette.Accent) payi: ekran piksellerinin en cok %6'si, RGB uzakligi <= 30 (BiomeCaptureTests ile ayni olcut).
            int sageCount = 0;
            Color32 accent = Palette.Accent;
            for (int i = 0; i < src.Length; i++)
            {
                int dr = src[i].r - accent.r, dg = src[i].g - accent.g, db = src[i].b - accent.b;
                if (dr * dr + dg * dg + db * db <= 30 * 30) sageCount++;
            }
            float sageShare = sageCount / (float)src.Length;
            Debug.Log("[WAGON-SAGE] " + name + " adacayi payi " + (sageShare * 100f).ToString("0.00") + " %");
            Assert.LessOrEqual(sageShare, 0.06f, name + ": adacayi payi <= %6");
            var dst = new Color32[W * H];
            RectInt vp = pixel.Grid.Viewport;
            int scale = pixel.Grid.Scale;
            Color32 side = Palette.SkyTop;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int sx = (x - vp.x) / scale, sy = (y - vp.y) / scale;
                    if (x < vp.x || y < vp.y || sx >= rt.width || sy >= rt.height)
                    {
                        dst[y * W + x] = new Color32(side.r, side.g, side.b, 255);
                        continue;
                    }
                    Color32 c = src[sy * rt.width + sx];
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(big);
            return dst;
        }

        // Dunya noktasinin kaydedilen PNG'deki yeri (Save ile ayni yerlesim: ic doku, tamsayi olcek, ortalanmis cerceve; satir ustten).
        private static bool ToPng(PixelRenderer pixel, int W, int H, Vector3 world, out int px, out int row)
        {
            Vector3 vp = pixel.TargetCamera.WorldToViewportPoint(world);
            RenderTexture rt = pixel.Texture;
            RectInt v = pixel.Grid.Viewport;
            int scale = pixel.Grid.Scale;
            px = v.x + Mathf.FloorToInt(vp.x * rt.width) * scale + scale / 2;
            int y = v.y + Mathf.FloorToInt(vp.y * rt.height) * scale + scale / 2;
            row = H - 1 - y;
            return vp.z > 0f && px >= 0 && px < W && row >= 0 && row < H;
        }

        // PNG satirinda (ustten) px sutununu iceren ardisik "vagon yani" piksel sayisi: govde boyasi, pencere, koyu esik/tekerlek
        // (PixelToon golge bantlari: isik, ShadeMid ve ShadeDark carpanlari; RGB uzakligi <= 28). px vagon pikseli degilse 0.
        private static int SideRunAt(Color32[] frame, int W, int H, int pngRow, int px, int biome)
        {
            int ty = H - 1 - pngRow;
            int start = -1;
            foreach (int dx in new[] { 0, -1, 1, -2, 2, -3, 3 }) // izdusum yuvarlamasi: yuzun kenarina dusen nokta icin +-3 px
            {
                int x = px + dx;
                if (x >= 0 && x < W && IsSidePixel(frame[ty * W + x], biome)) { start = x; break; }
            }
            if (start < 0) return 0;
            int x0 = start, x1 = start;
            while (x0 > 0 && IsSidePixel(frame[ty * W + x0 - 1], biome)) x0--;
            while (x1 < W - 1 && IsSidePixel(frame[ty * W + x1 + 1], biome)) x1++;
            return x1 - x0 + 1;
        }

        private static bool IsSidePixel(Color32 c, int biome)
        {
            WagonFactory.Livery l = WagonFactory.LiveryFor(biome);
            Color32[] family = { l.Body, l.Window, Palette.ObstacleDark, Palette.Shadow, Palette.Ink };
            Vector3[] shades = { Vector3.one, new Vector3(WorldShade.Mid.r, WorldShade.Mid.g, WorldShade.Mid.b), new Vector3(WorldShade.Dark.r, WorldShade.Dark.g, WorldShade.Dark.b) };
            foreach (Color32 f in family)
                foreach (Vector3 k in shades)
                {
                    float dr = c.r - f.r * k.x, dg = c.g - f.g * k.y, db = c.b - f.b * k.z;
                    if (dr * dr + dg * dg + db * db <= 28f * 28f) return true;
                }
            return false;
        }
    }
}
