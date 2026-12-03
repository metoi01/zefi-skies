using System;
using System.Collections;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PowerUpKind = Bendrunner.Core.Chunks.PowerUpKind;

// Depodaki guclendirici kullanimi (PowerUpsManager.UseSelected / Activate) ve depo rozeti (PowerUpHud). Sahne yuklenmez;
// nesneler kodla kurulur. Kayit yalniz InMemorySaveStore'da: gercek PlayerPrefs'e dokunulmaz.
public class PowerUpUseTests
{
    private GameObject _playerObject;
    private GameObject _controllerObject;
    private GameObject _managerObject;
    private PlayerController _player;
    private PowerUpsManager _manager;
    private InMemorySaveStore _store;
    private PowerUpInventory _inventory;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.timeScale = 1f;
        _playerObject = new GameObject("TestPlayer");
        _controllerObject = new GameObject("TestPlayerController");
        _player = _controllerObject.AddComponent<PlayerController>();
        _player.player = _playerObject;

        _store = new InMemorySaveStore();
        _store.SetInt(SaveData.KeyTotalCoins, 100000);
        _inventory = new PowerUpInventory(_store);

        _managerObject = new GameObject("TestPowerUpsManager");
        _manager = _managerObject.AddComponent<PowerUpsManager>();
        _manager.Inventory = _inventory;

