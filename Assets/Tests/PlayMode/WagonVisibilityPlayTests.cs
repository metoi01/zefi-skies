using System.Collections;
using System.Collections.Generic;
using System.IO;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Render;
using Bendrunner.Tests.Variety;
using Bendrunner.Core.Visual;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Bendrunner.Tests.Assembly.AssemblyTestUtil;

namespace Bendrunner.Tests.Wagon
{
    /// <summary>
    /// Vagon guvertede gorunur kalir: GERCEK Level sahnesi (GameWiring + NearClipCuller + CameraFollow, GPU'lu). Dunya bolge 2'den
    /// akar; VarietyBot vagon ogreticisinin onundeki son engele dek oynar, sonra test orta seride gecip rampadan guverteye cikar.
    /// Oyuncu rampada ve duz guvertedeyken her karede: vagon nesnesi aktif, Renderer acik, NearClipCuller gizlemiyor, Renderer
    /// sinir kutusu kamera frustum'unda ve oyuncunun 3 m onundeki guverte noktasi ekranda (yakin duzlemin onunde); Pufo govdesi de
    /// cizilir, frustum'da ve ayaginin ustunde.
    /// Hata (oyun ici gorulen): vagon uzun; kamera rampa basini gecince sinir kutusunun en yakin kosesi yakin duzlemin
    /// gerisine duser ve NearClipCuller butun vagonu gizlerdi (guvertede vagon "yok oluyordu").
    /// Mutasyon: NearClipCuller'daki vagon istisnasi kaldirilinca bu test kirmizi.
    /// 60 Hz'de guvertede telefon (390x844) karesi BENDRUNNER_SHOTS altina: wagon_visibility_deck_phone.png.
    /// </summary>
    public class WagonVisibilityPlayTests
    {
        private const int Seed = 4242;
        private GameWiring _w;
        private float _rampZ, _flatZ, _endZ;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            MotionSettings.Set(false, persist: false);
            yield return UnloadAll();
        }

        private PlayerController P => _w.Player;
        private Vector3 Pos => _w.Player.player.transform.position;
        private bool Playing => GameLogic._gameState == GameLogic.GameState.Playing;

        private void PinSpeed()
        {
            P.DebugSetRunSeconds(0f);
            P.SpeedFactor = 1f;
        }

        private IEnumerator Boot(int hz)
        {
            Time.captureDeltaTime = 1f / hz;
            MotionSettings.Set(false, persist: false);
            yield return LoadScene("Level");
            _w = FindWiring();
            UseMemorySave(_w.Ui);
            yield return Frames(10);
            Assert.IsTrue(_w.World.WagonsEnabled, "GameWiring vagon kaliplarini acti");
            _w.World.PowerUpsEnabled = false;
            _w.World.StartMeters = ZoneRules.ZoneMeters;
            PinSpeed();
            _w.World.Begin(Seed);
            yield return null;
        }

        private IEnumerator ApproachTutorial(VarietyBot bot)
        {
            bool found = false;
            for (int f = 0; f < 60000 && !found; f++)
            {
                PinSpeed();
                bot.Step();
                yield return null;
                Assert.IsTrue(Playing, "yaklasmada kosu bitmedi (bot " + bot.RecentActions + ")");
                foreach (WorldStreamer.ActiveChunk c in _w.World.ActiveChunks)
                {
                    if (c.Meta.Decks.Count == 0) continue;
                    Deck d = c.Meta.Decks[0];
                    _rampZ = c.StartZ + d.ZStart;
                    _flatZ = _rampZ + d.RampFrontLen;
                    _endZ = c.StartZ + d.ZEnd;
                    found = true;
                    break;
                }
                Assert.Less(Pos.z, 2000f, "ogretici 2000 m icinde gelmedi");
            }
            Assert.IsTrue(found, "ogretici parcasi bulundu");
        }

        private float LastHazardBeforeRamp()
        {
            float last = float.MinValue;
            foreach (WorldStreamer.ActiveChunk c in _w.World.ActiveChunks)
                foreach (ChunkObstacle o in c.Meta.Obstacles)
                {
                    if (o.Kind == ObstacleKind.Wagon) continue;
                    if (c.StartZ + o.ZStart < _rampZ) last = Mathf.Max(last, c.StartZ + o.ZEnd);
                }
            return last;
        }

