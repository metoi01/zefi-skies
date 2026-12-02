using System;
using Bendrunner.Audio;
using Bendrunner.Core.Chase;
using Bendrunner.Core.Motion;
using Bendrunner.Pufo;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Chaser
{
    /// <summary>
    /// Kovalayici Grumbo'nun gorunumu, HUD kenari ve sesi. Kurallar burada DEGIL: PlayerController.Stumble
    /// (StumbleState) ve CollisionDetection; bu sinif durumu okur ve olaylara (PlayerEvents.StumbleStarted / Recovered /
    /// Caught, GameLogic) tepki verir.
    ///
    /// Hareket (feel: kutle + yay + sonumleme; sure, ease, zamanlayici yok):
    ///  - Mesafe d: ChaserDistance (SoftSlowHeavy, "soft, slow, heavy"). Gorunum d'den cikar: yakinlik c = 0 iken Grumbo ekranin
    ///    alt kenarinin altinda (gizli, nesne kapali), c = 1 iken alt kenardan bakar. Oyuncunun VisualBack m arkasinda durur:
    ///    kamera 8,6 m geride ve yakin duzlem 5,5 m; daha geride kesilirdi (mesafe oyun bilgisidir, ekranda yukseklikle okunur).
    ///  - Yanal takip: SoftSlowHeavy (agir bulut oyuncunun seridine geriden gelir).
    ///  - Suzulme: govde dikey yayi AiryLoose ("airy, loose": m 0,35, 1,88 Hz, zeta 0,42); her damla kopusunda kucuk yukari durtu
    ///    (agirlik kaybi): salinim olaydan cikar.
    ///  - Kaslar LightSnappy ("light, snappy"), yanaklar LightBouncy ("light, bouncy"); hedef ofkeden (= yakinlik).
    ///  - Ciseleme damlalari: yercekimi + dogrusal surukleme (son hiz DropTerminal); dusus boyu sonunda buluta geri doner.
    ///  - Caught: Grumbo SoftSlowHeavy ile Pufo'nun ustune gelir, damlalar Pufo'ya duser; her vurus PufoRig.Stagger ile kucuk
    ///    titreme (yon sirayla degisir).
    /// Hareketi azalt: Grumbo salinmaz (govde, kas, yanak hedefte; damlalar asili, sabit), mesafe hedefe aninda (yaklasma yine
    /// gorunur), Pufo titremez, kirinti ucmaz.
    /// Ses: ChaserSynth ugultusu (yakinlikla, SFX kaydiricisi x ses acik), toparlanmada G4-C4 ezgisi (AudioDirector.PlayClip).
    /// Haksizlik guvencesi baglama noktalari: <see cref="Clearer"/> (engel -> kirinti) ve <see cref="SuppressTelegraphs"/>
    /// (yeni Drop telegraph'i ChaseTuning.TelegraphSuppressSeconds yok); ikisi de bos ise yalniz gorunum calisir.
    /// </summary>
    [DefaultExecutionOrder(ChaserDirector.ExecutionOrder)]
    public sealed class ChaserDirector : MonoBehaviour
    {
        /// <summary>
        /// LateUpdate sirasi: CameraFollow (0) ve CameraJuice (50) SONRASI, VfxDirector (100) oncesi. Yakin poz PlaneHit ile kameranin
        /// o anki konum/FOV/donusunden hesaplanir; sira tanimsizken (hepsi 0) sahne bilesen sirasina gore Grumbo bir onceki
        /// karenin kamerasini okuyup ~0,14 m asagida kalabiliyordu (goz satiri %5,6 yerine %3,9; sahneler yeniden uretilince ortaya cikti).
        /// </summary>
        public const int ExecutionOrder = 60;

        // ---- Gorunum yerlesimi (m) ----
        /// <summary>Grumbo'nun oyuncunun arkasindaki gorsel konumu (kamera yakin duzleminin onunde).</summary>
        public const float VisualBack = 2.1f;
        /// <summary>
        /// Govde merkezi yuksekligi: gizli (c = 0) ve en yakin (c = 1). Telefon karesinde (60 derece dikey FOV, kamera 5,4 m
        /// yukarida, 8,6 m geride) VisualBack derinliginde ekranin alt kenari y ~0,36 m, Pufo'nun ayaklari y ~1,32 m'ye denk:
        /// PeekY'de govde (yukseklik ~1 m) bu araliga, yuz ve kaslar gorunur, Pufo kapanmaz. HiddenY'de govdenin tepesi kenarin
        /// altinda (c &lt; ~0,3'te ekranda yok; yakinlik o aralikta yalniz HUD bandiyla okunur).
        /// </summary>
        public const float HiddenY = -0.9f;
        public const float PeekY = 0.85f;
        /// <summary>Grumbo olcegi (govde 2,3 m -&gt; ~1,7 m): alt kenardan bakarken Pufo'yu ve duraklat dugmesini ortmesin.</summary>
        public const float Scale = 0.72f;

        /// <summary>
        /// Kamera varken yakin poz kameradan hesaplanir (telefon ve masaustu ayni): c = 1'de goz satiri ekranin alt kenarindan
        /// PeekEyeViewport yukarida (&gt;= %4; HUD bandi en cok 10/320 = %3,1: bant goz satirinin ALTINDA kalir), c = 0'da govdenin
        /// tepesi alt kenarin HiddenMargin altinda. Govdenin sag kenari PauseSafeViewportX'i gecmez (duraklat dugmesi).
        /// HiddenY/PeekY: kamerasiz (test) yedek.
        /// </summary>
        public const float PeekEyeViewport = 0.055f;
        public const float HiddenMargin = 0.05f;
        public const float PauseSafeViewportX = 0.8f;
        public const float PeekFullCloseness = 0.75f;

        /// <summary>Caught: Pufo'nun ustunde govde merkezi yuksekligi ve ileri kaymasi; Pufo kadrajda tam kalir.</summary>
        public const float CaughtY = 2.5f;
        public const float CaughtForward = 0.15f;
        /// <summary>Pufo'nun tepesi (m, yol ustu): Caught'ta damlalar buraya duser.</summary>
        public const float PufoTopY = 1.35f;
        /// <summary>Caught: damlalar Pufo'nun basina toplanir (damla x araligi bu oranla daralir).</summary>
        public const float CaughtDropSpread = 0.3f;
        /// <summary>Caught: Grumbo'nun onunde/icinden gorunen coin'ler gizlenir (oyuncu cevresi, yari boyut m).</summary>
        public static readonly Vector3 CaughtCoinHideHalf = new Vector3(2.5f, 3f, 7f);
        /// <summary>Bunun altindaki yakinlikta Grumbo kapali (cizim yok).</summary>
        public const float VisibleCloseness = 0.002f;

        // ---- Ifade ----
        public const float BrowCalmDeg = 6f;
        public const float BrowAngryDeg = 26f;
        public const float CheekPuffMax = 0.4f;
        /// <summary>Damla kopusunda govdeye yukari hiz durtusu (m/sn) ve yanaga olcek durtusu (1/sn).</summary>
        public const float DropRecoil = 0.18f;
        public const float CheekHuff = 1.2f;

        // ---- Ciseleme ----
        public const float DropGravity = 9.81f;
        /// <summary>Damla son hizi (m/sn): ciseleme damlasi; surukleme katsayisi g / son hiz.</summary>
        public const float DropTerminal = 1.3f;
        public const float DropFall = 0.5f;
        public const float CaughtTremble = 0.3f;

        /// <summary>Sersemlemenin ilk karesinden toparlanma bitene dek bant en az bu yakinlikta (10 ic pikselin %30'u).</summary>
        public const float EdgeFloorWhileRecovering = 0.3f;

        /// <summary>Caught damla dusus boyu (yerel birim): govde altindan Pufo'nun tepesine.</summary>
        public static float CaughtDropFall => (CaughtY + GrumboFactory.DropHangY * Scale - PufoTopY) / Scale;

        /// <summary>Ugultu kazanci (SFX kaydiricisi x yakinlik ile carpilir).</summary>
        public const float HumGain = 0.8f;
        public const float JingleGain = 1f;

        public PlayerController Player;
        public Camera Cam;
        public ChaserEdge Edge;
        public AudioDirector Audio;
        public PufoRig Pufo;

        /// <summary>Sersemlemede engel -&gt; kirinti (GameWiring baglar: WorldStreamer/SkyDropDirector).</summary>
        public IChunkClearer Clearer;

        /// <summary>Sersemlemede yeni Drop telegraph'ini saniye kadar bastir (GameWiring baglar: SkyDropDirector).</summary>
        public Action<float> SuppressTelegraphs;

        private bool? _reduced;

        /// <summary>Hareketi azalt. Atanmadiysa MotionSettings.ReducedMotion okunur.</summary>
        public bool ReducedMotion
        {
            get { return _reduced ?? MotionSettings.ReducedMotion; }
            set { _reduced = value; }
        }

        public ChaserDistance Distance { get; } = new ChaserDistance();
        public GrumboRig Rig { get; private set; }
        public CandyCrumbs Crumbs { get; private set; }

        public bool IsCaught { get; private set; }
        public bool IsGrumboVisible => Rig != null && Rig.Root.gameObject.activeSelf;
        public float Closeness01 { get; private set; }
        public int DropHits { get; private set; }
        public int StumblesSeen { get; private set; }
        public int RecoveriesSeen { get; private set; }
        public float BrowDeg => _brow.Value;
        public float CheekScale => 1f + _cheek.Value;
        public float BodyBob => _bob.Value;
        public float HumVolume => _hum != null ? _hum.volume : 0f;
        public bool HumPlaying => _hum != null && _hum.isPlaying;
        public AudioClip HumClip => _humClip;
        public AudioClip JingleClip => _jingleClip;

        private readonly Spring _x = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _bob = SpringPresets.Create(SpringPreset.AiryLoose);
        private readonly Spring _brow = SpringPresets.Create(SpringPreset.LightSnappy, BrowCalmDeg);
        private readonly Spring _cheek = SpringPresets.Create(SpringPreset.LightBouncy);
        private readonly Spring3 _caughtPos = new Spring3(3f, 224f, 45f); // SoftSlowHeavy (m 3, k 224, c 45)
        private float[] _dropS, _dropV;
        private int _trembleSide = 1;
        private AudioSource _hum;
        private CameraJuice _juice;
        /// <summary>Coin gizleme tamponu: 64'te yogun sahnede (engel, yol, ada, pad collider'lari) coin tampondan tasabiliyordu.</summary>
        public const int CoinBufferSize = 256;
        private static readonly Collider[] CoinBuffer = new Collider[CoinBufferSize];
        private AudioClip _humClip, _jingleClip;
        private bool _subscribed;
        private Action<Vector3> _spawnCrumb; // Crumbs.Spawn delegesi bir kez (her sersemlemede tahsis yok)

        /// <summary>
        /// Tek cagri kurulum (GameWiring.Awake): host altina Grumbo + kirinti havuzu + ses kaynagi kurar, HUD kenarini
        /// (HudView.ChaserEdge) ve AudioDirector'i baglar. Pufo, oyuncunun "Pufo" cocugundan bulunur.
        /// </summary>
        public static ChaserDirector Install(GameObject host, PlayerController player, Camera cam, HudView hud = null, AudioDirector audio = null)
        {
            var d = host.AddComponent<ChaserDirector>();
            d.Setup(player, cam, hud != null ? hud.ChaserEdge : null, audio);
            return d;
        }

        public void Setup(PlayerController player, Camera cam, ChaserEdge edge, AudioDirector audio)
        {
            Player = player;
            Cam = cam;
            Edge = edge;
            Audio = audio;
            if (Pufo == null && player != null)
            {
                Transform body = player.player != null ? player.player.transform : player.transform;
                Transform v = body.Find("Pufo");
                if (v != null) Pufo = v.GetComponent<PufoRig>();
            }
            if (cam != null) _juice = cam.GetComponent<CameraJuice>();
            if (Rig == null)
            {
                Rig = GrumboFactory.Build(transform);
                Rig.Root.localScale = new Vector3(Scale, Scale, Scale);
                Crumbs = new CandyCrumbs(transform, player != null ? player.FloorY : 0f);
                int n = Rig.Drops.Length;
                _dropS = new float[n];
                _dropV = new float[n];
                _humClip = ChaserSynth.CreateHumClip();
                _jingleClip = ChaserSynth.CreateJingleClip();
                _hum = gameObject.AddComponent<AudioSource>();
                _hum.playOnAwake = false;
                _hum.loop = true;
                _hum.spatialBlend = 0f;
                _hum.clip = _humClip;
                _hum.volume = 0f;
            }
            ResetChase();
        }

        private void OnEnable()
        {
            if (_subscribed) return;
            PlayerEvents.StumbleStarted += HandleStumbleStarted;
            PlayerEvents.Recovered += HandleRecovered;
            PlayerEvents.Caught += HandleCaught;
            GameLogic.OnGameReset += ResetChase;
            GameLogic.Playing += HandlePlaying;
            _subscribed = true;
        }

        private void OnDisable()
        {
            if (!_subscribed) return;
            PlayerEvents.StumbleStarted -= HandleStumbleStarted;
            PlayerEvents.Recovered -= HandleRecovered;
            PlayerEvents.Caught -= HandleCaught;
            GameLogic.OnGameReset -= ResetChase;
            GameLogic.Playing -= HandlePlaying;
            _subscribed = false;
        }

        private void OnDestroy()
        {
            if (_humClip != null) Destroy(_humClip);
            if (_jingleClip != null) Destroy(_jingleClip);
            _humClip = null;
            _jingleClip = null;
        }

        // ---- olaylar ----

        private void HandleStumbleStarted(float playerZ, float speed)
        {
            StumblesSeen++;
            if (Crumbs != null) Crumbs.ReducedMotion = ReducedMotion;
            if (Clearer != null && Crumbs != null)
                Clearer.ClearObstaclesInRange(playerZ, playerZ + Mathf.Max(0f, speed) * ChaseTuning.ClearLeadSeconds, _spawnCrumb ?? (_spawnCrumb = Crumbs.Spawn));
            if (SuppressTelegraphs != null) SuppressTelegraphs(ChaseTuning.TelegraphSuppressSeconds);
            if (Edge != null) Edge.NotifyStumble();
            if (!ReducedMotion)
            {
                _cheek.Impulse(CheekHuff);
                if (_juice != null) _juice.Nudge(); // ince kamera durtusu (CameraJuice kendi ReducedMotion'una da bakar)
            }
        }

        private void HandleRecovered()
        {
            RecoveriesSeen++;
            if (Edge != null) Edge.NotifyRecovered();
            if (Audio != null) Audio.PlayClip(_jingleClip, JingleGain);
        }

        private void HandleCaught()
        {
            IsCaught = true;
            DropHits = 0;
            if (Rig != null)
            {
                Rig.Root.gameObject.SetActive(true);
                _caughtPos.Snap(Rig.Root.position);
                // Damlalar yeni dusus boyuna gore yeniden dizilir (Pufo'ya sirayla duser).
                for (int i = 0; i < _dropS.Length; i++) SeedDrop(i, CaughtDropFall);
            }
            if (Edge != null) Edge.Hide();
            HideCoinsAround();
        }

        // Caught: oyuncu cevresindeki coin'ler gizlenir (Grumbo'nun icinden/ustunden "boynuz" gibi gorunuyordu). Kosu bitti;
        // yeni kosuda dunya bastan kurulur (CoinPickup.ResetPickup gorunurlugu geri acar). Tek seferlik, ayirmasiz.
        private void HideCoinsAround()
        {
            if (Player != null) HideCoinsAround(PlayerPos);
        }

        /// <summary>Oyuncu (p) cevresindeki (CaughtCoinHideHalf) coin'leri gizler; yalniz "Coin" etiketli collider'lar sayilir. Donen: gizlenen coin.</summary>
        public static int HideCoinsAround(Vector3 p)
        {
            int n = Physics.OverlapBoxNonAlloc(p + new Vector3(0f, CaughtCoinHideHalf.y, CaughtCoinHideHalf.z * 0.5f), CaughtCoinHideHalf,
                CoinBuffer, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            int hidden = 0;
            for (int i = 0; i < n; i++)
            {
                Collider c = CoinBuffer[i];
                if (c == null || !c.CompareTag(CoinFactory.CoinTag)) continue;
                CoinPickup coin = c.GetComponentInParent<CoinPickup>();
                if (coin == null) continue;
                PickupVisibility.Set(coin.gameObject, false);
                hidden++;
            }
            return hidden;
        }

        private void HandlePlaying()
        {
            if (IsCaught || Distance.Distance < ChaseTuning.HiddenDistance) ResetChase();
        }

        /// <summary>Yeni kosu: Grumbo gizli, mesafe 14 m, ifade sakin, kenar ve kirintilar temiz.</summary>
        public void ResetChase()
        {
            IsCaught = false;
            Closeness01 = 0f;
            DropHits = 0;
            Distance.Reset();
            _bob.Snap(0f);
            _brow.Snap(BrowCalmDeg);
            _cheek.Snap(0f);
            if (Player != null)
            {
                Vector3 p = PlayerPos;
                _x.Snap(p.x);
            }
            if (_dropS != null)
                for (int i = 0; i < _dropS.Length; i++) SeedDrop(i, DropFall);
            if (Rig != null) Rig.Root.gameObject.SetActive(false);
            if (Crumbs != null) Crumbs.Clear();
            if (Edge != null) Edge.Hide();
            if (_hum != null) { _hum.volume = 0f; if (_hum.isPlaying) _hum.Stop(); }
        }

        // Damlalar esit aralikli fazla baslar (ayni anda kopmazlar): s = boy x i / n, v = o dususun hizi (surukleme yok sayilir).
        private void SeedDrop(int i, float fall)
        {
            float s = fall * i / _dropS.Length;
            _dropS[i] = s;
            _dropV[i] = Mathf.Min(DropTerminal, Mathf.Sqrt(2f * DropGravity * s));
        }

        private Vector3 PlayerPos
        {
            get
            {
                Transform t = Player.player != null ? Player.player.transform : Player.transform;
                return t.position;
            }
        }

        // ---- kare ----

        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Bir adim (LateUpdate; testler elle cagirabilir).</summary>
        public void Tick(float dt)
        {
            if (Rig == null || Player == null) return;
            bool rm = ReducedMotion;
            bool playing = GameLogic._gameState == GameLogic.GameState.Playing;
            Vector3 p = PlayerPos;
            float ground = Player.FloorY; // oyuncunun zemini (vagon guvertesinde yukselir; Ground null iken groundY)

            if (!IsCaught && playing) Distance.Tick(Player.Stumble, dt, rm);
            float c = IsCaught ? 1f : Distance.Closeness01;
            Closeness01 = c;

            bool visible = IsCaught || c > VisibleCloseness;
            if (Rig.Root.gameObject.activeSelf != visible) Rig.Root.gameObject.SetActive(visible);

            // Yanal takip (agir bulut), konum. Hedef x duraklat dugmesinin guvenli alanina binmez.
            float zPlane = p.z - VisualBack;
            float peekY = ground + PeekY, hiddenY = ground + HiddenY, maxX = float.PositiveInfinity;
            if (Cam != null)
            {
                // Goz satiri on yuzde (kameraya yakin): isin goz derinliginde kesilir.
                peekY = PlaneHit(0.5f, PeekEyeViewport, zPlane + GrumboFactory.EyeZ * Scale).y - GrumboFactory.EyeY * Scale;
                hiddenY = PlaneHit(0.5f, -HiddenMargin, zPlane).y - GrumboFactory.BodyTopY * Scale;
                maxX = PlaneHit(PauseSafeViewportX, PeekEyeViewport, zPlane).x - GrumboFactory.BodyHalfWidth * Scale;
            }
            float tx = Mathf.Min(p.x, maxX);
            float x = rm ? tx : _x.Step(tx, dt);
            if (rm) _x.Snap(tx);
            // Yakin poz yakinligin ust bandinda (c >= PeekFullCloseness) tam tutulur: yuz toparlanmanin ilk ~2 sn'sinde gorunur.
            var chase = new Vector3(x, Mathf.Lerp(hiddenY, peekY, Mathf.Clamp01(c / PeekFullCloseness)), zPlane);
            Vector3 pos;
            if (IsCaught)
            {
                var over = new Vector3(p.x, ground + CaughtY, p.z + CaughtForward);
                if (rm) _caughtPos.Snap(over);
                pos = rm ? over : _caughtPos.Step(over, dt);
            }
            else
            {
                _caughtPos.Snap(chase);
                pos = chase;
            }
            Rig.Root.position = pos;
            Rig.Root.rotation = Quaternion.identity;

            // Ifade: ofke = yakinlik (Caught'ta tam).
            float anger = c;
            float browT = Mathf.Lerp(BrowCalmDeg, BrowAngryDeg, anger);
            float cheekT = CheekPuffMax * anger;
            if (rm)
            {
                _brow.Snap(browT);
                _cheek.Snap(cheekT);
                _bob.Snap(0f);
            }
            else
            {
                _brow.Step(browT, dt);
                _cheek.Step(cheekT, dt);
                _bob.Step(0f, dt);
            }
            if (visible) ApplyPose(rm, dt);

            if (Crumbs != null) Crumbs.Tick(dt, Cam != null ? Cam.transform.rotation : Quaternion.identity);
            // Bant: sersemlemenin ilk karesinden toparlanma bitene dek en az %30 (yazi ile ayni anda gorunur), sonra yakinlik.
            float band = Player.Stumble.IsRecovering ? Mathf.Max(EdgeFloorWhileRecovering, c) : c;
            if (Edge != null && !IsCaught) Edge.Tick(playing ? band : 0f, dt);
            // Duraklatmada (timeScale 0) ugultu susar.
            UpdateHum(playing && Time.timeScale > 0f ? c : 0f);
        }

        // Kameranin viewport (vx, vy) isininin z = zPlane duzlemini kestigi nokta.
        private Vector3 PlaneHit(float vx, float vy, float zPlane)
        {
            Ray r = Cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
            float t = Mathf.Abs(r.direction.z) > 1e-4f ? (zPlane - r.origin.z) / r.direction.z : 0f;
            return r.origin + r.direction * t;
        }

        private void ApplyPose(bool rm, float dt)
        {
            Rig.Body.localPosition = new Vector3(0f, _bob.Value, 0f);
            float a = _brow.Value;
            Rig.BrowL.localRotation = Quaternion.Euler(0f, 0f, -a);  // ic uclar asagi: catik kas
            Rig.BrowR.localRotation = Quaternion.Euler(0f, 0f, a);
            float cs = Mathf.Max(0.5f, 1f + _cheek.Value);
            Rig.CheekL.localScale = new Vector3(cs, cs, cs);
            Rig.CheekR.localScale = new Vector3(cs, cs, cs);

            float fall = IsCaught ? CaughtDropFall : DropFall;
            for (int i = 0; i < Rig.Drops.Length; i++)
            {
                float s = 0f;
                if (!rm)
                {
                    // Yercekimi + dogrusal surukleme: v' = g - (g / vt) v (son hiz vt). Kopunca buluta doner.
                    float v = _dropV[i] + (DropGravity - DropGravity / DropTerminal * _dropV[i]) * dt;
                    s = _dropS[i] + v * dt;
                    if (s >= fall)
                    {
                        s = 0f;
                        v = 0f;
                        _bob.Impulse(DropRecoil);
                        _cheek.Impulse(CheekHuff * 0.25f);
                        if (IsCaught) HitPufo();
                    }
                    _dropS[i] = s;
                    _dropV[i] = v;
                }
                // Caught: damlalar Pufo'nun basina toplanir (Pufo'nun yerel x'i etrafinda dar aralik).
                float dx = GrumboFactory.DropX[i];
                if (IsCaught) dx = (Player.player != null ? Player.player.transform.position.x - Rig.Root.position.x : 0f) / Scale + dx * CaughtDropSpread;
                Rig.Drops[i].localPosition = new Vector3(dx, GrumboFactory.DropHangY - s, 0f);
            }
        }

        // Caught: damla Pufo'ya degdi -> kucuk titreme (sirayla sag/sol).
        private void HitPufo()
        {
            DropHits++;
            if (Pufo != null) Pufo.Stagger(_trembleSide, CaughtTremble);
            _trembleSide = -_trembleSide;
        }

        private void UpdateHum(float closeness)
        {
            if (_hum == null) return;
            bool soundOn = Audio == null || (Audio.IsEnabled && !Audio.IsLocked);
            float vol = soundOn ? Mathf.Clamp01(AudioLevels.Sfx * HumGain * closeness) : 0f;
            _hum.volume = vol;
            if (vol > 0f && !_hum.isPlaying) _hum.Play();
            else if (vol <= 0f && _hum.isPlaying) _hum.Stop();
        }
    }
}