        GameLogic._gameState = GameLogic.GameState.Playing;
        yield return null; // Start(): PlayerController bulunur
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        UnityEngine.Object.DestroyImmediate(_managerObject);
        UnityEngine.Object.DestroyImmediate(_controllerObject);
        UnityEngine.Object.DestroyImmediate(_playerObject);
    }

    private static float DurationOf(PowerUpKind kind)
    {
        switch (kind)
        {
            case PowerUpKind.Invincible: return PowerUpConfig.InvincibleDuration;
            case PowerUpKind.CoinsDoubled: return PowerUpConfig.CoinsDoubledDuration;
            case PowerUpKind.HighJump: return PowerUpConfig.JumpDuration;
            default: return PowerUpConfig.MagnetDuration;
        }
    }

    private static void Subscribe(PowerUpKind kind, Action<float> handler, bool add)
    {
        switch (kind)
        {
            case PowerUpKind.Invincible:
                if (add) PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += handler; else PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= handler;
                break;
            case PowerUpKind.CoinsDoubled:
                if (add) PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected += handler; else PowerUpsManager.PowerUpEvents.OnCoinsDoubledPowerUpCollected -= handler;
                break;
            case PowerUpKind.HighJump:
                if (add) PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected += handler; else PowerUpsManager.PowerUpEvents.OnTripleJumpPowerUpCollected -= handler;
                break;
            default:
                if (add) PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected += handler; else PowerUpsManager.PowerUpEvents.OnMagnetPowerUpCollected -= handler;
                break;
        }
    }

    // --- Kurallar ----------------------------------------------------------------

    // KIRILIR (mutasyon): UseSelected'taki oyun-durumu kontrolu kaldirilirsa koşu disinda da etkinlesir ve adet duser.
    [TestCase(GameLogic.GameState.ReadyToStart)]
    [TestCase(GameLogic.GameState.RestartingHold)]
    public void KosuDisi_Reddedilir_AdetDusmez(GameLogic.GameState state)
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        GameLogic._gameState = state;

        Assert.AreEqual(PowerUpsManager.UseResult.NotPlaying, _manager.UseSelected());

        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Magnet));
        Assert.IsFalse(_manager.IsActive(PowerUpKind.Magnet));
    }

    [Test]
    public void Duraklatilmis_Reddedilir_AdetDusmez()
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        Time.timeScale = 0f; // duraklatma: oyun durumu Playing kalir, zaman durur

        Assert.AreEqual(PowerUpsManager.UseResult.NotPlaying, _manager.UseSelected());

        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Magnet));
        Assert.IsFalse(_manager.IsActive(PowerUpKind.Magnet));
    }

    [Test]
    public void Sersemlemisken_Reddedilir_AdetDusmez()
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        _player.Stumble.Strike(StrikeResult.Stumble);
        Assert.IsTrue(_player.Stumble.IsRecovering);

        Assert.AreEqual(PowerUpsManager.UseResult.Stunned, _manager.UseSelected());

        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Magnet));
        Assert.IsFalse(_manager.IsActive(PowerUpKind.Magnet));
    }

    [Test]
    public void AdetYoksa_HicbirSeyOlmaz()
    {
        Assert.AreEqual(PowerUpsManager.UseResult.NoStock, _manager.UseSelected());
        foreach (PowerUpKind k in new[] { PowerUpKind.Invincible, PowerUpKind.CoinsDoubled, PowerUpKind.HighJump, PowerUpKind.Magnet })
            Assert.IsFalse(_manager.IsActive(k));
    }

    [Test]
    public void EnvanterYoksa_NoInventory()
    {
        _manager.Inventory = null; // UiRoot.Instance de yok
        Assert.AreEqual(PowerUpsManager.UseResult.NoInventory, _manager.UseSelected());
    }

    // KIRILIR (mutasyon): tuketim (TryConsume) kaldirilirsa adet dusmez; Activate kaldirilirsa tur etkinlesmez.
    [TestCase(PowerUpKind.Invincible)]
    [TestCase(PowerUpKind.CoinsDoubled)]
    [TestCase(PowerUpKind.HighJump)]
    [TestCase(PowerUpKind.Magnet)]
    public void Basarili_AdetBirDuser_SureConfigeEsit_OlayTetiklenir(PowerUpKind kind)
    {
        _inventory.TryBuy(kind);
        _inventory.TryBuy(kind);
        float reported = -1f;
        int fired = 0;
        Action<float> onCollected = d => { reported = d; fired++; };
        Subscribe(kind, onCollected, true);
        try
        {
            Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
        }
        finally
        {
            Subscribe(kind, onCollected, false);
        }

        Assert.AreEqual(1, fired, "ayni PowerUpEvents olayi tam 1 kez");
        Assert.AreEqual(DurationOf(kind), reported, 0f, "olay suresi PowerUpConfig'ten");
        Assert.IsTrue(_manager.IsActive(kind));
        Assert.AreEqual(DurationOf(kind), _manager.Remaining(kind), 0.05f, "kalan sure PowerUpConfig'e esit");
        Assert.AreEqual(1, _inventory.Count(kind), "2 adetten 1 dustu");
        Assert.AreEqual(1, new PowerUpInventory(_store).Count(kind), "dusus kaydedildi");
    }

    // Dunyadaki toplamayla ayni olay: ses (AudioDirector) ve VFX (GameWiring) bu olaya abone.
    [Test]
    public void Basarili_ToplamaOlayiYayilir_SesVeVfxAyniYoldan()
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        int fired = 0;
        GameObject arg = _managerObject;
        Action<GameObject> h = go => { fired++; arg = go; };
        CollisionDetection.CollidedMagnetPowerUp += h;
        try { _manager.UseSelected(); }
        finally { CollisionDetection.CollidedMagnetPowerUp -= h; }
        Assert.AreEqual(1, fired);
        Assert.IsNull(arg, "dunyada nesne yok: null");
    }

    // KIRILIR (mutasyon): UseSelected'taki "zaten etkin" kontrolu kaldirilirsa ikinci kullanim adet dusurur.
    [Test]
    public void SeciliTurZatenAktif_Reddedilir_AdetDusmez()
    {
        _inventory.TryBuy(PowerUpKind.Invincible);
        _inventory.TryBuy(PowerUpKind.Invincible);
        Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Invincible));

        int collected = 0;
        Action<float> c = d => collected++;
        PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected += c;
        try
        {
            Assert.AreEqual(PowerUpsManager.UseResult.AlreadyActive, _manager.UseSelected());
        }
        finally
        {
            PowerUpsManager.PowerUpEvents.OnInvinciblePowerUpCollected -= c;
        }

        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Invincible), "adet DUSMEDI");
        Assert.AreEqual(0, collected, "etkinlestirme tekrarlanmadi");
        Assert.AreEqual(PowerUpConfig.InvincibleDuration, _manager.Remaining(PowerUpKind.Invincible), 0.05f, "sure yenilenmedi/kisalmadi");
    }

    // KIRILIR (mutasyon): PowerUpUseGate.TryEnter kaldirilirsa hizli ikinci tetik ikinci turu da tuketir.
    [UnityTest]
    public IEnumerator HizliIkinciTetik_Bekletmede_Reddedilir_SonraGecer()
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        _inventory.TryBuy(PowerUpKind.Invincible); // Magnet secili, ardindan Invincible'a gecer
        Assert.AreEqual(PowerUpKind.Magnet, _inventory.Selected);

        Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
        Assert.AreEqual(PowerUpKind.Invincible, _inventory.Selected);

        Assert.AreEqual(PowerUpsManager.UseResult.Cooldown, _manager.UseSelected(), "hizli ucuncu dokunus");
        Assert.AreEqual(1, _inventory.Count(PowerUpKind.Invincible));
        Assert.IsFalse(_manager.IsActive(PowerUpKind.Invincible));

        yield return new WaitForSecondsRealtime((float)PowerUpConfig.UseCooldownSeconds + 0.1f);

        Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
        Assert.AreEqual(0, _inventory.Count(PowerUpKind.Invincible));
        Assert.IsTrue(_manager.IsActive(PowerUpKind.Invincible));
    }

    [Test]
    public void YenidenBaslatma_BekletmeyiTemizler()
    {
        _inventory.TryBuy(PowerUpKind.Magnet);
        _inventory.TryBuy(PowerUpKind.Invincible);
        Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
        Assert.AreEqual(PowerUpsManager.UseResult.Cooldown, _manager.UseSelected());

        GameLogic.OnGameReset?.Invoke(); // yeni kosu: etkiler ve bekletme sifirlanir

        Assert.AreEqual(PowerUpsManager.UseResult.Activated, _manager.UseSelected());
    }

    // --- Giris baglantisi ----------------------------------------------------------

    [Test]
    public void InputManager_UsePowerUpKomutu_SeciliTuruEtkinlestirir()
    {
        _inventory.TryBuy(PowerUpKind.CoinsDoubled);

        InputManager.Inject(InputCommand.Tap);
        Assert.IsFalse(_manager.IsActive(PowerUpKind.CoinsDoubled), "Tap guclendirici kullanmaz");
        Assert.AreEqual(1, _inventory.Count(PowerUpKind.CoinsDoubled));

        InputManager.Inject(InputCommand.UsePowerUp);

        Assert.IsTrue(_manager.IsActive(PowerUpKind.CoinsDoubled));
        Assert.AreEqual(0, _inventory.Count(PowerUpKind.CoinsDoubled));
    }

    [Test]
    public void Activate_PickupYoluGibi_KuralKontroluYok_AdetDokunmaz()
    {
        Assert.IsTrue(_manager.Activate(PowerUpKind.HighJump));
        Assert.IsTrue(_manager.IsJumpBoosted());
        Assert.AreEqual(0, _inventory.Count(PowerUpKind.HighJump));
        Assert.IsFalse(_manager.Activate((PowerUpKind)99));
    }

    // --- HUD rozeti --------------------------------------------------------------

    private UiRoot _root;
    private PowerUpHud _hud;

    private ISaveStore _previousDefaultStore;

    // UiRoot.Build oturumu varsayilan depodan kurar: gercek PlayerPrefs'e hic dokunulmasin diye bellek deposu verilir.
    private void BuildUi(out InMemorySaveStore store)
    {
        _previousDefaultStore = RunSession.DefaultStore;
        RunSession.DefaultStore = new InMemorySaveStore();
        _root = UiRoot.Build();
        store = new InMemorySaveStore();
        store.SetInt(SaveData.KeyTotalCoins, 100000);
        _root.Session.Init(store);
        _root.IsPlaying = () => true;
        _root.Hud.Show();
        _hud = _root.Hud.GetComponentInChildren<PowerUpHud>(true);
        Assert.IsNotNull(_hud);
        Assert.IsNotNull(_hud.StockRoot, "depo rozeti kuruldu");
        _hud.ReducedMotion = true;
    }

    private void DestroyUi()
    {
        if (_root != null) UnityEngine.Object.DestroyImmediate(_root.gameObject);
        RunSession.DefaultStore = _previousDefaultStore;
    }

    private void TickHud(int frames)
    {
        for (int i = 0; i < frames; i++) _hud.Tick(0.016f);
    }

    [Test]
    public void HudRozeti_BosKenGizli_AdetVarkenIkonVeAdetGosterir()
    {
        BuildUi(out _);
        try
        {
            PowerUpInventory inv = _root.Session.Inventory;
            TickHud(2);
            Assert.IsFalse(_hud.StockVisible, "bosken gorunmez");

            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Magnet);
            TickHud(2);
            Assert.IsTrue(_hud.StockVisible);
            Assert.AreEqual("x2", _hud.StockCountString);
            Assert.AreEqual((int)Bendrunner.UI.PowerUpKind.Magnet, _hud.StockKind);
            Assert.AreEqual(1f, _hud.StockScale, 0f, "ReducedMotion: yerinde belirir");

            inv.TryConsume();
            TickHud(2);
            Assert.AreEqual("x1", _hud.StockCountString);

            inv.TryConsume();
            TickHud(2);
            Assert.IsFalse(_hud.StockVisible, "adet bitince gizlenir");
        }
        finally
        {
            DestroyUi();
        }
    }

    [Test]
    public void HudRozeti_DokunmaSeciliyiDegistirir()
    {
        BuildUi(out _);
        try
        {
            PowerUpInventory inv = _root.Session.Inventory;
            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Invincible);
            TickHud(2);
            Assert.AreEqual((int)Bendrunner.UI.PowerUpKind.Magnet, _hud.StockKind);

            _hud.StockButton.Press();
            TickHud(2);

            Assert.AreEqual(PowerUpKind.Invincible, inv.Selected);
            Assert.AreEqual((int)Bendrunner.UI.PowerUpKind.Invincible, _hud.StockKind);
        }
        finally
        {
            DestroyUi();
        }
    }

    [Test]
    public void HudRozeti_HudGizliyken_Gorunmez()
    {
        BuildUi(out _);
        try
        {
            _root.Session.Inventory.TryBuy(PowerUpKind.Magnet);
            _root.Hud.Hide();
            TickHud(3);
            Assert.IsFalse(_hud.StockVisible);
        }
        finally
        {
            DestroyUi();
        }
    }

    // Hareket: belirme yayla (asimli), adet dusunce kucuk sikisma ve geri yaylanma; sure/ease yok.
    [Test]
    public void HudRozeti_HareketModunda_BelirirYaylaYerlesir_AdetDusunceSikisir()
    {
        BuildUi(out _);
        try
        {
            _hud.ReducedMotion = false;
            PowerUpInventory inv = _root.Session.Inventory;
            inv.TryBuy(PowerUpKind.Magnet);
            inv.TryBuy(PowerUpKind.Magnet);

            float max = 0f;
            for (int i = 0; i < 90; i++) { _hud.Tick(0.016f); max = Mathf.Max(max, _hud.StockScale); }
            Assert.Greater(max, 1.02f, "SnappyBouncy: hafif asar");
            Assert.AreEqual(1f, _hud.StockScale, 0.01f, "yerlesir");

            inv.TryConsume();
            float min = 10f;
            for (int i = 0; i < 90; i++) { _hud.Tick(0.016f); min = Mathf.Min(min, _hud.StockScale); }
            Assert.Less(min, 0.98f, "adet dusunce kucuk sikisma");
            Assert.AreEqual(1f, _hud.StockScale, 0.01f, "geri yaylanip yerlesir");
        }
        finally
        {
            DestroyUi();
        }
    }
}
