using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Score;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CoreKind = Bendrunner.Core.Chunks.PowerUpKind;

namespace Bendrunner.UI
{
    /// <summary>
    /// Guclendirici magazasi (ana menuden acilir). Coin ile Magnet, Double Coins, High Jump ve Shield satin alinir; her
    /// kartta ikon, ad, tek satir etki, fiyat, depodaki adet ve Buy. Bakiye yetmiyorsa Buy pasif ve fiyat soluk; tur
    /// PowerUpInventory.MaxPerKind'deyse Buy "Max" yazar ve pasiftir. Adedi olan karta dokunmak onu oyunda cift dokunma /
    /// E ile kullanilacak tur yapar (PowerUpInventory.Select); secili kart adacayi cerceve ve "Selected" etiketi tasir.
    /// Mantik PowerUpInventory'de; bu sinif yalniz gosterir ve iletir (Changed olayini dinler).
    ///
    /// Hareket (elle sure/ease yok; her sey yaydan, Feel.words ile sayiya cevrildi):
    ///  - Sayfa: "light, snappy" -> kutle 0,45, sertlik 181,2, sonumleme 13 (SpringPreset.LightSnappy; 3,2 Hz, zeta 0,72,
    ///    %4 asim). Olcek 0,92 -> 1 ve saydamlik ilerlemeden turetilir; arka plan orgusu da ayni ilerlemeyi izler.
    ///    Kapanirken ayni yay tersine; yarida ac/kapa yay bulundugu yerden devam eder (sicrama yok).
    ///  - Kartlar: "light" -> kutle 0,45, sertlik 159,9, sonumleme 10,52 (3 Hz, zeta 0,62, %8 asim: kucuk bir oturma).
    ///    Alttan 60 birim yukselir; sira zamanlayicisiz: sayfa yolun yarisina varinca ilk kart, her kart oncekinin %40
    ///    yoluna varinca sonraki.
    ///  - Bakiye ve adet sayaclari: CountRoll ("crisp" yuvarlanma + "light, playful" olcek durtusu).
    ///  - Satin alma onayi: ikon "light, playful" yayla (CountRoll ile ayni sayilar) kucuk bir olcek durtusu alir.
    ///  - Yetersiz bakiye: fiyat ve Buy grubu "light, springy" yayla yana sarsilir (kutle 0,45, sertlik 149,2, sonumleme
    ///    7,7; 2,9 Hz, zeta 0,47: iki-uc kisa salinim, tepe ~15 birim). Nazik bir "olmaz".
    ///  - Secili isaret: "snappy" (SpringPreset.Snappy; kutle 1, sertlik 456, sonumleme 35; 3,4 Hz, zeta 0,82) ile
    ///    belirir/kaybolur.
    /// ReducedMotion: hicbir yay yok; sayfa, kartlar, sayilar ve isaret aninda son durumunda.
    /// Durgunken is yok: magaza gizliyken (oyun sahnesinde de) ve tum yaylar duruyorken Tick hemen cikar; sayi metinleri
    /// yalniz gosterilen sayi degisince yeniden uretilir, Transform'a yalniz deger degisince yazilir (karede 0 ayirma).
    /// Ipucu uc durumlu: hic esya yok ve hicbirine yetmiyor, hic esya yok ama alinabilir, esya var.
    /// Klavye: Tab ile kartlar ve Buy dugmeleri, Enter/Space secer ya da satin alir, Esc kapatir (UiRoot). Odak halkasi
    /// UiButton'da (yalniz klavyede).
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
        /// <summary>Magaza sirasi: ucuzdan pahaliya degil, kisa listede okunur sira.</summary>
        public static readonly CoreKind[] Order = { CoreKind.Magnet, CoreKind.CoinsDoubled, CoreKind.HighJump, CoreKind.Invincible };

