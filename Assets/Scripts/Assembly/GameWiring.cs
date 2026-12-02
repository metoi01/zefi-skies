using Bendrunner.Audio;
using Bendrunner.Chaser;
using Bendrunner.Combo;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.Magnet;
using Bendrunner.Pufo;
using Bendrunner.Render;
using Bendrunner.Sky;
using Bendrunner.Theme;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.World;
using UnityEngine;
using Kind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Level sahnesinin baglayicisi (SceneBuilder kurar, alanlari sahnede dolu gelir). Calisma aninda:
    /// piksel boru hatti (PixelRenderer.Setup), arayuz (UiRoot.Build), ses tercihi ve kilidi,
    /// hiz/ReducedMotion baglantilari, oyun sonu "Tekrar" -> GameLogic.RestartRun, rekor sesi ve
    /// Pufo sevinci, ilk karede kosuyu baslatma (Menu'deki Oyna zaten kullanici hareketiydi).
    /// Efektler (VfxDirector, calisma aninda Install), temalar (ThemeDirector: mesafe + hiz), hiz kilometre
    /// tasi (level-up efekti + perdeli ses + HUD "HIZ!" etiketi), Pufo (guclu ziplama cift takla, coin ezilmesi,
    /// Puf suzulmede sisme), Fever01 efektlere (FeverBridge.Active ile ayni deger).
    /// Guclendiriciler: alimda VfxDirector.NotifyPowerUp (tur rengi), Pufo ezilme sevinci, ortak PowerUp sesine
    /// ek ture ozgu perdeli ikinci nota, HUD toast'i (PowerUpHud); kalkan kabarcigi (ShieldBubble) ve engel yutma
    /// (CollisionDetection.ShieldBlocked -> halka + kamera durtusu + ses); miknatis (CoinMagnet, calisma aninda);
    /// her karede Vfx.CoinsDoubled / Vfx.HighJumpActive.
    /// Tum statik aboneliklerin OnEnable/OnDisable cifti vardir (sahne yeniden yuklenince sizinti yok).
    /// </summary>
    public sealed class GameWiring : MonoBehaviour
    {
        public Camera GameCamera;
        public PixelRenderer Pixel;
        public PlayerController Player;
        public PufoRig Pufo;
        public WorldStreamer World;
        public SkyController Sky;
        public CloudField Clouds;
        public BendController Bend;
        public AudioDirector Audio;
        public LateralBend Lateral;
        public ThemeDirector Theme;
        public FeverBridge Fever;
        public NearMissSensor Sensor;
        public int InternalHeight = 320;

        /// <summary>Kilometre tasi sesi: PowerUp klibi, perde = MilestonePitchBase + seviye x MilestonePitchStep.</summary>
        public const float MilestonePitchBase = 1.05f;
        public const float MilestonePitchStep = 0.07f;
        /// <summary>Suzulme baslangic sesi: Jump klibi yukari perdeli (yumusak "puf").</summary>
        public const float GlidePitch = 1.45f;
        /// <summary>Coin aliminda Pufo'ya minik ezilme (Squish buyuklugu 0..1).</summary>
        public const float CoinSquish = 0.5f;
        /// <summary>Suzulurken puf miktari (0..1): 1 ve 0,6'da Pufo kameraya yakin yukseklikte kadrajin yarisini
        /// kapatiyordu; 0,35 + CameraJuice suzulme ofseti (yukari/geri) ile onundeki engeller okunur.</summary>
        public const float GlidePuff = 0.35f;
        /// <summary>Guclendirici aliminda Pufo'ya kisa sevinc ezilmesi (Squish buyuklugu 0..1).</summary>
        public const float PickupSquish = 0.9f;
        /// <summary>Kalkan engel yutunca ses: NearMiss klibi asagi perdeli ("tok" kabarcik).</summary>
        public const float ShieldPitch = 0.8f;

        /// <summary>Arkaya bakma guvenligi: engel bu x farkindan yakinsa oyuncunun yolunda sayilir (serit 4 m; yarisi + pay).</summary>
        public const float ObstacleLaneHalfWidth = 2.6f;

        /// <summary>true: ilk karede kosu kendiliginden baslar (ReadyToStart -> Playing).</summary>
        public bool AutoStart = true;

        /// <summary>Pufo adim ritmi = Lerp(PufoMinRun, 1, PlayerController.Speed01): en yavas hizda da kosar.</summary>
        public float PufoMinRun = 0.4f;

        public UiRoot Ui { get; private set; }

        /// <summary>Efekt yonetmeni (Awake'te VfxDirector.Install ile kurulur; kameraya CameraJuice ekler).</summary>
        public VfxDirector Vfx { get; private set; }

        /// <summary>Biyom cevresi ve ambiyans (ufuk, yol kenari dekoru, parcaciklar; calisma aninda kurulur).</summary>
        public BiomeScene Biome { get; private set; }

        /// <summary>HUD'daki hiz etiketi.</summary>
        public SpeedToast Toast { get; private set; }

        /// <summary>Guclendirici yoneticisi (sahnede GameLogic nesnesinde).</summary>
        public PowerUpsManager PowerUps { get; private set; }

        /// <summary>Kalkan kabarcigi (calisma aninda kurulur).</summary>
        public ShieldBubble Shield { get; private set; }

        /// <summary>Miknatis (calisma aninda kurulur).</summary>
        public CoinMagnet Magnet { get; private set; }

        /// <summary>Kombo (carpan gokkusagi: iz, ekran tonu, rozet; calisma aninda kurulur).</summary>
        public ComboDirector Combo { get; private set; }

        /// <summary>
        /// Kovalayici Grumbo (calisma aninda, Vfx ve Combo'dan SONRA kurulur: kamera durtusu Vfx'in CameraJuice'unu kullanir).
        /// Sersemlemede engel -> kirinti (Clearer = World) ve yeni Drop telegraph'i bastirma (SuppressTelegraphs) buradan baglanir.
        /// </summary>
        public ChaserDirector Chaser { get; private set; }

        /// <summary>HUD guclendirici toast'i ve x2 rozeti.</summary>
        public PowerUpHud PowerHud { get; private set; }

        /// <summary>
        /// Gokten birakilanlar (calisma aninda dunya kokunde, kimlik donusumlu). WorldStreamer.Begin onu ayni tohumla
        /// baslatir (yeni kosuda sifirlar) ve her parcayla besler; burada her karede Tick(oyuncu z, hiz).
        /// </summary>
        public SkyDropDirector SkyDrops { get; private set; }

        /// <summary>Hediyeden Gem'in coin degeri (ZoneRules.GemCoinValue).</summary>
        public const int GiftGemCoins = ZoneRules.GemCoinValue;

        /// <summary>GECICI (gercek Coin Rain eklenene dek): hediyeden Coin Rain tetigi = bu kadar coin.</summary>
        public const int GiftCoinRainStandInCoins = 10;

        /// <summary>Acilan hediye sayisi ve hediyeden sayilan coin (test/izleme).</summary>
        public int GiftsOpened { get; private set; }
        public int GiftCoinsAwarded { get; private set; }

        /// <summary>Alinan guclendirici sayisi (test/izleme).</summary>
        public int PowerUpsPicked { get; private set; }

        /// <summary>Kalkanin yuttugu engel sayisi (test/izleme).</summary>
        public int ShieldBlocks { get; private set; }

        /// <summary>Gelen hiz kilometre tasi sayisi (test/izleme).</summary>
        public int MilestonesSeen { get; private set; }

        /// <summary>RestartRequested ile yapilan gercek yeniden baslatma sayisi (test/izleme).</summary>
        public int RestartsFromUi { get; private set; }

        private bool _autoStarted;
        private int _lastComboLevel;
        private bool _appliedReduced;
        private bool _reducedInit;

        private void Awake()
        {
            FrameRate.Apply();
            Ui = UiRoot.Build();
            Ui.SpeedProvider = CurrentSpeed;
            Ui.RestartRequested += HandleRestartRequested;
            Ui.Session.RunFinished += HandleRunFinished;

            if (Pixel != null && GameCamera != null)
            {
                Pixel.Setup(GameCamera, InternalHeight);
                if (Sky != null)
                    Sky.InternalResolution = new Vector2Int(Pixel.Grid.InternalWidth, Pixel.Grid.InternalHeight);
            }
            PufoLook.ApplyLight();
            PufoLook.ApplyScale(Pufo, PufoTuning.VisualScale);
            if (Pufo != null) Pufo.NextObstacleDistance = NextObstacleDistance; // arkaya bakma yalniz engel uzaktayken

            Toast = Ui.Hud != null ? Ui.Hud.GetComponentInChildren<SpeedToast>(true) : null;
            if (Player != null && GameCamera != null)
            {
                Vfx = VfxDirector.Install(gameObject, Player.transform, GameCamera);
                if (Sensor != null) Sensor.Vfx = Vfx;
            }
            if (Theme != null) Theme.SpeedMilestoneReached += HandleMilestone;
            if (Player != null && GameCamera != null && Theme != null)
                Biome = BiomeScene.Install(gameObject, Theme, Player.transform, GameCamera);

            PowerUps = FindFirstObjectByType<PowerUpsManager>();
            PowerHud = Ui.Hud != null ? Ui.Hud.GetComponentInChildren<PowerUpHud>(true) : null;
            if (Player != null)
            {
                Transform body = Player.player != null ? Player.player.transform : Player.transform;
                Shield = ShieldBubble.Create(transform, body, GameCamera, PowerUps);
                Magnet = gameObject.AddComponent<CoinMagnet>();
                Magnet.World = World;
                Magnet.Player = body;
                Magnet.Manager = PowerUps;
                Magnet.Vfx = Vfx;
                Combo = ComboDirector.Install(gameObject, body, GameCamera, Sky, Clouds, Ui);
                Combo.Audio = Audio;
                if (Combo.Trail != null) Combo.Trail.Viewer = GameCamera; // kurdele yakin duzleme degmez
                // Near-miss sesi tek kaynaktan: ComboDirector seviyeye gore perdeli calar (sensorunki kapali; cakisma yok).
                if (Sensor != null) Sensor.Audio = null;
                // Grumbo: Vfx (CameraJuice) ve Combo'dan sonra; HUD kenari ve ses Ui/Audio'dan.
                Chaser = ChaserDirector.Install(gameObject, Player, GameCamera, Ui.Hud, Audio);
            }
            InstallSkyDrops();
            WireHaksizlikGuvencesi();
            WireWagons();
        }

        // Vagon: kaliplar akista acik, oyuncu zemini dunyanin guvertelerinden (GroundField).
        // WorldStreamer.Start'tan (Begin) once: Awake. Kamera SurfaceY'yi CameraFollow.lane.FloorY'den kendisi okur.
        private void WireWagons()
        {
            if (World == null) return;
            World.WagonsEnabled = true;
            if (Player != null) Player.Ground = World.Ground;
        }

        // Haksizlik guvencesi: sersemlemede [pz, pz + v x 1,6] engelleri kirintiya donusur (World), sonraki 1,2 sn yeni
        // Drop telegraph'i baslamaz (SkyDrops yoksa yalniz temizleme calisir).
        private void WireHaksizlikGuvencesi()
        {
            if (Chaser == null) return;
            Chaser.Clearer = World;
            Chaser.SuppressTelegraphs = SuppressDropTelegraphs;
        }

        private void SuppressDropTelegraphs(float seconds)
        {
            if (SkyDrops != null) SkyDrops.SuppressTelegraphFor(seconds);
        }

        // Dunya kokunde (WorldStreamer.Start'tan once: Begin onu da baslatir). Drop nesnelerini yalniz bu yonetir.
        private void InstallSkyDrops()
        {
            if (World == null) return;
            GameObject go = new GameObject("SkyDrops");
            go.transform.SetParent(World.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            SkyDrops = go.AddComponent<SkyDropDirector>();
            SkyDrops.GiftOpened += OnGiftOpened;
            World.SkyDrops = SkyDrops;
        }

        private void OnEnable()
        {
            UiRoot.SoundEnabledChanged += HandleSoundChanged;
            InputManager.CommandIssued += HandleCommand;
            GameLogic.OnGameStarted += HandleRunStarted;
            GameLogic.Playing += HandleRunStarted;
            GameLogic.OnGameRestartHold += HandleRunEnded;
            GameLogic.OnGameReset += HandleRunEnded;
            CollisionDetection.CollidedCoin += HandleCoin;
            PlayerEvents.GlideStarted += HandleGlideStarted;
            PlayerEvents.GlideEnded += HandleGlideEnded;
            CollisionDetection.CollidedInvinciblePowerUp += HandleShieldPicked;
            CollisionDetection.CollidedCoinPowerUp += HandleDoublePicked;
            CollisionDetection.CollidedJumpPowerUp += HandleJumpPicked;
            CollisionDetection.CollidedMagnetPowerUp += HandleMagnetPicked;
            CollisionDetection.ShieldBlocked += HandleShieldBlocked;
        }

        private void OnDisable()
        {
            UiRoot.SoundEnabledChanged -= HandleSoundChanged;
            InputManager.CommandIssued -= HandleCommand;
            GameLogic.OnGameStarted -= HandleRunStarted;
            GameLogic.Playing -= HandleRunStarted;
            GameLogic.OnGameRestartHold -= HandleRunEnded;
            GameLogic.OnGameReset -= HandleRunEnded;
            CollisionDetection.CollidedCoin -= HandleCoin;
            PlayerEvents.GlideStarted -= HandleGlideStarted;
            PlayerEvents.GlideEnded -= HandleGlideEnded;
            CollisionDetection.CollidedInvinciblePowerUp -= HandleShieldPicked;
            CollisionDetection.CollidedCoinPowerUp -= HandleDoublePicked;
            CollisionDetection.CollidedJumpPowerUp -= HandleJumpPicked;
            CollisionDetection.CollidedMagnetPowerUp -= HandleMagnetPicked;
            CollisionDetection.ShieldBlocked -= HandleShieldBlocked;
        }

        private void OnDestroy()
        {
            if (Ui != null)
            {
                Ui.RestartRequested -= HandleRestartRequested;
                if (Ui.Session != null) Ui.Session.RunFinished -= HandleRunFinished;
            }
            if (Theme != null) Theme.SpeedMilestoneReached -= HandleMilestone;
            if (SkyDrops != null) SkyDrops.GiftOpened -= OnGiftOpened;
            if (Chaser != null)
            {
                Chaser.Clearer = null;
                Chaser.SuppressTelegraphs = null;
            }
        }

        private void Start()
        {
            if (Audio != null)
            {
                Audio.SetEnabled(Ui.SoundEnabled);
                AudioUnlockGate.ApplyTo(Audio);
            }
            PufoLook.ApplyEgg(Pufo);
            ApplyMotion(true);
        }

        private void Update()
        {
            // Tum Start'lar (GameLogic.Start -> ReadyToStart) ilk Update'ten once calisir.
            if (AutoStart && !_autoStarted)
            {
                _autoStarted = true;
                if (GameLogic._gameState == GameLogic.GameState.ReadyToStart && InputManager.OnMouseClicked != null)
                    InputManager.OnMouseClicked(); // CommandIssued'dan gecmez: ses kilidi icin kullanici hareketi sayilmaz
            }

            bool playing = GameLogic._gameState == GameLogic.GameState.Playing;
            float speed01 = Player != null ? Player.Speed01 : 0f;
            if (Bend != null) Bend.Speed01 = speed01;
            if (Clouds != null) Clouds.Speed = playing && Player != null ? Player.forwardSpeed : 0f;
            if (Pufo != null)
            {
                Pufo.RunSpeed01 = Mathf.Lerp(PufoMinRun, 1f, speed01);
                // Yuksek ziplama guclendiricisi: cift takla (PufoTuning.DoubleFlipThreshold).
                Pufo.JumpPower01 = Player != null && Player.JumpForceMultiplier > 1f ? 1f : 0f;
                // Kombo heyecani arkaya bakmayi siklastirir; seviye atlayinca kisa sevinc bakisi.
                if (Combo != null)
                {
                    Pufo.Excite01 = Combo.State.SmoothLevel / ComboTuning.MaxLevel;
                    int lvl = Combo.Level;
                    if (lvl > _lastComboLevel && lvl >= ComboTuning.TrailMinLevel) Pufo.JoyGlance();
                    _lastComboLevel = lvl;
                }
            }

            // Tema: kosu mesafesi (RunSession; yeni kosuda 0'a doner -> ThemeDirector Sabah'a tek adim) ve hiz.
            if (Theme != null)
            {
                Theme.Distance = Ui != null && Ui.Session != null ? (float)Ui.Session.Distance : 0f;
                Theme.Speed01 = speed01;
            }

            if (Vfx != null)
            {
                Vfx.Speed01 = playing ? speed01 : 0f;
                Vfx.Fever01 = Fever != null && Fever.Active ? 1f : 0f;
                Vfx.CoinsDoubled = PowerUps != null && PowerUps.IsCoinDoubled();
                Vfx.HighJumpActive = Player != null && Player.JumpForceMultiplier > 1f;
            }

            if (SkyDrops != null && Player != null)
                SkyDrops.Tick(Player.player != null ? Player.player.transform.position.z : Player.transform.position.z, Player.forwardSpeed);

            ApplyMotion(false);
        }

        /// <summary>MotionSettings.ReducedMotion'i tum hareketli bilesenlere yayar (yalniz degisince).</summary>
        private void ApplyMotion(bool force)
        {
            bool rm = MotionSettings.ReducedMotion;
            if (!force && _reducedInit && rm == _appliedReduced) return;
            _reducedInit = true;
            _appliedReduced = rm;
            if (Pufo != null) Pufo.ReducedMotion = rm;
            if (Clouds != null) Clouds.ReducedMotion = rm;
            if (Sky != null) Sky.ReducedMotion = rm;
            if (Bend != null) Bend.ReducedMotion = rm;
            if (Lateral != null) Lateral.ReducedMotion = rm;
            if (Ui != null) Ui.ReducedMotion = rm;
            if (Theme != null) Theme.ReducedMotion = rm;
            if (World != null) World.ReducedMotion = rm;
            if (Vfx != null) Vfx.ReducedMotion = rm; // CameraJuice'a da yayar
            if (Toast != null) Toast.ReducedMotion = rm;
            if (Shield != null) Shield.ReducedMotion = rm;
            if (PowerHud != null) PowerHud.ReducedMotion = rm;
            if (Combo != null) Combo.ReducedMotion = rm;
            if (Biome != null) Biome.ReducedMotion = rm;
            if (SkyDrops != null) SkyDrops.ReducedMotion = rm;
            if (Chaser != null) Chaser.ReducedMotion = rm;
        }

        /// <summary>
        /// Oyuncunun yolundaki (kendi seridi: x farki &lt; ObstacleLaneHalfWidth) en yakin etkin engele kosu yonunde
        /// mesafe (m; yoksa +sonsuz). Serit degisince yeni seridin engeli hemen sayilir. Yer ayirmaz.
        /// </summary>
        public float NextObstacleDistance()
        {
            if (World == null || Player == null) return float.PositiveInfinity;
            float pz = Player.transform.position.z, px = Player.transform.position.x;
            float best = float.PositiveInfinity;
            var chunks = World.ActiveChunks;
            for (int c = 0; c < chunks.Count; c++)
            {
                var obs = chunks[c].Obstacles;
                for (int i = 0; i < obs.Count; i++)
                {
                    GameObject o = obs[i];
                    if (o == null || !o.activeInHierarchy) continue;
                    Vector3 op = o.transform.position;
                    if (Mathf.Abs(op.x - px) > ObstacleLaneHalfWidth) continue;
                    float d = op.z - pz;
                    if (d > -0.5f && d < best) best = d;
                }
            }
            return best;
        }

        private float CurrentSpeed()
        {
            return Player != null ? Player.forwardSpeed : RunSession.DefaultSpeed;
        }

        // Oyun sonu "Tekrar": yalniz RestartingHold'da (Playing iken ikinci basis yok sayilir: cift baslatma yok).
        private void HandleRestartRequested()
        {
            AudioUnlockGate.Notify(Audio);
            if (GameLogic._gameState != GameLogic.GameState.RestartingHold) return;
            RestartsFromUi++;
            GameLogic.RestartRun();
        }

        private void HandleCommand(InputCommand command)
        {
            if (!AudioUnlockGate.Unlocked || (Audio != null && Audio.IsLocked))
                AudioUnlockGate.Notify(Audio);
        }

        private void HandleSoundChanged(bool on)
        {
            if (Audio != null) Audio.SetEnabled(on);
        }

        private void HandleRunStarted()
        {
            if (Pufo != null) Pufo.SetState(PufoState.Run);
        }

        private void HandleRunEnded()
        {
            if (Toast != null) Toast.Hide();
        }

        private Vector3 PufoCenter
        {
            get
            {
                // Govde merkezi: BodyHalfY x gorsel olcek (efektler Pufo'nun ortasindan ciksin).
                Vector3 up = Vector3.up * (PufoTuning.BodyHalfY * PufoTuning.VisualScale);
                if (Pufo != null) return Pufo.transform.position + up;
                return Player != null ? Player.transform.position + up : Vector3.zero;
            }
        }

        // Hiz kilometre tasi (ThemeDirector, kosu basina seviye 1..4).
        private void HandleMilestone(int level)
        {
            MilestonesSeen++;
            if (Vfx != null) Vfx.NotifyLevelUp(PufoCenter);
            if (Audio != null) Audio.Play(SfxId.PowerUp, MilestonePitchBase + level * MilestonePitchStep);
            if (Toast != null) Toast.Show(level);
        }

        private void HandleCoin(GameObject coin)
        {
            if (Pufo != null) Pufo.Squish(Vector3.up * CoinSquish);
        }

        private void HandleGlideStarted()
        {
            if (Pufo != null) Pufo.SetPuff(GlidePuff); // ReducedMotion'da PufoRig yok sayar
            if (Vfx != null) Vfx.NotifyGlide(true, PufoCenter);
            if (Audio != null) Audio.Play(SfxId.Jump, GlidePitch);
        }

        private void HandleGlideEnded()
        {
            if (Pufo != null) Pufo.SetPuff(0f);
            if (Vfx != null) Vfx.NotifyGlide(false, PufoCenter);
        }

        private void HandleShieldPicked(GameObject go) { HandlePowerUpPicked(Kind.Invincible, go); }
        private void HandleDoublePicked(GameObject go) { HandlePowerUpPicked(Kind.CoinsDoubled, go); }
        private void HandleJumpPicked(GameObject go) { HandlePowerUpPicked(Kind.HighJump, go); }
        private void HandleMagnetPicked(GameObject go) { HandlePowerUpPicked(Kind.Magnet, go); }

        // Ortak alim geri bildirimi: tur renginde patlama (Pufo govdesinin onunde: alim noktasi govdenin arkasinda
        // kalip gorunmuyordu), Pufo sevinci. Ses: AudioDirector ture ozgu motifi kendisi calar (tek ses).
        // HUD ikonu (HudView) ve adi (PowerUpHud) PowerUpEvents'ten kendileri gelir.
        private void HandlePowerUpPicked(Kind kind, GameObject go)
        {
            PowerUpsPicked++;
            if (Vfx != null) Vfx.NotifyPowerUp(kind, PufoCenter);
            if (Pufo != null)
            {
                Pufo.Squish(Vector3.up * PickupSquish);
                Pufo.JoyGlance(); // sevinc: kisa donup bakar (engel yakinsa PufoRig yok sayar)
            }
        }

        private void HandleShieldBlocked(GameObject obstacle)
        {
            ShieldBlocks++;
            if (Vfx != null) Vfx.NotifyShieldHit(PufoCenter);
            if (Shield != null) Shield.Flash();
            if (Audio != null) Audio.Play(SfxId.NearMiss, ShieldPitch);
        }

        // Hediye acildi. Guclendirici: director hediye konumunda kendisi uretir (alim mevcut CollisionDetection yolundan).
        // Gem: GiftGemCoins coin; Coin Rain: GECICI olarak GiftCoinRainStandInCoins coin (gercek Coin Rain eklenene dek).
        // Coinler RunSession.AddBonusCoins ile toplu sayilir:
        // Cift Coin ile CARPILMAZ (Gem hep 5) ve Flow toplam en cok +1 coin esdegeri kazanir (hediye Fever'i aninda doldurmaz).
        public void OnGiftOpened(GiftContent content)
        {
            GiftsOpened++;
            int coins = content == GiftContent.Gem ? GiftGemCoins : content == GiftContent.CoinRain ? GiftCoinRainStandInCoins : 0;
            if (coins == 0) return;
            if (Ui != null && Ui.Session != null) Ui.Session.AddBonusCoins(coins);
            GiftCoinsAwarded += coins;
            if (Pufo != null) Pufo.Squish(Vector3.up * PickupSquish);
        }

        private void HandleRunFinished(RunResult result)
        {
            if (!(result.NewBestScore || result.NewBestDistance)) return;
            if (Audio != null) Audio.PlayNewRecord();
            if (Pufo != null) Pufo.Cheer();
        }
    }
}
