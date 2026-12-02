using Bendrunner.Audio;
using Bendrunner.Core.Visual;
using Bendrunner.Pufo;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.Wiring;
using Bendrunner.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bendrunner.EditorTools
{
    /// <summary>
    /// Menu.unity ve Level.unity'yi KODLA kurar (YAML elle duzenlenmez) ve Build Settings'e Menu(0), Level(1)
    /// olarak yazar. Ayni kod her calismada ayni agaci ve ayni degerleri uretir (Unity'nin dosya kimlikleri
    /// disinda). Calisma aninda olusan seyler (RT, arayuz, mesh'ler, Pufo parcalari, bulutlar) sahneye
    /// kaydedilmez; baglayicilar (GameWiring/MenuWiring) Awake'te kurar.
    /// Eski varliklara (Sounds, Tiles, eski script'ler) referans YOK.
    /// Batchmode (grafikli): -executeMethod Bendrunner.EditorTools.SceneBuilder.BuildAll
    /// </summary>
    public static class SceneBuilder
    {
        public const string MenuPath = "Assets/Scenes/Menu.unity";
        public const string LevelPath = "Assets/Scenes/Level.unity";
        public const string CatalogPath = "Assets/Audio/Resources/AudioCatalog.asset";

        // --- Oyun kamerasi (oyuncu baslangici z = 4, ayaklar y = 0) ---
        public static readonly Vector3 PlayerStart = new Vector3(0f, 0f, 4f);
        // Pufo 1,5 -> 1,0 kuculdu; kamera ~%7 geri/yukari (5,0/-8,0 -> 5,4/-8,6): Pufo silueti ekran genisliginin
        // ~%17'si (tam hizda FOV 70'te ~%15). Oyuncuya gore.
        public static readonly Vector3 LevelCamOffset = new Vector3(0f, 5.4f, -8.6f);
        public static readonly Vector3 LevelCamLookOffset = new Vector3(0f, 2.3f, 14f); // ~7 derece asagi; ufuk ust %40'ta
        public const float LevelFov = 60f;
        /// <summary>Yakin kirpma: kamera ile Pufo arasindaki (gecilmis) engeller kadraji kapatmasin. Pufo ~8,5 m,
        /// kadrajin alt kenarindaki yol ~7 m derinlikte; 5,5 ikisini de kesmez.</summary>
        public const float LevelNearClip = 5.5f;
        public const float CameraFollowX = 0.75f; // yan seritte Pufo kadrajda kalsin (0,3 ile kenardan tasiyordu)
        public const float CameraFollowY = 0.6f;

        // --- Menu ---
        // Kamera -Z tarafinda (+Z'ye bakar): bulut alani +Z'de, Pufo kameraya doner.
        public static readonly Vector3 MenuPufoPos = new Vector3(0f, 0f, 0f);
        public static readonly Vector3 MenuCamPos = new Vector3(-3.2f, 5.6f, -12.4f);
        public static readonly Vector3 MenuCamLook = new Vector3(0f, 0.2f, 0f);
        public const float MenuPufoTurnDeg = 12f; // kameraya tam degil, hafif yan donuk
        public const float MenuFov = 40f;
        public const float MenuRoadScale = 0.3f;
        public const float MenuRoadLength = 6f;
        /// <summary>Menu bulut alani kokunun kameranin bu kadar altinda olmasi: kamera asagi baktigi icin bulutlar kadraja girer.</summary>
        public const float MenuCloudDrop = 40f;

        [MenuItem("Bendrunner/Build Scenes")]
        public static void BuildAll()
        {
            ProjectConfigurator.Apply();
            BuildLevel();
            BuildMenu();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MenuPath, true),
                new EditorBuildSettingsScene(LevelPath, true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[SceneBuilder] Menu ve Level kuruldu; Build Settings: Menu(0), Level(1)");
        }

        // ------------------------------------------------------------------ Level

        public static void BuildLevel()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureRenderSettings();

            // Oyuncu: kok ayaklarda (y = 0), CharacterController merkezi (0,1,0) boy 2.
            GameObject player = new GameObject("Player");
            player.tag = "Player";
            player.transform.position = PlayerStart;
            CharacterController cc = player.AddComponent<CharacterController>();
            cc.radius = PlayerTuning.Radius;
            cc.height = PlayerTuning.StandHeight;
            cc.center = new Vector3(0f, PlayerTuning.StandCenterY, 0f);
            cc.slopeLimit = PlayerTuning.SlopeLimit;
            cc.stepOffset = PlayerTuning.StepOffset;
            PlayerController pc = player.AddComponent<PlayerController>();
            pc.player = player;
            pc.groundY = 0f;
            pc.laneDistance = WorldLayout.LaneSpacing;
            player.AddComponent<CollisionDetection>();

            // Pufo: yalniz bilesen (parcalar Awake'te kurulur; sahneye kaydedilmez).
            GameObject pufoGo = new GameObject("Pufo");
            pufoGo.transform.SetParent(player.transform, false);
            pufoGo.transform.localScale = Vector3.one * PufoTuning.VisualScale;
            PufoRig pufo = pufoGo.AddComponent<PufoRig>();

            // Kamera
            GameObject camGo = new GameObject("GameCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            ConfigureCamera(cam, LevelFov);
            cam.nearClipPlane = LevelNearClip;
            camGo.transform.position = PlayerStart + LevelCamOffset;
            camGo.transform.LookAt(PlayerStart + LevelCamLookOffset);
            camGo.AddComponent<AudioListener>();
            CameraFollow follow = camGo.AddComponent<CameraFollow>();
            follow.target = player.transform;
            follow.followX = CameraFollowX;
            follow.followY = CameraFollowY;
            follow.groundY = 0f;
            PixelRenderer pixel = camGo.AddComponent<PixelRenderer>();

            // Dunya
            GameObject worldGo = new GameObject("World");
            WorldStreamer world = worldGo.AddComponent<WorldStreamer>();
            world.Player = player.transform;
            // Hiz egrisi TEK KAYNAK: PlayerTuning (PlayerController ile ayni DifficultyCurve).
            world.MinSpeed = PlayerTuning.MinSpeed;
            world.MaxSpeed = PlayerTuning.MaxSpeedCap;
            world.RampSeconds = PlayerTuning.RampSeconds;

            // Gokyuzu + bulutlar
            GameObject skyGo = new GameObject("Sky");
            SkyController sky = skyGo.AddComponent<SkyController>();
            sky.Viewer = cam;
            CloudField clouds = skyGo.AddComponent<CloudField>();
            clouds.Follow = camGo.transform;
            clouds.Viewer = cam;
            clouds.MaxSpeed = PlayerTuning.MaxSpeedCap;
            CloudCurveFollow curveFollow = skyGo.AddComponent<CloudCurveFollow>();
            curveFollow.Clouds = clouds;
            curveFollow.Viewer = cam;

            // Kivrim
            GameObject bendGo = new GameObject("Bend");
            BendController bend = bendGo.AddComponent<BendController>();

            // Temalar (mesafeyle gok/bulut/dunya renkleri + hiz kilometre taslari). Referanslar sahnede: ilk Tick'ten once.
            GameObject themeGo = new GameObject("Theme");
            ThemeDirector theme = themeGo.AddComponent<ThemeDirector>();
            theme.Sky = sky;
            theme.Clouds = clouds;
            theme.World = world;

            // Oyun mantigi
            GameObject logicGo = new GameObject("GameLogic");
            logicGo.AddComponent<GameLogic>();
            logicGo.AddComponent<InputManager>();
            logicGo.AddComponent<PowerUpsManager>();

            // Ses
            AudioDirector audio = CreateAudio();

            // Baglayicilar
            GameObject wiringGo = new GameObject("Wiring");
            FeverBridge fever = wiringGo.AddComponent<FeverBridge>();
            fever.Clouds = clouds;
            fever.Bend = bend;
            fever.Sky = sky;
            fever.Audio = audio;
            NearMissSensor sensor = wiringGo.AddComponent<NearMissSensor>();
            sensor.World = world;
            sensor.Player = player.transform;
            sensor.Audio = audio;
            LateralBend lateral = wiringGo.AddComponent<LateralBend>();
            lateral.Bend = bend;
            lateral.Player = player.transform;
            NearClipCuller culler = wiringGo.AddComponent<NearClipCuller>();
            culler.World = world;
            culler.Viewer = cam;
            GameWiring wiring = wiringGo.AddComponent<GameWiring>();
            wiring.GameCamera = cam;
            wiring.Pixel = pixel;
            wiring.Player = pc;
            wiring.Pufo = pufo;
            wiring.World = world;
            wiring.Sky = sky;
            wiring.Clouds = clouds;
            wiring.Bend = bend;
            wiring.Audio = audio;
            wiring.Lateral = lateral;
            wiring.Theme = theme;
            wiring.Fever = fever;
            wiring.Sensor = sensor;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, LevelPath);
        }

        // ------------------------------------------------------------------ Menu

        public static void BuildMenu()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureRenderSettings();

            GameObject camGo = new GameObject("MenuCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            ConfigureCamera(cam, MenuFov);
            camGo.transform.position = MenuCamPos;
            camGo.transform.LookAt(MenuCamLook);
            camGo.AddComponent<AudioListener>();
            PixelRenderer pixel = camGo.AddComponent<PixelRenderer>();

            GameObject skyGo = new GameObject("Sky");
            SkyController sky = skyGo.AddComponent<SkyController>();
            sky.Viewer = cam;
            sky.HorizonHeight01 = 0.25f;
            GameObject cloudAnchor = new GameObject("CloudAnchor");
            cloudAnchor.transform.position = MenuCamPos + Vector3.down * MenuCloudDrop;
            CloudField clouds = skyGo.AddComponent<CloudField>();
            clouds.Follow = cloudAnchor.transform;
            clouds.Viewer = cam;
            clouds.MaxSpeed = PlayerTuning.MaxSpeedCap;

            // Kisa seker yol parcasi: ortasi Pufo'nun altinda (mesh calisma aninda kurulur).
            GameObject road = new GameObject("RoadPiece");
            road.transform.position = MenuPufoPos + new Vector3(0f, 0f, -MenuRoadLength * 0.5f * MenuRoadScale);
            road.transform.localScale = Vector3.one * MenuRoadScale;
            MeshFilter roadMf = road.AddComponent<MeshFilter>();
            road.AddComponent<MeshRenderer>();

            GameObject pufoGo = new GameObject("Pufo");
            pufoGo.transform.position = MenuPufoPos;
            Vector3 toCam = MenuCamPos - MenuPufoPos;
            toCam.y = 0f;
            pufoGo.transform.rotation = Quaternion.LookRotation(toCam.normalized) * Quaternion.Euler(0f, MenuPufoTurnDeg, 0f);
            pufoGo.transform.localScale = Vector3.one * PufoTuning.MenuVisualScale;
            PufoRig pufo = pufoGo.AddComponent<PufoRig>();

            AudioDirector audio = CreateAudio();

            GameObject wiringGo = new GameObject("Wiring");
            MenuWiring wiring = wiringGo.AddComponent<MenuWiring>();
            wiring.MenuCamera = cam;
            wiring.Pixel = pixel;
            wiring.Sky = sky;
            wiring.Clouds = clouds;
            wiring.Pufo = pufo;
            wiring.RoadPiece = roadMf;
            wiring.Audio = audio;
            wiring.RoadLength = MenuRoadLength;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MenuPath);
        }

        // ------------------------------------------------------------------ Ortak

        private static void ConfigureRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;
        }

        private static void ConfigureCamera(Camera cam, float fov)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.SkyTop;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            cam.cullingMask = ~(1 << 5); // UI katmani haric (arayuz overlay Canvas'ta)
        }

        private static AudioDirector CreateAudio()
        {
            GameObject go = new GameObject("Audio");
            AudioDirector audio = go.AddComponent<AudioDirector>();
            audio.catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CatalogPath);
            if (audio.catalog == null) Debug.LogWarning("[SceneBuilder] AudioCatalog bulunamadi: " + CatalogPath);
            return audio;
        }
    }
}
