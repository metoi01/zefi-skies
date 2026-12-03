using System.Collections.Generic;
using Bendrunner.Core.Score;
using Bendrunner.Core.Visual;
using Bendrunner.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using CoreKind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Shop screen structure and state (no Play mode: the build is UiRoot.Build itself). Saved data goes to the in-memory
    /// store PrefsIsolation installs; the real PlayerPrefs/registry are never written.
    /// </summary>
    public class ShopViewTests
    {
        private readonly PrefsIsolation _prefs = new PrefsIsolation();
        private UiRoot _root;
        private ISaveStore _store;

        [SetUp]
        public void SetUp()
        {
            _prefs.Begin();
            _store = RunSession.DefaultStore;
            _root = UiRoot.Build();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (_root != null) Object.DestroyImmediate(_root.gameObject);
                GameObject es = GameObject.Find("EventSystem");
                if (es != null) Object.DestroyImmediate(es);
            }
            finally
            {
                _prefs.End();
            }
        }

        private ShopView Shop { get { return _root.Shop; } }
        private PowerUpInventory Inv { get { return _root.Session.Inventory; } }

        private void Earn(int coins)
        {
            _store.SetInt(SaveData.KeyTotalCoins, _store.GetInt(SaveData.KeyTotalCoins, 0) + coins);
        }

        private void Open()
        {
            _root.Menu.Show();
            _root.OpenShop();
        }

        private int Index(CoreKind kind) { return Shop.IndexOf(kind); }

        // --- Structure ------------------------------------------------------------------

        [Test]
        public void FourCards_OneOfEachKind_WithBuyButton()
        {
            Assert.AreEqual(4, Shop.CardCount);
            var kinds = new HashSet<CoreKind>();
            for (int i = 0; i < Shop.CardCount; i++)
            {
                kinds.Add(Shop.CardKind(i));
                Assert.NotNull(Shop.BuyButton(i));
                Assert.AreEqual(UiStrings.Buy, Shop.BuyLabel(i));
                Assert.AreEqual(UiKit.FormatInt(ShopTuning.Price(Shop.CardKind(i))), Shop.PriceString(i));
            }
            Assert.AreEqual(4, kinds.Count);
        }

        [Test]
        public void MenuHasShopButtonAndBalance_ShopStartsHidden()
        {
            Assert.NotNull(_root.Menu.ShopButton);
            Assert.AreEqual(UiStrings.Shop, _root.Menu.ShopButton.LabelText);
            Assert.AreEqual("0", _root.Menu.BalanceString);
            Assert.IsFalse(Shop.IsShown);
            Assert.AreEqual(0f, Shop.SheetProgress, 1e-4f);
        }

        [Test]
        public void ShopButtons_TouchTargetAtLeast44pt()
        {
            int n = 0;
            foreach (UiButton b in Shop.GetComponentsInChildren<UiButton>(true))
            {
                n++;
                Vector2 size = ((RectTransform)b.transform).sizeDelta;
                Assert.GreaterOrEqual(Mathf.Min(size.x, size.y), 122f, b.name);
            }
            Assert.AreEqual(9, n, "4 cards, 4 Buy, Back");
            Vector2 shop = ((RectTransform)_root.Menu.ShopButton.transform).sizeDelta;
            Assert.GreaterOrEqual(Mathf.Min(shop.x, shop.y), 122f);
        }

        [Test]
        public void Sheet_FitsDesktopFrame_AndCardsStayInsideSheet()
        {
            // 1280x720 gives the shortest frame: 1080 x 1920 canvas units. Reduced motion: everything at rest.
            _root.ReducedMotion = true;
            Open();
            Assert.LessOrEqual(ShopView.SheetHeight, 1920f - 2f * 48f);
            Assert.LessOrEqual(ShopView.SheetWidth, 1080f - 2f * 48f);
            var sheet = (RectTransform)Shop.transform.Find("Sheet");
            Rect bounds = new Rect(-ShopView.SheetWidth * 0.5f, -ShopView.SheetHeight * 0.5f, ShopView.SheetWidth, ShopView.SheetHeight);
            var rects = new List<RectTransform>();
            for (int i = 0; i < Shop.CardCount; i++) rects.Add((RectTransform)Shop.CardButton(i).transform);
            rects.Add((RectTransform)Shop.BackButton.transform);
            Rect prev = default;
            for (int i = 0; i < rects.Count; i++)
            {
                RectTransform rt = rects[i];
                Vector2 p = rt.anchoredPosition;
                if (rt.parent != sheet) p += ((RectTransform)rt.parent).anchoredPosition;
                Rect r = new Rect(p - rt.sizeDelta * 0.5f, rt.sizeDelta);
                Assert.IsTrue(bounds.Contains(r.min) && bounds.Contains(r.max), rt.name + " leaves the sheet: " + r);
                if (i > 0) Assert.IsFalse(r.Overlaps(prev), rt.name + " overlaps the item above");
                prev = r;
            }
        }

        // --- Texts fit their boxes (phone, desktop frame, 1x) ------------------------------

        [Test]
        public void Texts_FitTheirBoxes_Phone390_Desktop1280_AndOneX()
        {
            // Worst cases: two-digit counts, the widest hint, a six-figure balance.
            var texts = new List<Text>(Shop.GetComponentsInChildren<Text>(true));
            texts.Add(_root.Menu.ShopButton.GetComponentInChildren<Text>(true));
            foreach (Text t in texts)
            {
                if (t.name == "Owned") t.text = UiStrings.Owned(99);
                if (t.name == "Count") t.text = "999,999";
            }

            int checkedCount = 0;
            foreach (float px in new[] { 390f, 405f, 1080f })
            {
                float s = px / SafeFrame.ReferenceWidth;
                foreach (Text t in texts)
                {
                    if (string.IsNullOrEmpty(t.text)) continue;
                    var pt = t.GetComponent<UiPixelText>();
                    t.fontSize = UiPixelText.SnappedFontSize(pt.Pixels, s, pt.Digits);
                    Vector2 box = t.rectTransform.rect.size;
                    if (t.horizontalOverflow == HorizontalWrapMode.Wrap)
                    {
                        Assert.LessOrEqual(t.preferredHeight, box.y + 0.5f, t.name + " '" + t.text + "' too tall @" + px);
                    }
                    else if (t.transform.parent.GetComponent<HorizontalLayoutGroup>() != null)
                    {
                        // Sized by its row (price: coin + digits): the whole row must fit the row's box.
                        var row = (RectTransform)t.transform.parent;
                        var hl = row.GetComponent<HorizontalLayoutGroup>();
                        float sum = 0f;
                        int kids = 0;
                        foreach (RectTransform child in row)
                        {
                            var le = child.GetComponent<LayoutElement>();
                            float cw = child == t.rectTransform ? t.preferredWidth : (le != null ? le.preferredWidth : child.rect.width);
                            sum += cw;
                            kids++;
                        }
                        sum += hl.spacing * (kids - 1) + hl.padding.horizontal;
                        Assert.LessOrEqual(sum, row.rect.width + 0.5f, row.name + " row overflows @" + px);
                    }
                    else
                    {
                        float w = t.preferredWidth;
                        TestContext.WriteLine(t.name + " @" + px + ": " + w.ToString("F0") + " / " + box.x);
                        Assert.LessOrEqual(w, box.x + 0.5f, t.name + " '" + t.text + "' overflows @" + px);
                    }
                    checkedCount++;
                }
            }
            Assert.Greater(checkedCount, 40);
        }

        [Test]
        public void ShopStrings_AsciiEnglish_Short()
        {
            foreach (string s in new[] { UiStrings.Shop, UiStrings.Back, UiStrings.Buy, UiStrings.BuyMax, UiStrings.Selected,
                                         UiStrings.ShopHintEmpty, UiStrings.ShopHintBuy, UiStrings.ShopHintSelect, UiStrings.ShopUseInfo,
                                         UiStrings.EffectMagnet, UiStrings.EffectDoubleCoins, UiStrings.EffectHighJump, UiStrings.EffectShield })
            {
                Assert.LessOrEqual(s.Length, 40, s);
                foreach (char c in s) Assert.Less((int)c, 128, s);
            }
            Assert.AreEqual("Collect coins in a run\nto buy power-ups", UiStrings.ShopHintEmpty);
            Assert.AreEqual("Owned: 3", UiStrings.Owned(3));
        }

        // --- State ---------------------------------------------------------------------------

        [Test]
        public void ZeroBalance_EveryBuyDisabled_PricesDimmedButShown_HintExplains()
        {
            Open();
            Assert.AreEqual("0", Shop.BalanceString);
            Assert.AreEqual(UiStrings.ShopHintEmpty, Shop.HintString, "nothing owned, nothing affordable");
            Assert.AreEqual(UiStrings.ShopUseInfo, Shop.InfoString);
            for (int i = 0; i < Shop.CardCount; i++)
            {
                Assert.IsFalse(Shop.BuyButton(i).interactable, "Buy " + i + " must be disabled with no coins");
                Assert.IsTrue(Shop.PriceDimmed(i));
                Assert.IsFalse(string.IsNullOrEmpty(Shop.PriceString(i)));
                Assert.AreEqual(UiStrings.Owned(0), Shop.OwnedString(i));
                Assert.IsFalse(Shop.CardSelected(i));
            }
        }

        [Test]
        public void PartialBalance_OnlyAffordableBuysEnabled()
        {
            Earn(260);   // Magnet 150, Jump 200, Double 250 yes; Shield 300 no
            Open();
            Assert.AreEqual("260", Shop.BalanceString);
            Assert.AreEqual(UiStrings.ShopHintBuy, Shop.HintString, "coins but nothing owned: tell them to buy, not to pick");
            Assert.AreNotEqual(UiStrings.ShopHintSelect, Shop.HintString);
            Assert.IsTrue(Shop.BuyButton(Index(CoreKind.Magnet)).interactable);
            Assert.IsTrue(Shop.BuyButton(Index(CoreKind.HighJump)).interactable);
            Assert.IsTrue(Shop.BuyButton(Index(CoreKind.CoinsDoubled)).interactable);
            Assert.IsFalse(Shop.BuyButton(Index(CoreKind.Invincible)).interactable, "300 > 260: Buy disabled");
            Assert.IsTrue(Shop.PriceDimmed(Index(CoreKind.Invincible)));
            Assert.IsFalse(Shop.PriceDimmed(Index(CoreKind.Magnet)));
        }

        [Test]
        public void Buy_RollsCounters_SelectsFirstKind_ThenDisablesWhenBalanceRunsOut()
        {
            Earn(320);
            Open();
            int m = Index(CoreKind.Magnet);
            Assert.IsTrue(Shop.Buy(m));
            Assert.AreEqual(1, Inv.Count(CoreKind.Magnet));
            Assert.AreEqual(170, Inv.Balance);

            // Mid-roll: the shown balance sits between the old and the new value.
            _root.Advance(0.03f, 8);
            int mid = int.Parse(Shop.BalanceString.Replace(",", ""));
            Assert.Less(mid, 320);
            Assert.Greater(mid, 170);

            _root.Advance(1f);
            Assert.AreEqual("170", Shop.BalanceString);
            Assert.AreEqual(UiStrings.Owned(1), Shop.OwnedString(m));
            Assert.IsTrue(Shop.CardSelected(m), "first purchase is the selected kind");
            Assert.AreEqual(1f, Shop.MarkerLevel(m), 0.01f);
            Assert.IsTrue(Shop.BuyButton(m).interactable, "170 >= 150");
            Assert.IsFalse(Shop.BuyButton(Index(CoreKind.HighJump)).interactable, "170 < 200");

            Assert.IsTrue(Shop.Buy(m));
            _root.Advance(1f);
            Assert.AreEqual("20", Shop.BalanceString);
            Assert.AreEqual(UiStrings.Owned(2), Shop.OwnedString(m));
            Assert.IsFalse(Shop.BuyButton(m).interactable, "20 < 150");
            Assert.IsFalse(Shop.Buy(m), "refused");
            Assert.AreEqual(2, Inv.Count(CoreKind.Magnet));
        }

        [Test]
        public void Buy_GivesTheIconASmallPulse()
        {
            Earn(150);
            Open();
            int m = Index(CoreKind.Magnet);
            Shop.Buy(m);
            float max = 1f;
            for (int i = 0; i < 60; i++) { _root.Advance(1f / 120f, 1); max = Mathf.Max(max, Shop.IconScale(m)); }
            Assert.Greater(max, 1.02f, "confirm pulse");
            Assert.Less(max, 1.2f, "small, not showy");
            _root.Advance(2f);
            Assert.AreEqual(1f, Shop.IconScale(m), 1e-3f);
        }

        [Test]
        public void Refused_ShakesGently_ThenSettles()
        {
            Open();
            int s = Index(CoreKind.Invincible);
            Shop.Refuse(s);
            float max = 0f;
            for (int i = 0; i < 120; i++) { _root.Advance(1f / 120f, 1); max = Mathf.Max(max, Mathf.Abs(Shop.ShakeOffset(s))); }
            Assert.Greater(max, 8f, "visible shake");
            Assert.Less(max, 40f, "gentle shake");
            _root.Advance(2f);
            Assert.AreEqual(0f, Shop.ShakeOffset(s), 0.5f);
        }

        [Test]
        public void AtCap99_BuyShowsMax_AndIsDisabled()
        {
            Earn(100000);
            _store.SetInt(SaveData.KeyPowerUpCountPrefix + (int)CoreKind.Magnet, PowerUpInventory.MaxPerKind);
            Inv.Reload();
            Open();
            int m = Index(CoreKind.Magnet);
            Assert.AreEqual(UiStrings.BuyMax, Shop.BuyLabel(m));
            Assert.IsFalse(Shop.BuyButton(m).interactable);
            Assert.IsFalse(Shop.PriceDimmed(m), "price is not dimmed for Max: balance is fine");
            Assert.AreEqual(UiStrings.Owned(99), Shop.OwnedString(m));
            Assert.AreEqual(UiStrings.Buy, Shop.BuyLabel(Index(CoreKind.HighJump)));
            Assert.IsTrue(Shop.BuyButton(Index(CoreKind.HighJump)).interactable);
        }

        [Test]
        public void CardTap_SelectsOwnedKind_IgnoresKindsWithNoStock()
        {
            Earn(1000);
            Open();
            int m = Index(CoreKind.Magnet), j = Index(CoreKind.HighJump), s = Index(CoreKind.Invincible);
            Shop.Buy(m);
            Shop.Buy(j);
            Assert.AreEqual(CoreKind.Magnet, Inv.Selected);

            Assert.IsTrue(Shop.SelectCard(j));
            Assert.AreEqual(CoreKind.HighJump, Inv.Selected);
            Assert.IsTrue(Shop.CardSelected(j));
            Assert.IsFalse(Shop.CardSelected(m));

            Assert.IsFalse(Shop.SelectCard(s), "no Shield in stock");
            Assert.AreEqual(CoreKind.HighJump, Inv.Selected);

            _root.Advance(1f);
            Assert.AreEqual(1f, Shop.MarkerLevel(j), 0.01f);
            Assert.AreEqual(0f, Shop.MarkerLevel(m), 0.01f);
        }

        // --- Hint: three states -------------------------------------------------------------------

        [Test]
        public void Hint_NothingOwned_PicksBetweenCollectAndBuy_ByAffordability()
        {
            Assert.AreEqual(UiStrings.ShopHintEmpty, ShopView.HintFor(0, false));
            Assert.AreEqual(UiStrings.ShopHintBuy, ShopView.HintFor(0, true));
            Assert.AreEqual(UiStrings.ShopHintSelect, ShopView.HintFor(1, false), "owning something wins over affordability");
            Assert.AreEqual(UiStrings.ShopHintSelect, ShopView.HintFor(3, true));
        }

        [Test]
        public void Hint_FollowsPurchases_BuyThenSelect_AndBackWhenStockRunsOut()
        {
            Earn(150);
            Open();
            Assert.AreEqual(UiStrings.ShopHintBuy, Shop.HintString);
            Assert.IsTrue(Shop.Buy(Index(CoreKind.Magnet)));
            Assert.AreEqual(UiStrings.ShopHintSelect, Shop.HintString, "something owned: tapping a card now does something");

            // The only item is used up in a run: no stock, balance 0 -> collect coins again.
            Assert.IsNotNull(Inv.TryConsume());
            Assert.AreEqual(UiStrings.ShopHintEmpty, Shop.HintString);
        }

        [Test]
        public void Hint_BalanceButNothingOwned_NeverClaimsYouOwnSomething()
        {
            Earn(5000);
            Open();
            StringAssert.DoesNotContain("own", Shop.HintString);
            Assert.AreEqual(UiStrings.ShopHintBuy, Shop.HintString);
        }

        [Test]
        public void Hints_FitPhone390_Desktop1280_AndOneX_WithoutAnOrphanWord()
        {
            Text hint = Shop.transform.Find("Sheet/Hint").GetComponent<Text>();
            var pt = hint.GetComponent<UiPixelText>();
            foreach (string text in new[] { UiStrings.ShopHintEmpty, UiStrings.ShopHintBuy, UiStrings.ShopHintSelect })
            {
                foreach (float px in new[] { 390f, 405f, 1080f })
                {
                    hint.text = text;
                    hint.fontSize = UiPixelText.SnappedFontSize(pt.Pixels, px / SafeFrame.ReferenceWidth, pt.Digits);
                    Vector2 box = hint.rectTransform.rect.size;
                    var gen = new TextGenerator();
                    gen.Populate(text, hint.GetGenerationSettings(box));
                    IList<UILineInfo> lines = gen.lines;
                    var shown = new List<string>();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        int from = lines[i].startCharIdx;
                        int to = i + 1 < lines.Count ? lines[i + 1].startCharIdx : text.Length;
                        shown.Add(text.Substring(from, to - from).Trim());
                    }
                    TestContext.WriteLine("'" + text + "' @" + px + ": " + string.Join(" | ", shown));
                    Assert.LessOrEqual(hint.preferredHeight, box.y + 0.5f, "too tall @" + px + ": " + text);
                    Assert.LessOrEqual(shown.Count, 2, "more than two lines @" + px + ": " + text);
                    if (shown.Count > 1)
                    {
                        foreach (string line in shown)
                            Assert.GreaterOrEqual(line.Split(' ').Length, 2, "orphan word '" + line + "' @" + px + ": " + text);
                    }
                }
            }
        }

        // --- Idle: no per-frame work, no per-frame allocation --------------------------------------

        // Mono heap growth across the action. A collection in between would hide growth, so the run repeats until none
        // happened. (GC.GetAllocatedBytesForCurrentThread reads 0 on Unity's Mono, so it cannot be the meter:
        // AllocationMeter_SeesAKnownAllocation guards the meter itself.)
        private static long AllocatedAfter(System.Action action)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int collections = System.GC.CollectionCount(0);
                long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                action();
                long grown = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before;
                if (System.GC.CollectionCount(0) == collections) return grown;
            }
            Assert.Fail("the collector kept running during the measurement");
            return -1;
        }

        private static object _sink;

        [Test]
        public void AllocationMeter_SeesAKnownAllocation_SoZeroMeansZero()
        {
            long bytes = AllocatedAfter(() => { for (int i = 0; i < 100; i++) _sink = new byte[1024]; });
            Assert.GreaterOrEqual(bytes, 100L * 1024, "the meter must register allocations, or the zero-allocation checks prove nothing");
        }

        [Test]
        public void HiddenShop_IdleFrames_DoNoWork_AndAllocateNothing()
        {
            // The shop lives in the game scene too (hidden): its Update must cost nothing there.
            for (int i = 0; i < 20; i++) Shop.Tick(1f / 60f);   // warm-up frames are excluded
            int applies = Shop.ApplyCount;
            long bytes = AllocatedAfter(() => { for (int i = 0; i < 300; i++) Shop.Tick(1f / 60f); });
            Assert.AreEqual(0L, bytes, "a hidden, settled shop allocates nothing per frame");
            Assert.AreEqual(applies, Shop.ApplyCount, "a hidden, settled shop writes nothing per frame");
        }

        [Test]
        public void OpenSettledShop_IdleFrames_DoNoWork_AndAllocateNothing()
        {
            Earn(400);
            Open();
            Shop.Buy(Index(CoreKind.Magnet));   // counters and marker have moved, then settle
            _root.Advance(3f);
            for (int i = 0; i < 20; i++) Shop.Tick(1f / 60f);
            Assert.AreEqual("250", Shop.BalanceString);
            int applies = Shop.ApplyCount;
            long bytes = AllocatedAfter(() => { for (int i = 0; i < 300; i++) Shop.Tick(1f / 60f); });
            Assert.AreEqual(0L, bytes, "an open, settled shop allocates nothing per frame");
            Assert.AreEqual(applies, Shop.ApplyCount, "an open, settled shop writes nothing per frame");
        }

        [Test]
        public void ReducedMotion_IdleFrames_DoNoWorkEither()
        {
            _root.ReducedMotion = true;
            Earn(400);
            Open();
            for (int i = 0; i < 20; i++) Shop.Tick(1f / 60f);
            int applies = Shop.ApplyCount;
            long bytes = AllocatedAfter(() => { for (int i = 0; i < 300; i++) Shop.Tick(1f / 60f); });
            Assert.AreEqual(0L, bytes);
            Assert.AreEqual(applies, Shop.ApplyCount);
        }

        [Test]
        public void AfterLongIdle_PurchaseStillWakesTheShop_AndSettlesOnTheFinalNumbers()
        {
            Earn(400);
            Open();
            _root.Advance(3f);
            for (int i = 0; i < 100; i++) Shop.Tick(1f / 60f);   // fully idle
            int m = Index(CoreKind.Magnet);
            Assert.IsTrue(Shop.Buy(m));
            int applies = Shop.ApplyCount;
            _root.Advance(1f);
            Assert.Greater(Shop.ApplyCount, applies, "the purchase woke the shop");
            Assert.AreEqual("250", Shop.BalanceString);
            Assert.AreEqual(UiStrings.Owned(1), Shop.OwnedString(m));
            Assert.AreEqual(1f, Shop.IconScale(m), 1e-6f, "pulse settles on exactly 1");
            Assert.AreEqual(1f, Shop.MarkerLevel(m), 1e-6f);
            applies = Shop.ApplyCount;
            for (int i = 0; i < 50; i++) Shop.Tick(1f / 60f);
            Assert.AreEqual(applies, Shop.ApplyCount, "and goes idle again");
        }

        [Test]
        public void ShakeAndPulse_SettleExactly_SoTransformWritesStop()
        {
            Earn(150);
            Open();
            _root.Advance(2f);
            Shop.Refuse(Index(CoreKind.Invincible));
            Shop.Buy(Index(CoreKind.Magnet));
            _root.Advance(2f);
            Assert.AreEqual(0f, Shop.ShakeOffset(Index(CoreKind.Invincible)), 0f);
            Assert.AreEqual(1f, Shop.IconScale(Index(CoreKind.Magnet)), 0f);
            int applies = Shop.ApplyCount;
            _root.Advance(0.5f, 30);
            Assert.AreEqual(applies, Shop.ApplyCount);
        }

        // --- Owned: 0 is quiet ----------------------------------------------------------------------

        [Test]
        public void OwnedZero_IsDimmed_AndBrightensWithTheFirstPurchase()
        {
            Earn(150);
            Open();
            int m = Index(CoreKind.Magnet);
            for (int i = 0; i < Shop.CardCount; i++) Assert.IsTrue(Shop.OwnedDimmed(i), "Owned: 0 is dimmed @" + i);
            Assert.IsTrue(Shop.Buy(m));
            _root.Advance(1f);
            Assert.IsFalse(Shop.OwnedDimmed(m), "owning one: full strength");
            Assert.IsTrue(Shop.OwnedDimmed(Index(CoreKind.HighJump)), "others stay dimmed");
        }

        [Test]
        public void OwnedDim_IsFadedFromInk_NotReplacedByAnotherColor()
        {
            Open();
            Color c = Shop.transform.Find("Sheet/CardMagnet/Owned").GetComponent<Text>().color;
            Assert.AreEqual(ShopView.DimOwnedAlpha, c.a, 1e-3f);
            Assert.AreEqual(Palette.Ink.r / 255f, c.r, 1e-3f);
        }

        // --- Menu balance steps aside while the shop is open ----------------------------------------

        [Test]
        public void MenuBalance_FadesWhileShopOpen_AndComesBackOnClose()
        {
            Earn(400);
            _root.Menu.Show();
            _root.Menu.SetBalance(Inv.Balance);
            _root.Advance(2f);
            Assert.AreEqual(1f, _root.Menu.BalanceProgress, 0.01f);
            Assert.AreEqual(1f, _root.Menu.BalanceAlpha, 0.01f);

            _root.OpenShop();
            _root.Advance(2f);
            Assert.AreEqual(0f, _root.Menu.BalanceProgress, 0.01f, "hidden behind the shop's own balance");
            Assert.AreEqual(0f, _root.Menu.BalanceAlpha, 0.01f);

            Shop.Buy(Index(CoreKind.Magnet));
            _root.CloseShop();
            _root.Advance(2f);
            Assert.AreEqual(1f, _root.Menu.BalanceProgress, 0.01f);
            Assert.AreEqual(1f, _root.Menu.BalanceAlpha, 0.01f);
            Assert.AreEqual("250", _root.Menu.BalanceString);
        }

        [Test]
        public void MenuBalance_OpeningStraightAway_StaysHiddenWhenTheEntranceChainGetsThere()
        {
            Open();   // Menu.Show then OpenShop in the same frame: the balance has not started entering yet
            _root.Advance(2f);
            Assert.AreEqual(0f, _root.Menu.BalanceProgress, 0.01f);
            _root.CloseShop();
            _root.Advance(2f);
            Assert.AreEqual(1f, _root.Menu.BalanceProgress, 0.01f);
        }

        [Test]
        public void MenuBalance_ReducedMotion_HidesAndReturnsAtOnce()
        {
            _root.ReducedMotion = true;
            _root.Menu.Show();
            Assert.AreEqual(1f, _root.Menu.BalanceAlpha, 1e-4f);
            _root.OpenShop();
            Assert.AreEqual(0f, _root.Menu.BalanceAlpha, 1e-4f, "no fade: gone at once");
            _root.CloseShop();
            Assert.AreEqual(1f, _root.Menu.BalanceAlpha, 1e-4f, "no fade: back at once");
        }

        // --- Keyboard ----------------------------------------------------------------------------------

        [Test]
        public void Escape_ClosesTheShop_ThenPausesOnlyWhenRunning()
        {
            Open();
            Assert.IsTrue(Shop.IsShown);
            _root.HandleEscape();
            Assert.IsFalse(Shop.IsShown, "Esc closes the open shop");
            Assert.IsFalse(_root.IsPaused, "and does nothing else on that press");
            Assert.IsTrue(_root.Menu.Interactable);

            _root.HandleEscape();
            Assert.IsFalse(_root.IsPaused, "menu: Esc does nothing");
            Assert.IsFalse(Shop.IsShown);

            try
            {
                _root.Hud.Show();
                _root.HandleEscape();
                Assert.IsTrue(_root.IsPaused, "running: Esc pauses");
                _root.HandleEscape();
                Assert.IsFalse(_root.IsPaused, "paused: Esc resumes");
            }
            finally
            {
                _root.SetPaused(false);
                Time.timeScale = 1f;
            }
        }

        [Test]
        public void Space_IsNotPressedByHand_WhenTheInputModuleAlreadySubmitsIt()
        {
            // The Input Manager maps Space to Submit too: the module clicks the focused button in the same frame.
            Assert.IsFalse(UiRoot.ShouldPressOnSpace(true, true), "Space + Submit this frame: one click only");
            Assert.IsTrue(UiRoot.ShouldPressOnSpace(true, false), "Space without Submit (other module): press by hand");
            Assert.IsFalse(UiRoot.ShouldPressOnSpace(false, false));
            Assert.IsFalse(UiRoot.ShouldPressOnSpace(false, true), "Enter alone is the module's job");
        }

        // --- Motion -----------------------------------------------------------------------------

        [Test]
        public void Open_CardsEnterInOrder_NoTimer()
        {
            Open();
            Assert.AreEqual(0, Shop.StartedCardCount, "cards wait for the sheet");
            int guard = 0;
            while (Shop.StartedCardCount < 2 && guard++ < 2000) _root.Advance(1f / 240f, 1);
            Assert.Less(guard, 2000);
            Assert.GreaterOrEqual(Shop.SheetProgress, 0.5f);
            Assert.GreaterOrEqual(Shop.CardProgress(0), ShopView.ChainAt);
            Assert.Less(Shop.CardProgress(1), ShopView.ChainAt);
            _root.Advance(2f);
            for (int i = 0; i < Shop.CardCount; i++) Assert.AreEqual(1f, Shop.CardProgress(i), 0.01f);
        }

        [Test]
        public void CloseWhileOpening_ThenReopen_NoJump()
        {
            Open();
            _root.Advance(0.05f, 12);
            float before = Shop.SheetScale;
            _root.CloseShop();
            _root.Advance(0.02f, 4);
            float closing = Shop.SheetScale;
            Assert.Less(Mathf.Abs(closing - before), 0.05f, "closing continues from where it was");
            _root.Menu.Show();
            _root.OpenShop();
            Assert.AreEqual(closing, Shop.SheetScale, 1e-4f, "reopening does not snap back to hidden");
            _root.Advance(2f);
            Assert.AreEqual(1f, Shop.SheetProgress, 0.01f);
        }

        [Test]
        public void ReducedMotion_EverythingInPlaceAtOnce()
        {
            Earn(500);
            _root.ReducedMotion = true;
            Open();
            Assert.AreEqual(1f, Shop.SheetProgress, 1e-4f);
            for (int i = 0; i < Shop.CardCount; i++) Assert.AreEqual(1f, Shop.CardProgress(i), 1e-4f);
            int m = Index(CoreKind.Magnet);
            Shop.Buy(m);
            Assert.AreEqual("350", Shop.BalanceString, "no roll");
            Assert.AreEqual(UiStrings.Owned(1), Shop.OwnedString(m));
            Assert.AreEqual(1f, Shop.MarkerLevel(m), 1e-4f);
            Shop.Refuse(Index(CoreKind.Invincible));
            _root.Advance(0.05f, 6);
            Assert.AreEqual(0f, Shop.ShakeOffset(Index(CoreKind.Invincible)), 1e-4f, "no shake");
            Assert.AreEqual(1f, Shop.IconScale(m), 1e-4f, "no pulse");
            _root.CloseShop();
            Assert.AreEqual(0f, Shop.SheetProgress, 1e-4f);
        }

        [Test]
        public void OpenShop_MenuButtonsInactive_CloseRestores()
        {
            _root.Menu.Show();
            _root.OpenShop();
            Assert.IsTrue(Shop.IsShown);
            Assert.IsFalse(_root.Menu.Interactable);
            _root.CloseShop();
            Assert.IsFalse(Shop.IsShown);
            Assert.IsTrue(_root.Menu.Interactable);
            Assert.IsTrue(_root.Menu.IsShown);
        }

        [Test]
        public void MenuBalance_RollsToNewValueAfterShopping()
        {
            Earn(400);
            _root.Menu.Show();
            _root.Menu.SetBalance(Inv.Balance);
            _root.Advance(1f);
            Assert.AreEqual("400", _root.Menu.BalanceString);
            _root.OpenShop();
            Shop.Buy(Index(CoreKind.Magnet));
            _root.CloseShop();
            Assert.AreEqual(250, _root.Menu.BalanceTarget);
            _root.Advance(1f);
            Assert.AreEqual("250", _root.Menu.BalanceString);
        }
    }
}