        public const float SheetHiddenScale = 0.92f;
        public const float CardRise = -60f;
        public const float CardMass = 0.45f, CardStiffness = 159.9f, CardDamping = 10.52f;
        public const float ShakeMass = 0.45f, ShakeStiffness = 149.2f, ShakeDamping = 7.7f;
        /// <summary>Sarsinti durtusu (birim/sn): tepe ~15 birim (390 px telefonda ~5 px).</summary>
        public const float ShakeKick = 500f;
        /// <summary>Satin alma onayi: ikon olcegine hiz (olcek/sn), tepe ~%7.</summary>
        public const float BuyPulseKick = 2.2f;
        /// <summary>Kart siradaki karti baslatmak icin bu ilerlemeye varmali (zamanlayici yok).</summary>
        public const float ChainAt = 0.4f;
        /// <summary>Fiyat soluk (bakiye yetmiyor) iken saydamlik.</summary>
        public const float DimPriceAlpha = 0.4f;
        /// <summary>Adet 0 iken "Owned: 0" satirinin saydamligi (bir sey yok, satir geri planda kalir).</summary>
        public const float DimOwnedAlpha = 0.5f;
        /// <summary>Durgunluk esikleri: konum/olcek farki ve hiz bunun altindaysa yay hedefe oturtulur.</summary>
        private const float RestValue = 0.002f, RestVelocity = 0.02f;
        private const float RestShake = 0.1f, RestShakeVelocity = 1f;

        public const float SheetWidth = 960f;
        public const float SheetHeight = 1760f;
        public const float CardWidth = 880f;
        public const float CardHeight = 280f;
        public const float CardGap = 18f;

        public event Action CloseRequested;

        internal CanvasGroup Group;
        internal CanvasGroup DimGroup;
        internal UiSpringPose Sheet;
        internal Text BalanceText;
        internal Text HintText;
        internal Text InfoText;
        internal UiSpringPose Footer;
        public UiButton BackButton { get; internal set; }
        internal Card[] Cards;

        public bool IsShown { get; private set; }
        public int CardCount { get { return Cards.Length; } }
        public PowerUpInventory Inventory { get { return _inv; } }
        public string BalanceString { get { return BalanceText != null ? BalanceText.text : null; } }
        public string HintString { get { return HintText != null ? HintText.text : null; } }
        public string InfoString { get { return InfoText != null ? InfoText.text : null; } }
        public float SheetProgress { get { return Sheet.Progress; } }
        public float SheetScale { get { return Sheet.Scale; } }
        /// <summary>Giris zincirinde baslatilan kart sayisi (alt satir dahil degil).</summary>
        public int StartedCardCount { get { return _next; } }
        public float CardProgress(int index) { return Cards[index].Pose.Progress; }

        private PowerUpInventory _inv;
        private readonly CountRoll _balance = new CountRoll();
        private int _next;
        private bool _chaining;
        private bool _reduced;
        // Durgunluk ve onbellek: Apply yalniz degisen degeri yazar.
        private bool _dirty = true;
        private float _dimApplied = float.NaN;
        private int _balanceShown = int.MinValue;
        private float _balanceScaleApplied = float.NaN;

