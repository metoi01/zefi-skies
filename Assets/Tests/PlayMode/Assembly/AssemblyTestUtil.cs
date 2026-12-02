using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using Bendrunner.Wiring;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>Gercek sahne testleri icin ortak yardimcilar: sahne yukleme, statik abone sayimi, bot, engel isinlama.</summary>
    public static class AssemblyTestUtil
    {
        public const float Dt = 1f / 60f;

        /// <summary>Sahneyi yukler, baglayici gelene ve ilk Update (otomatik baslatma) gecene dek bekler.</summary>
        public static IEnumerator LoadScene(string name)
        {
            SceneManager.LoadScene(name);
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                Scene s = SceneManager.GetActiveScene();
                if (s.name == name && s.isLoaded && UiRoot.Instance != null) break;
            }
            Assert.AreEqual(name, SceneManager.GetActiveScene().name, name + " yuklenmedi");
            yield return null;
            yield return null;
        }

        private static int _emptyCounter;

        /// <summary>
        /// Gercek sahneyi bosaltir: bos bir sahne acip digerlerini kaldirir. Yoksa Level'in statik olay aboneleri
        /// (PlayerController, PowerUpsManager...) sonraki, sahnesiz testlerin olaylarini da isler.
        /// </summary>
        public static IEnumerator UnloadAll()
        {
            Scene empty = SceneManager.CreateScene("T6Empty" + (++_emptyCounter));
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s == empty || !s.isLoaded) continue;
                AsyncOperation op = SceneManager.UnloadSceneAsync(s);
                while (op != null && !op.isDone) yield return null;
            }
            yield return null;
            GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        }

        /// <summary>
        /// Zamanlamaya bagli testleri gercek dunyadan yalitir. Level sahnesinde oyuncu kendiliginden kosar ve
        /// CollisionDetection gercek coin / guclendirici / engellere carpar: bunlar testin elle tetikledigi olaylarla
        /// ayni karede yarisir (sayac +2 yerine +4, sure yenilenir, kosu biter). Cozum: oyuncunun CollisionDetection
        /// bileseni silinir (yalniz enabled=false YETMEZ: Unity fizik mesajlarini kapali bilesene de yollar; olculdu:
        /// 20 sn'de 14 gercek coin) ve dunya guclendiricisiz yeniden kurulur; olaylari test kendisi tetikler.
        /// Oyuncu hareketi (CharacterController) etkilenmez. Uretim kodu degismez.
        /// </summary>
        public static void IsolateFromWorld(GameWiring w)
        {
            w.World.PowerUpsEnabled = false;
            w.World.Begin(w.World.Seed);
            CollisionDetection cd = w.Player.player.GetComponentInChildren<CollisionDetection>(true);
            Assert.IsNotNull(cd, "Oyuncuda CollisionDetection yok");
            UnityEngine.Object.DestroyImmediate(cd);
        }

        /// <summary>
        /// Fever Boost'un oyuncu etkisini (hiz, dokunulmazlik, Gap koprusu) bu testte kapatir: gercek kosuda toplanan coin'ler
        /// Fever'i sik acar (yeniden dolum seviye yigar) ve sersemleme/olum/plan sinayan testleri olcemez kilar. Oturumdaki
        /// Fever (skor, HUD) surer. Fever'in kendisi FeverPlayTests / FeverScenePlayTests'te sinanir.
        /// </summary>
        public static void DisableFeverBoost(GameWiring w)
        {
            w.Player.Fever.LevelSource = () => 0;
        }

        public static GameWiring FindWiring()
        {
            GameWiring w = UnityEngine.Object.FindFirstObjectByType<GameWiring>();
            Assert.IsNotNull(w, "GameWiring yok");
            return w;
        }

        /// <summary>Kosu sonucunu gercek PlayerPrefs'e yazmasin: oturumu bellek deposuyla yeniden kurar.</summary>
        public static void UseMemorySave(UiRoot ui)
        {
            ui.Session.Init(new InMemorySaveStore());
            ui.Session.BeginRun();
        }

        public static IEnumerator Frames(int n, Action perFrame = null)
        {
            for (int i = 0; i < n; i++)
            {
                if (perFrame != null) perFrame();
                yield return null;
            }
        }

        public static IEnumerator WaitUntil(Func<bool> condition, string what, int maxFrames = 600)
        {
            for (int i = 0; i < maxFrames; i++)
            {
                if (condition()) yield break;
                yield return null;
            }
            Assert.Fail("Beklenen durum olusmadi: " + what);
        }

        // ---------------------------------------------------------------- statik abone sayimi

        private static readonly (Type type, string field)[] StaticDelegates =
        {
            (typeof(GameLogic), "OnGameStarted"),
            (typeof(GameLogic), "OnGameRestartHold"),
            (typeof(GameLogic), "OnGameReset"),
            (typeof(GameLogic), "Playing"),
            (typeof(PlayerEvents), "Jumped"),
            (typeof(PlayerEvents), "Slid"),
            (typeof(PlayerEvents), "SlideEnded"),
            (typeof(PlayerEvents), "Landed"),
            (typeof(PlayerEvents), "Hit"),
            (typeof(PlayerEvents), "LaneChanged"),
            (typeof(PlayerEvents), "GlideStarted"),
            (typeof(PlayerEvents), "GlideEnded"),
            (typeof(InputManager), "OnMouseClicked"),
            (typeof(InputManager), "ArrowClicked"),
            (typeof(InputManager), "OnJumpTriggered"),
            (typeof(InputManager), "OnSlideTriggered"),
            (typeof(InputManager), "CommandIssued"),
            (typeof(CollisionDetection), "Collided"),
            (typeof(CollisionDetection), "CollidedCoin"),
            (typeof(CollisionDetection), "CollidedInvinciblePowerUp"),
            (typeof(CollisionDetection), "CollidedCoinPowerUp"),
            (typeof(CollisionDetection), "CollidedJumpPowerUp"),
            (typeof(CollisionDetection), "CollidedMagnetPowerUp"),
            (typeof(CollisionDetection), "ShieldBlocked"),
            (typeof(CollisionDetection), "PowerUpCollected"),
            (typeof(CollisionDetection), "CheckInvincible"),
            (typeof(UiRoot), "SoundEnabledChanged"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnInvinciblePowerUpCollected"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnInvinciblePowerUpEnded"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnCoinsDoubledPowerUpCollected"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnCoinsDoubledPowerUpEnded"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnTripleJumpPowerUpCollected"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnTripleJumpPowerUpEnded"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnMagnetPowerUpCollected"),
            (typeof(PowerUpsManager.PowerUpEvents), "OnMagnetPowerUpEnded"),
        };

        public static int CountSubscribers(Type type, string field)
        {
            FieldInfo f = type.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(f, type.Name + "." + field + " alani bulunamadi");
            Delegate d = f.GetValue(null) as Delegate;
            return d == null ? 0 : d.GetInvocationList().Length;
        }

        /// <summary>
        /// Statik abone sayilari. Havuzdaki coin/guclendirici nesneleri etkinken kendi olaylarina abone olur
        /// (sayilari dunyayla degisir, sizinti degil): bu olaylarda etkin pickup sayisi cikarilir, kalan sabit olmali.
        /// </summary>
        public static Dictionary<string, int> SnapshotSubscribers()
        {
            int coins = 0, powerUps = 0;
            foreach (CoinPickup c in UnityEngine.Object.FindObjectsByType<CoinPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isActiveAndEnabled) coins++;
            foreach (PowerUpPickup p in UnityEngine.Object.FindObjectsByType<PowerUpPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (p.isActiveAndEnabled) powerUps++;

            var map = new Dictionary<string, int>();
            foreach (var (type, field) in StaticDelegates)
            {
                int n = CountSubscribers(type, field);
                if (type == typeof(CollisionDetection) && field == "CollidedCoin") n -= coins;
                else if (type == typeof(CollisionDetection) && field.EndsWith("PowerUp") && field.StartsWith("Collided")) n -= powerUps;
                map[type.Name + "." + field] = n;
            }
            return map;
        }

        public static void AssertSameSubscribers(Dictionary<string, int> before, Dictionary<string, int> after, string when)
        {
            var diffs = new List<string>();
            foreach (var kv in before)
            {
                int now = after[kv.Key];
                if (now != kv.Value) diffs.Add(kv.Key + " " + kv.Value + " -> " + now);
            }
            Assert.IsEmpty(diffs, "Statik abone sayisi degisti (" + when + "): " + string.Join(", ", diffs));
        }

        public static string Describe(Dictionary<string, int> map)
        {
            var parts = new List<string>();
            foreach (var kv in map) parts.Add(kv.Key + "=" + kv.Value);
            return string.Join(" ", parts);
        }

        // ---------------------------------------------------------------- dunya yardimcilari

        public static IEnumerable<ObstacleInfo> Obstacles(WorldStreamer world)
        {
            foreach (WorldStreamer.ActiveChunk c in world.ActiveChunks)
                foreach (GameObject go in c.Obstacles)
                    if (go != null) yield return go.GetComponent<ObstacleInfo>();
        }

        /// <summary>Herhangi bir engeli verilen dunya konumuna (on yuz z) isinlar; ObstacleInfo z araligini gunceller.</summary>
        private static int _createdObstacles;

        public static ObstacleInfo Teleport(WorldStreamer world, float x, float z, Bendrunner.Core.Chunks.ObstacleKind? kind = null)
        {
            ObstacleInfo pick = null;
            foreach (ObstacleInfo o in Obstacles(world))
            {
                if (kind.HasValue && o.Kind != kind.Value) continue;
                if (pick == null || o.ZStart > pick.ZStart) pick = o; // en uzaktakini al (oyuncunun onunden)
            }
            if (pick == null && kind.HasValue && world.ActiveChunks.Count > 0)
            {
                // Kalip akisi bolge basinda istenen turu icermeyen sakin parcalar verebilir: engeli fabrikadan kur,
                // son parcaya ekle (parca havuza donunce turunun havuzuna gider).
                WorldStreamer.ActiveChunk last = world.ActiveChunks[world.ActiveChunks.Count - 1];
                GameObject go = Bendrunner.World.ObstacleFactory.Create(kind.Value);
                go.transform.SetParent(last.Root.transform, false);
                pick = go.GetComponent<ObstacleInfo>();
                pick.Id = 900000 + (++_createdObstacles);
                pick.Lane = 1;
                pick.ToLane = 1;
                pick.ZStart = 0f;
                pick.ZEnd = go.GetComponent<BoxCollider>().size.z;
                if (Bendrunner.World.ObstacleFactory.IsHazard(kind.Value)) last.Obstacles.Add(go);
                else last.Pads.Add(go);
            }
            Assert.IsNotNull(pick, "Isinlanacak engel yok");
            float depth = pick.ZEnd - pick.ZStart;
            pick.transform.position = new Vector3(x, 0f, z);
            pick.ZStart = z;
            pick.ZEnd = z + depth;
            return pick;
        }

        public static float MaxChunkStart(WorldStreamer world)
        {
            float m = float.MinValue;
            foreach (WorldStreamer.ActiveChunk c in world.ActiveChunks) m = Mathf.Max(m, c.StartZ);
            return m;
        }
    }
}