        private GameObject FindWagon()
        {
            foreach (WorldStreamer.ActiveChunk c in _w.World.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                {
                    if (go == null) continue;
                    ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                    if (info != null && info.Kind == ObstacleKind.Wagon && Mathf.Abs(info.ZStart - _rampZ) < 0.05f) return go;
                }
            return null;
        }

        private void SteerTo(int lane)
        {
            if (P.LaneTarget == lane) return;
            InputManager.Inject(lane < P.LaneTarget ? InputCommand.LaneLeft : InputCommand.LaneRight);
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Wagon_StaysVisible_WhilePlayerOnRampAndDeck_AllRates()
        {
            foreach (int hz in new[] { 30, 60, 144 })
            {
                string tag = hz + " Hz";
                yield return Boot(hz);
                var bot = new VarietyBot(_w.World, P);
                yield return ApproachTutorial(bot);
                for (int f = 0; f < 60000 && Pos.z < LastHazardBeforeRamp() + PlayerTuning.Radius + 0.3f; f++)
                {
                    PinSpeed();
                    bot.Step();
                    yield return null;
                    Assert.IsTrue(Playing, tag + ": bot son engele dek kosu bitmedi");
                }

                NearClipCuller culler = Object.FindFirstObjectByType<NearClipCuller>();
                Assert.IsNotNull(culler, "NearClipCuller sahnede");
                Camera cam = _w.GameCamera;
                var planes = new Plane[6];
                int rampFrames = 0, deckFrames = 0, bad = 0;
                string firstBad = null;
                bool shot = hz != 60;
                for (int f = 0; f < 20000 && Pos.z < _endZ - 0.5f; f++)
                {
                    PinSpeed();
                    SteerTo(1);
                    yield return null;
                    Assert.IsTrue(Playing, tag + ": kosu bitmedi @z " + Pos.z.ToString("0.00"));
                    Vector3 p = Pos;
                    if (p.z < _rampZ + 1f) continue;
                    bool onDeck = p.z > _flatZ + 0.5f;
                    if (onDeck) deckFrames++; else rampFrames++;

                    GameObject wagon = FindWagon();
                    MeshRenderer r = wagon != null ? wagon.GetComponent<MeshRenderer>() : null;
                    GeometryUtility.CalculateFrustumPlanes(cam, planes);
                    Vector3 ahead = new Vector3(GroundField.LaneX(1), WagonFactory.TopY, Mathf.Min(p.z + 3f, _endZ - 0.1f));
                    Vector3 vp = cam.WorldToViewportPoint(ahead);
                    string why = null;
                    if (wagon == null || !wagon.activeInHierarchy) why = "vagon nesnesi aktif degil";
                    else if (!r.enabled) why = "Renderer kapali" + (culler.IsCullHidden(wagon) ? " (NearClipCuller gizledi)" : "");
                    else if (culler.IsCullHidden(wagon)) why = "NearClipCuller gizli sayiyor";
                    else if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) why = "sinir kutusu frustum disinda";
                    else if (vp.z <= cam.nearClipPlane || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) why = "onundeki guverte noktasi ekranda degil (vp " + vp + ")";
                    else why = PufoProblem(cam, planes);
                    if (why != null)
                    {
                        bad++;
                        if (firstBad == null)
                            firstBad = (onDeck ? "guverte" : "rampa") + " z+" + (p.z - _rampZ).ToString("0.00") + " y " + p.y.ToString("0.00") + ": " + why;
                    }

                    if (!shot && onDeck && p.z > _flatZ + 6f)
                    {
                        shot = true;
                        yield return Capture("wagon_visibility_deck_phone", 390, 844);
                    }
                }
                Debug.Log("[WAGON-VIS] " + tag + ": rampa " + rampFrames + " kare, guverte " + deckFrames + " kare, gorunmeyen " + bad + (firstBad != null ? " (ilk: " + firstBad + ")" : ""));
                Assert.Greater(deckFrames, hz, tag + ": guvertede en az 1 sn kosuldu");
                Assert.AreEqual(0, bad, tag + ": rampada ve guvertede vagon her karede gorunur; ilk hata " + firstBad);
                yield return UnloadAll();
            }
        }

        // Pufo rampada ve guvertede gorunur: govde renderer'lari acik, sinir kutusu frustum'da ve yakin duzlemin onunde, govde
        // merkezi vagonun ust yuzunun (ayak + 0,1 m) ustunde (guverteye gomulu degil).
        private string PufoProblem(Camera cam, Plane[] planes)
        {
            Renderer[] rs = _w.Pufo.GetComponentsInChildren<Renderer>();
            int shown = 0;
            Bounds all = new Bounds();
            foreach (Renderer r in rs)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.bounds.size.y < 0.3f) continue; // golge diski haric
                if (shown++ == 0) all = r.bounds; else all.Encapsulate(r.bounds);
            }
            if (shown == 0) return "Pufo govdesi cizilmiyor";
            if (!GeometryUtility.TestPlanesAABB(planes, all)) return "Pufo frustum disinda";
            if (NearClipCuller.MinDepth(all, cam.transform.position, cam.transform.forward) <= cam.nearClipPlane) return "Pufo yakin duzlemde";
            if (all.center.y < Pos.y + 0.1f) return "Pufo govdesi zeminin altinda (y " + all.center.y.ToString("0.00") + ", ayak " + Pos.y.ToString("0.00") + ")";
            return null;
        }

        // Donuk karede telefon cozunurlugunde ekran karesi (PixelRenderer ic dokusu, tamsayi olcekli; WagonCaptureTests ile ayni yerlesim).
        private IEnumerator Capture(string name, int W, int H)
        {
            Time.timeScale = 0f;
            PixelRenderer pixel = _w.Pixel;
            pixel.Rebuild(W, H);
            pixel.enabled = false;
            _w.Sky.InternalResolution = new Vector2Int(pixel.Grid.InternalWidth, pixel.Grid.InternalHeight);
            yield return null;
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
            var dst = new Color32[W * H];
            RectInt v = pixel.Grid.Viewport;
            int scale = pixel.Grid.Scale;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int sx = (x - v.x) / scale, sy = (y - v.y) / scale;
                    bool inside = x >= v.x && y >= v.y && sx < rt.width && sy < rt.height;
                    Color32 c = inside ? src[sy * rt.width + sx] : (Color32)Palette.SkyTop;
                    dst[y * W + x] = new Color32(c.r, c.g, c.b, 255);
                }
            var big = new Texture2D(W, H, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            string dir = System.Environment.GetEnvironmentVariable("BENDRUNNER_SHOTS");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), big.EncodeToPNG());
            Object.Destroy(small);
            Object.Destroy(big);
            pixel.enabled = true;
            Time.timeScale = 1f;
        }
    }
}