        /// <summary>Apply'in kac kez calistigi (testler: durgunken artmamali).</summary>
        public int ApplyCount { get; private set; }

        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in GetComponentsInChildren<UiSpringPose>(true)) p.ReducedMotion = value;
                if (value) SettleAll();
            }
        }

        // --- Kart ----------------------------------------------------------------

        internal sealed class Card
        {
            public CoreKind Kind;
            public UiButton Button;
            public UiSpringPose Pose;
            public Image Icon;
            public Text Name;
            public Text Effect;
            public Text Owned;
            public Text Price;
            public RectTransform Deal;        // fiyat + Buy: sarsilan grup
            public UiButton Buy;
            public CanvasGroup Marker;        // secili cerceve
            public RectTransform MarkerRect;
            public RectTransform Tag;         // "Selected" etiketi
            public readonly CountRoll Count = new CountRoll();
            public readonly Spring IconPulse = new Spring(CountRoll.PulseMass, CountRoll.PulseStiffness, CountRoll.PulseDamping);
            public readonly Spring Shake = new Spring(ShakeMass, ShakeStiffness, ShakeDamping);
            public readonly Spring Mark = SpringPresets.Create(SpringPreset.Snappy, 0f);
            public bool Selected;
            public float DealX;
            // Son yazilan degerler (NaN/MinValue = henuz yazilmadi).
            public int OwnedShown = int.MinValue;
            public float OwnedScale = float.NaN, OwnedAlpha = float.NaN;
            public float IconApplied = float.NaN, ShakeApplied = float.NaN;
            public float MarkApplied = float.NaN, MarkScaleApplied = float.NaN, TagApplied = float.NaN;
            public bool TagActive = true;
        }

        /// <summary>Kartin bilgisi (testler ve araclar icin).</summary>
        public CoreKind CardKind(int i) { return Cards[i].Kind; }
        public UiButton CardButton(int i) { return Cards[i].Button; }
        public UiButton BuyButton(int i) { return Cards[i].Buy; }
        public string BuyLabel(int i) { return Cards[i].Buy.LabelText; }
        public string OwnedString(int i) { return Cards[i].Owned.text; }
        public string PriceString(int i) { return Cards[i].Price.text; }
        public bool PriceDimmed(int i) { return Cards[i].Price.color.a < 0.99f; }
        public bool OwnedDimmed(int i) { return Cards[i].Owned.color.a < 0.99f; }
        public bool CardSelected(int i) { return Cards[i].Selected; }
        public float MarkerLevel(int i) { return Cards[i].Mark.Value; }
        public float ShakeOffset(int i) { return Cards[i].Shake.Value; }
        public float IconScale(int i) { return Cards[i].Icon.rectTransform.localScale.x; }
        public int IndexOf(CoreKind kind) { return Array.IndexOf(Order, kind); }

        // --- Ac / kapa -------------------------------------------------------------

        /// <summary>Magazayi verilen envanterle acar (envanter her acilista yeniden baglanir: oturum depoyu degistirebilir).</summary>
        public void Show(PowerUpInventory inventory)
        {
            Bind(inventory);
            if (IsShown) return;
            IsShown = true;
            _dirty = true;
            Group.interactable = true;
            Group.blocksRaycasts = true;

            // Tamamen kapaliysa kartlar bastan siralanir; kapanirken yeniden acildiysa her sey bulundugu yerden devam eder.
            bool fromRest = Sheet.Progress <= 0.02f;
            Refresh(instant: true);
            if (fromRest)
            {
                foreach (var c in Cards) c.Pose.PlaceHidden();
                Footer.PlaceHidden();
                _next = 0;
                _chaining = true;
            }
            else
            {
                StartAll();
            }
            Sheet.MoveTo(1f, 0f);
            if (_reduced) { StartAll(); SettleAll(); }
            Tick(0f);
        }

        public void Hide()
        {
            if (!IsShown) return;
            IsShown = false;
            _dirty = true;
            _chaining = false;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            Sheet.MoveTo(SheetHiddenScale, 0f);
            if (_reduced) SettleAll();
        }

        private void Bind(PowerUpInventory inventory)
        {
            if (ReferenceEquals(inventory, _inv)) return;
            if (_inv != null) _inv.Changed -= OnInventoryChanged;
            _inv = inventory;
            if (_inv != null) _inv.Changed += OnInventoryChanged;
        }

        private void OnDestroy()
        {
            if (_inv != null) _inv.Changed -= OnInventoryChanged;
        }

        private void OnInventoryChanged()
        {
            Refresh(instant: !IsShown || _reduced);
        }

        private void StartAll()
        {
            foreach (var c in Cards) c.Pose.MoveTo(1f, 0f);
            Footer.MoveTo(1f, 0f);
            _next = Cards.Length + 1;
            _chaining = false;
        }

        private void SettleAll()
        {
            if (Sheet == null) return;
            Sheet.SnapToTarget();
            foreach (var c in Cards)
            {
                c.Pose.SnapToTarget();
                c.Count.Step(0f, true);
                c.IconPulse.Snap(0f);
                c.Shake.Snap(0f);
                c.Mark.Snap(c.Selected ? 1f : 0f);
            }
            Footer.SnapToTarget();
            _balance.Step(0f, true);
            Apply();
        }

        // --- Satin alma / secim ------------------------------------------------------

        /// <summary>Kartin Buy'i: basarida sayaclar yuvarlanir, ikon kucuk bir onay durtusu alir.</summary>
        public bool Buy(int index)
        {
            if (_inv == null || !IsShown) return false;
            Card c = Cards[index];
            if (!_inv.TryBuy(c.Kind)) { Refuse(index); return false; }
            if (!_reduced) c.IconPulse.Impulse(BuyPulseKick);
            return true;
        }

        /// <summary>Yetersiz bakiye (ya da tavan): fiyat + Buy grubu nazikce yana sarsilir.</summary>
        public void Refuse(int index)
        {
            if (!IsShown || _reduced) return;
            Card c = Cards[index];
            c.Shake.Impulse(c.Shake.Value <= 0f ? ShakeKick : -ShakeKick);
        }

        /// <summary>Karta dokunma: adedi varsa o tur secilir (PowerUpInventory.Select), yoksa bir sey olmaz.</summary>
        public bool SelectCard(int index)
        {
            if (_inv == null || !IsShown) return false;
            return _inv.Select(Cards[index].Kind);
        }

        // --- Durum -> gorunum ---------------------------------------------------------

        /// <summary>Envanterden okur. instant: sayaclar ve isaret aninda (acilis, ReducedMotion).</summary>
        public void Refresh(bool instant)
        {
            if (_inv == null) return;
            _dirty = true;
            int balance = _inv.Balance;
            _balance.SetTarget(balance, instant);
            CoreKind? selected = _inv.Selected;
            bool anyAffordable = false;
            int owned = 0;
            foreach (var c in Cards)
            {
                int count = _inv.Count(c.Kind);
                owned += count;
                int price = _inv.Price(c.Kind);
                bool max = count >= PowerUpInventory.MaxPerKind;
                bool can = _inv.CanBuy(c.Kind);
                if (balance >= price) anyAffordable = true;

                c.Count.SetTarget(count, instant);
                c.Buy.Label.text = max ? UiStrings.BuyMax : UiStrings.Buy;
                if (!can) MoveFocusOff(c);   // ONCE: Selectable.interactable=false clears the selection itself
                c.Buy.interactable = can;
                Color pc = Palette.Ink;
                pc.a = (balance >= price || max) ? 1f : DimPriceAlpha;
                c.Price.color = pc;
                c.Selected = selected.HasValue && selected.Value == c.Kind;
                if (instant) c.Mark.Snap(c.Selected ? 1f : 0f);
            }
            HintText.text = HintFor(owned, anyAffordable);
            if (instant) Apply();
        }

        /// <summary>Ipucu: esyasi olmayan oyuncuya once ne yapacagi, esyasi olana secme (secmek icin esya gerekir).</summary>
        public static string HintFor(int totalOwned, bool anyAffordable)
        {
            if (totalOwned > 0) return UiStrings.ShopHintSelect;
            return anyAffordable ? UiStrings.ShopHintBuy : UiStrings.ShopHintEmpty;
        }

        /// <summary>
        /// Odaktaki Buy pasiflesirse (bakiye bitti ya da tavan) odak ayni kartin dokunulur ogesine gecer: klavye kullanicisi
        /// sekmeyi kaybetmez. Fareyle secilmisse (halka yok) odak birakilir. Buy'in interactable'i kapanmadan ONCE cagrilir:
        /// Selectable pasiflesirken secimi kendisi null'a ceker.
        /// </summary>
        private static void MoveFocusOff(Card c)
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject != c.Buy.gameObject) return;
            if (c.Buy.FocusRingVisible) es.SetSelectedGameObject(c.Button.gameObject, new BaseEventData(es));
            else es.SetSelectedGameObject(null);
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// Zinciri ve yaylari ilerletir (UiSpringPose'lar kendi Update'lerinde ilerler). Her sey durgunsa ve son durum
        /// zaten yazildiysa hic is yapmaz.
        /// </summary>
        public void Tick(float dt)
        {
            if (Sheet == null) return;
            if (!_dirty && AtRest()) return;
            if (_chaining) AdvanceChain();
            if (dt > 0f && !_reduced)
            {
                _balance.Step(dt, false);
                foreach (var c in Cards)
                {
                    c.Count.Step(dt, false);
                    c.IconPulse.Step(0f, dt);
                    c.Shake.Step(0f, dt);
                    c.Mark.Step(c.Selected ? 1f : 0f, dt);
                    SnapIfResting(c.IconPulse, 0f, RestValue, RestVelocity);
                    SnapIfResting(c.Shake, 0f, RestShake, RestShakeVelocity);
                    SnapIfResting(c.Mark, c.Selected ? 1f : 0f, RestValue, RestVelocity);
                }
            }
            else if (_reduced)
            {
                _balance.Step(0f, true);
                foreach (var c in Cards)
                {
                    c.Count.Step(0f, true);
                    c.Mark.Snap(c.Selected ? 1f : 0f);
                }
            }
            Apply();
            _dirty = !AtRest();   // durgunluga vardiysak son durum yazildi: sonraki kareler atlanir
        }

        private static void SnapIfResting(Spring spring, float target, float valueEps, float velocityEps)
        {
            if (IsResting(spring, target, valueEps, velocityEps)) spring.Snap(target);
        }

        private static bool IsResting(Spring spring, float target, float valueEps, float velocityEps)
        {
            return Mathf.Abs(spring.Value - target) < valueEps && Mathf.Abs(spring.Velocity) < velocityEps;
        }

        /// <summary>Hicbir yay ya da zincir oynamiyor mu (gizliyken de dogru: kapali sayfa durgundur).</summary>
        private bool AtRest()
        {
            if (_chaining || !Sheet.Settled || !Footer.Settled || !_balance.Settled) return false;
            foreach (var c in Cards)
            {
                if (!c.Pose.Settled || !c.Count.Settled) return false;
                if (!IsResting(c.IconPulse, 0f, RestValue, RestVelocity)) return false;
                if (!IsResting(c.Shake, 0f, RestShake, RestShakeVelocity)) return false;
                if (!IsResting(c.Mark, c.Selected ? 1f : 0f, RestValue, RestVelocity)) return false;
            }
            return true;
        }

        private void AdvanceChain()
        {
            if (Sheet.Progress < 0.5f) return;
            while (_next < Cards.Length + 1)
            {
                UiSpringPose prev = _next == 0 ? null : Cards[_next - 1].Pose;
                if (prev != null && prev.Progress < ChainAt) break;
                UiSpringPose p = _next < Cards.Length ? Cards[_next].Pose : Footer;
                p.MoveTo(1f, 0f);
                _next++;
            }
            if (_next >= Cards.Length + 1) _chaining = false;
        }

        private void Apply()
        {
            ApplyCount++;
            float dim = Mathf.Clamp01(Sheet.Progress);
            if (dim != _dimApplied) { _dimApplied = dim; DimGroup.alpha = dim; }
            int balance = _balance.Shown;
            if (balance != _balanceShown) { _balanceShown = balance; BalanceText.text = UiKit.FormatInt(balance); }
            float balanceScale = _balance.Scale;
            if (balanceScale != _balanceScaleApplied)
            {
                _balanceScaleApplied = balanceScale;
                BalanceText.rectTransform.localScale = Vector3.one * balanceScale;
            }
            foreach (var c in Cards)
            {
                int shown = c.Count.Shown;
                if (shown != c.OwnedShown) { c.OwnedShown = shown; c.Owned.text = UiStrings.Owned(shown); }
                float scale = c.Count.Scale;
                if (scale != c.OwnedScale) { c.OwnedScale = scale; c.Owned.rectTransform.localScale = Vector3.one * scale; }
                float ownedAlpha = shown > 0 ? 1f : DimOwnedAlpha;
                if (ownedAlpha != c.OwnedAlpha)
                {
                    c.OwnedAlpha = ownedAlpha;
                    Color oc = Palette.Ink;
                    oc.a = ownedAlpha;
                    c.Owned.color = oc;
                }
                float icon = Mathf.Max(0.5f, 1f + c.IconPulse.Value);
                if (icon != c.IconApplied) { c.IconApplied = icon; c.Icon.rectTransform.localScale = new Vector3(icon, icon, 1f); }
                float shake = c.Shake.Value;
                if (shake != c.ShakeApplied)
                {
                    c.ShakeApplied = shake;
                    c.Deal.anchoredPosition = new Vector2(c.DealX + shake, c.Deal.anchoredPosition.y);
                }
                float mark = c.Mark.Value;
                if (mark != c.MarkApplied)
                {
                    c.MarkApplied = mark;
                    c.Marker.alpha = Mathf.Clamp01(mark);
                }
                float ms = 0.97f + 0.03f * Mathf.Max(0f, mark);
                if (ms != c.MarkScaleApplied) { c.MarkScaleApplied = ms; c.MarkerRect.localScale = new Vector3(ms, ms, 1f); }
                float ts = Mathf.Max(0f, mark);
                if (ts != c.TagApplied) { c.TagApplied = ts; c.Tag.localScale = new Vector3(ts, ts, 1f); }
                bool tagOn = ts > 0.01f;
                if (tagOn != c.TagActive) { c.TagActive = tagOn; c.Tag.gameObject.SetActive(tagOn); }
            }
        }

        // --- Kurulum -----------------------------------------------------------------

        public static ShopView Build(Transform frame)
        {
            RectTransform root = UiKit.NewRect("Shop", frame);
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<ShopView>();
            view.Group = root.gameObject.AddComponent<CanvasGroup>();

            // Orgu: cerceveyi tasar (masaustunde yan bosluklar da kararir); arkadaki menuye dokunus gecmez.
            Image dim = UiKit.NewBlock(root, "Dim", new Color(Palette.Ink.r / 255f, Palette.Ink.g / 255f, Palette.Ink.b / 255f, 0.5f));
            UiKit.Stretch(dim.rectTransform, -6000f);
            dim.raycastTarget = true;
            view.DimGroup = dim.gameObject.AddComponent<CanvasGroup>();

            Image sheet = UiKit.NewImage(root, "Sheet", UiKit.PanelSprite(Palette.HudText, true, 6), Color.white, 8f);
            UiKit.Place(sheet.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(SheetWidth, SheetHeight));
            sheet.raycastTarget = true;
            view.Sheet = sheet.gameObject.AddComponent<UiSpringPose>();
            view.Sheet.HiddenScale = SheetHiddenScale;
            view.Sheet.FadeWithProgress = true;
            view.Sheet.SetScalePreset(SpringPreset.LightSnappy);
            view.Sheet.CaptureBase();
            Transform s = sheet.transform;
            float top = SheetHeight * 0.5f;
            float inner = CardWidth;

            // Dikey dizilim (sayfa ustunden asagi, kanvas birimi): baslik 85, ipucu 215 (iki satir), kartlar 300'den,
            // kart arasi 18, kullanim bilgisi kartlarin 49 alti, Back alttan 120. Telefonda (390 px) kucuk metin 2 ekran
            // pikselli font pikseliyle ~61 birimdir: her satir buna gore genis tutuldu (ShopViewTests olcer).
            Text title = UiKit.NewText(s, "Title", UiStrings.Shop, UiTypography.Heading, TextAnchor.MiddleLeft, Palette.Ink);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-inner * 0.5f, top - 85f), new Vector2(400, 110));

            RectTransform bal = UiKit.NewRect("Balance", s);
            UiKit.Place(bal, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(inner * 0.5f, top - 85f), new Vector2(570, 100));
            Image balIcon = UiKit.NewImage(bal, "Icon", PixelIcons.Coin(), Color.white);
            UiKit.Place(balIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(84, 84));
            Text balText = UiKit.NewText(bal, "Count", "0", UiTypography.Coin, TextAnchor.MiddleRight, Palette.Ink, digits: true);
            UiKit.Place(balText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-104f, 0f), new Vector2(466, 100));
            view.BalanceText = balText;

            Text hint = UiKit.NewText(s, "Hint", UiStrings.ShopHintEmpty, UiTypography.Label, TextAnchor.MiddleCenter, Palette.Shadow);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, top - 215f), new Vector2(inner, 150));
            view.HintText = hint;

            view.Cards = new Card[Order.Length];
            float y = top - 300f - CardHeight * 0.5f;
            for (int i = 0; i < Order.Length; i++)
            {
                view.Cards[i] = BuildCard(view, s, Order[i], y);
                if (i < Order.Length - 1) y -= CardHeight + CardGap;
            }
            float cardsBottom = y - CardHeight * 0.5f;

            // Alt satir: kullanim bilgisi + Back
            RectTransform footer = UiKit.NewRect("Footer", s);
            UiKit.Stretch(footer);
            Text info = UiKit.NewText(footer, "Info", UiStrings.ShopUseInfo, UiTypography.Label, TextAnchor.MiddleCenter, Palette.Shadow);
            UiKit.Place(info.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, cardsBottom - 49f), new Vector2(inner, 70));
            view.InfoText = info;
            UiButton back = UiButton.Create(footer, "BackButton", UiStrings.Back, new Vector2(640, 130), Palette.HudText, Palette.Ink, UiTypography.ButtonSmall, 6f, 9);
            UiKit.Place((RectTransform)back.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -top + 120f), new Vector2(640, 130));
            back.Pose.CaptureBase();
            back.Clicked += view.RaiseClose;
            view.BackButton = back;
            view.Footer = footer.gameObject.AddComponent<UiSpringPose>();
            view.Footer.HiddenOffset = CardRise;
            view.Footer.FadeWithProgress = true;
            view.Footer.SetOffsetSpring(CardMass, CardStiffness, CardDamping);
            view.Footer.CaptureBase();

            view.Group.interactable = false;
            view.Group.blocksRaycasts = false;
            view.Sheet.PlaceHidden();
            foreach (var c in view.Cards) c.Pose.PlaceHidden();
            view.Footer.PlaceHidden();
            view.Apply();
            return view;
        }

        private static Card BuildCard(ShopView view, Transform parent, CoreKind kind, float y)
        {
            var c = new Card { Kind = kind };
            float half = CardWidth * 0.5f;
            var uiKind = (PowerUpKind)(int)kind;

            UiButton card = UiButton.Create(parent, "Card" + kind, "", new Vector2(CardWidth, CardHeight),
                                            Palette.CloudBase, Palette.Ink, UiTypography.Label, 6f, 8);
            UiKit.Place((RectTransform)card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(CardWidth, CardHeight));
            c.Button = card;
            c.Pose = card.Pose;
            c.Pose.HiddenOffset = CardRise;
            c.Pose.FadeWithProgress = true;
            c.Pose.SetOffsetSpring(CardMass, CardStiffness, CardDamping);
            c.Pose.CaptureBase();

            // Secili cerceve: kartin arkasinda adacayi panel, kenarda 12 birim gorunur.
            Image marker = UiKit.NewImage(card.transform, "Selected", UiKit.PanelSprite(Palette.Accent, false, 8), Color.white, 6f);
            UiKit.Stretch(marker.rectTransform, -12f);
            marker.transform.SetAsFirstSibling();
            c.Marker = marker.gameObject.AddComponent<CanvasGroup>();
            c.Marker.blocksRaycasts = false;
            c.MarkerRect = marker.rectTransform;

            // Iki satir: ust (ikon, ad, "Selected" etiketi / etki), alt (adet | fiyat + Buy).
            Transform t = card.transform;
            float left = -half + 28f, right = half - 28f;
            Image icon = UiKit.NewImage(t, "Icon", PowerUpHud.IconFor(uiKind), Color.white);
            icon.preserveAspect = true;
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(left + 48f, 64f), new Vector2(96, 96));
            c.Icon = icon;

            float textX = left + 96f + 24f;
            c.Name = UiKit.NewText(t, "Name", PowerUpNames.For(uiKind), UiTypography.Label, TextAnchor.MiddleLeft, Palette.Ink);
            UiKit.Place(c.Name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(textX, 88f), new Vector2(400, 64));
            c.Effect = UiKit.NewText(t, "Effect", UiStrings.Effect(uiKind), UiTypography.Label, TextAnchor.MiddleLeft, Palette.Shadow);
            UiKit.Place(c.Effect.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(textX, 30f), new Vector2(right - textX, 60));

            // "Selected" etiketi (adacayi zemin, murekkep yazi; 4,5:1 ustu): ad satirinin sag ucunda.
            Image tag = UiKit.NewImage(t, "Tag", UiKit.PanelSprite(Palette.Accent, false, 3), Color.white, 4f);
            UiKit.Place(tag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(right - 145f, 88f), new Vector2(290, 60));
            Text tagText = UiKit.NewText(tag.transform, "Label", UiStrings.Selected, UiTypography.Label, TextAnchor.MiddleCenter, Palette.Ink);
            UiKit.Stretch(tagText.rectTransform);
            c.Tag = tag.rectTransform;

            c.Owned = UiKit.NewText(t, "Owned", UiStrings.Owned(0), UiTypography.Label, TextAnchor.MiddleLeft, Palette.Ink);
            UiKit.Place(c.Owned.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(left, -70f), new Vector2(330, 64));

            // Fiyat + Buy (alt satir sagda): yetersiz bakiyede birlikte sarsilir.
            const float dealW = 478f;
            RectTransform deal = UiKit.NewRect("Deal", t);
            UiKit.Place(deal, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(right - dealW * 0.5f, -70f), new Vector2(dealW, 130));
            c.Deal = deal;
            c.DealX = deal.anchoredPosition.x;

            RectTransform price = UiKit.NewRect("PriceRow", deal);
            UiKit.Place(price, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-230f - 18f, 0f), new Vector2(230, 70));
            var row = price.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleRight;
            row.spacing = 10f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            Image coin = UiKit.NewImage(price, "PriceIcon", PixelIcons.Coin(), Color.white);
            var coinLe = coin.gameObject.AddComponent<LayoutElement>();
            coinLe.preferredWidth = 56f;
            coinLe.preferredHeight = 56f;
            c.Price = UiKit.NewText(price, "Price", UiKit.FormatInt(ShopTuning.Price(kind)), UiTypography.Caption, TextAnchor.MiddleRight, Palette.Ink, digits: true);
            var priceLe = c.Price.gameObject.AddComponent<LayoutElement>();
            priceLe.minHeight = 70f;

            UiButton buy = UiButton.Create(deal, "BuyButton", UiStrings.Buy, new Vector2(230, 130), Palette.CoinBody, Palette.Ink, UiTypography.ButtonSmall, 6f, 8);
            UiKit.Place((RectTransform)buy.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(230, 130));
            buy.Pose.CaptureBase();
            c.Buy = buy;

            int index = Array.IndexOf(Order, kind);
            buy.Clicked += () => view.Buy(index);
            buy.Refused += () => view.Refuse(index);
            card.Clicked += () => view.SelectCard(index);
            return c;
        }

        private void RaiseClose() { CloseRequested?.Invoke(); }
    }
}
