using System.Collections;
using System.Reflection;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using CoreKind = Bendrunner.Core.Chunks.PowerUpKind;

// Shop screen in Play mode: real button presses, real frame updates (springs on unscaled time). No scene is loaded;
// UiRoot.Build builds the UI in code. Saved data lives in an in-memory store: the real PlayerPrefs are never touched.
public class ShopPlayTests
{
    private UiRoot _root;
    private InMemorySaveStore _store;
    private int _plays;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
        _root = UiRoot.Build();
        _store = new InMemorySaveStore();
        _root.Session.Init(_store);
        _root.ReducedMotion = false;
        _plays = 0;
        _root.PlayRequested += CountPlay;   // keeps Play from loading the Level scene
        _root.Menu.Show();
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null)
        {
            _root.PlayRequested -= CountPlay;
            Object.DestroyImmediate(_root.gameObject);
        }
        Time.timeScale = 1f;
        GameLogic._gameState = GameLogic.GameState.ReadyToStart;
    }

    private void CountPlay() { _plays++; }

    // UI springs run on unscaled real time; batch mode can render thousands of frames a second, so wait on real time.
    private static IEnumerator WaitFor(System.Func<bool> done, string what, float seconds = 5f)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (!done() && Time.realtimeSinceStartup < end) yield return null;
        Assert.IsTrue(done(), what);
    }

    [UnityTest]
    public IEnumerator ShopButton_OpensShop_BackCloses_PlayStillWorks()
    {
        ShopView shop = _root.Shop;
        _root.Menu.ShopButton.Press();
        Assert.IsTrue(shop.IsShown);
        Assert.IsFalse(_root.Menu.Interactable, "menu is behind the shop");
        yield return WaitFor(() => shop.SheetProgress > 0.99f && shop.CardProgress(shop.CardCount - 1) > 0.99f, "shop settles open");

        _root.Menu.Play.Press();
        Assert.AreEqual(0, _plays, "Play is not reachable while the shop is open");

        shop.BackButton.Press();
        Assert.IsFalse(shop.IsShown);
        yield return WaitFor(() => shop.SheetProgress < 0.01f, "shop settles closed");
        Assert.IsTrue(_root.Menu.Interactable);

        _root.Menu.Play.Press();
        Assert.AreEqual(1, _plays, "menu Play flow unchanged");
    }

    [UnityTest]
    public IEnumerator BuyButton_Purchases_CountersRoll_DisabledBuyShakes()
    {
        _store.SetInt(SaveData.KeyTotalCoins, 350);
        ShopView shop = _root.Shop;
        _root.OpenShop();
        yield return WaitFor(() => shop.CardProgress(shop.CardCount - 1) > 0.99f, "cards in");

        int m = shop.IndexOf(CoreKind.Magnet);
        int s = shop.IndexOf(CoreKind.Invincible);
        Assert.IsTrue(shop.BuyButton(m).interactable);
        shop.BuyButton(m).Press();
        PowerUpInventory inv = _root.Session.Inventory;
        Assert.AreEqual(1, inv.Count(CoreKind.Magnet));
        Assert.AreEqual(200, inv.Balance);
        yield return WaitFor(() => shop.BalanceString == "200" && shop.OwnedString(m) == UiStrings.Owned(1), "counters roll to the new values");
        Assert.IsTrue(shop.CardSelected(m));

        // 200 < 300: Shield's Buy is disabled; a tap shakes it and buys nothing.
        Assert.IsFalse(shop.BuyButton(s).interactable);
        shop.BuyButton(s).Press();
        float max = 0f;
        float until = Time.realtimeSinceStartup + 0.3f;
        while (Time.realtimeSinceStartup < until) { yield return null; max = Mathf.Max(max, Mathf.Abs(shop.ShakeOffset(s))); }
        Assert.Greater(max, 4f, "gentle shake on a refused tap");
        Assert.AreEqual(0, inv.Count(CoreKind.Invincible));
        Assert.AreEqual(200, inv.Balance);

        // Card tap selects an owned kind.
        int j = shop.IndexOf(CoreKind.HighJump);
        shop.BuyButton(j).Press();
        shop.CardButton(j).Press();
        Assert.AreEqual(CoreKind.HighJump, inv.Selected);

        _root.CloseShop();
        yield return WaitFor(() => _root.Menu.BalanceString == "0", "menu balance rolls to 0");
    }

    [UnityTest]
    public IEnumerator Keyboard_OpenFocusesFirstCard_TabStaysInShop_CloseReturnsToShopButton()
    {
        _store.SetInt(SaveData.KeyTotalCoins, 1000);
        EventSystem es = EventSystem.current;
        Assert.NotNull(es);
        yield return WaitFor(() => _root.Menu.StartedItemCount == _root.Menu.ItemCount, "menu in");
        _root.MoveSelection(1);
        _root.MoveSelection(1);
        Assert.AreSame(_root.Menu.ShopButton.gameObject, es.currentSelectedGameObject);
        Assert.IsTrue(_root.Menu.ShopButton.FocusRingVisible);

        _root.Menu.ShopButton.OnSubmit(new BaseEventData(es));   // Enter
        ShopView shop = _root.Shop;
        Assert.IsTrue(shop.IsShown);
        Assert.AreSame(shop.CardButton(0).gameObject, es.currentSelectedGameObject, "focus moves into the shop");
        Assert.IsTrue(shop.CardButton(0).FocusRingVisible);
        yield return null;

        for (int i = 0; i < 12; i++)
        {
            _root.MoveSelection(1);
            GameObject sel = es.currentSelectedGameObject;
            Assert.IsTrue(sel.transform.IsChildOf(shop.transform), "Tab left the shop: " + sel.name);
        }

        _root.CloseShop();
        Assert.AreSame(_root.Menu.ShopButton.gameObject, es.currentSelectedGameObject, "focus returns to Shop");
    }

    [UnityTest]
    public IEnumerator BuyingTheLastAffordableItem_KeyboardFocusMovesToTheCard_NotLost()
    {
        _store.SetInt(SaveData.KeyTotalCoins, 150);   // exactly one Magnet
        EventSystem es = EventSystem.current;
        ShopView shop = _root.Shop;
        _root.OpenShop();
        yield return null;
        int m = shop.IndexOf(CoreKind.Magnet);
        UiButton buy = shop.BuyButton(m);
        es.SetSelectedGameObject(buy.gameObject, new BaseEventData(es));   // keyboard focus: the ring shows
        Assert.IsTrue(buy.FocusRingVisible);

        buy.Press();   // Enter on Buy
        Assert.IsFalse(buy.interactable, "balance is spent: Buy is disabled");
        Assert.AreSame(shop.CardButton(m).gameObject, es.currentSelectedGameObject, "focus moved to the same card, not lost");
        Assert.IsTrue(shop.CardButton(m).FocusRingVisible, "the ring follows the focus");
        Assert.IsFalse(buy.FocusRingVisible);

        _root.MoveSelection(1);   // Tab keeps working from there
        Assert.IsTrue(es.currentSelectedGameObject.transform.IsChildOf(shop.transform));
    }

    [UnityTest]
    public IEnumerator BuyDisabledAtTheCap_FocusMovesOffIt_PointerFocusIsJustReleased()
    {
        _store.SetInt(SaveData.KeyTotalCoins, 100000);
        _store.SetInt(SaveData.KeyPowerUpCountPrefix + (int)CoreKind.Magnet, PowerUpInventory.MaxPerKind - 1);
        _root.Session.Inventory.Reload();
        EventSystem es = EventSystem.current;
        ShopView shop = _root.Shop;
        _root.OpenShop();
        yield return null;
        int m = shop.IndexOf(CoreKind.Magnet);
        UiButton buy = shop.BuyButton(m);

        // Mouse focus (no ring): the disabled Buy simply lets go.
        es.SetSelectedGameObject(buy.gameObject, new PointerEventData(es));
        Assert.IsFalse(buy.FocusRingVisible);
        buy.Press();
        Assert.AreEqual(UiStrings.BuyMax, shop.BuyLabel(m));
        Assert.IsNull(es.currentSelectedGameObject);

        // Keyboard focus at the cap of another kind: moves to its card.
        int j = shop.IndexOf(CoreKind.HighJump);
        _store.SetInt(SaveData.KeyPowerUpCountPrefix + (int)CoreKind.HighJump, PowerUpInventory.MaxPerKind - 1);
        _root.Session.Inventory.Reload();
        UiButton jumpBuy = shop.BuyButton(j);
        es.SetSelectedGameObject(jumpBuy.gameObject, new BaseEventData(es));
        jumpBuy.Press();
        Assert.IsFalse(jumpBuy.interactable);
        Assert.AreSame(shop.CardButton(j).gameObject, es.currentSelectedGameObject);
    }

    [UnityTest]
    public IEnumerator ShopView_OnDestroy_LeavesTheInventoryEvent()
    {
        PowerUpInventory inv = _root.Session.Inventory;
        _root.OpenShop();
        yield return null;
        int with = Subscribers(inv);
        Object.DestroyImmediate(_root.Shop.gameObject);
        Assert.AreEqual(with - 1, Subscribers(inv), "the destroyed shop no longer listens");
        inv.Reload();   // would throw on destroyed UI objects if it still did
    }

    private static int Subscribers(PowerUpInventory inv)
    {
        FieldInfo f = typeof(PowerUpInventory).GetField("Changed", BindingFlags.Instance | BindingFlags.NonPublic);
        var d = (System.Delegate)f.GetValue(inv);
        return d == null ? 0 : d.GetInvocationList().Length;
    }

    [UnityTest]
    public IEnumerator GamePlaying_HidesShop_AndMenuComesBackUsable()
    {
        _root.OpenShop();
        yield return null;
        Assert.IsTrue(_root.Shop.IsShown);
        GameLogic._gameState = GameLogic.GameState.Playing;
        GameLogic.Playing?.Invoke();
        Assert.IsFalse(_root.Shop.IsShown, "a restart that only sends Playing also closes the shop");
        Assert.IsFalse(_root.Menu.IsShown);
        Assert.IsTrue(_root.Hud.IsShown);
    }

    [UnityTest]
    public IEnumerator GameReset_HidesShop()
    {
        _root.OpenShop();
        yield return null;
        Assert.IsTrue(_root.Shop.IsShown);
        GameLogic.OnGameReset?.Invoke();
        Assert.IsFalse(_root.Shop.IsShown);
        Assert.IsFalse(_root.Shop.GetComponent<UnityEngine.CanvasGroup>().interactable, "the closed shop takes no touches");
    }

    [UnityTest]
    public IEnumerator GameStart_HidesShop()
    {
        _root.OpenShop();
        yield return null;
        GameLogic._gameState = GameLogic.GameState.Playing;
        GameLogic.OnGameStarted?.Invoke();
        Assert.IsFalse(_root.Shop.IsShown);
        Assert.IsFalse(_root.Menu.IsShown);
        Assert.IsTrue(_root.Hud.IsShown);
    }
}
