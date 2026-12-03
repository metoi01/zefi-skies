using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// HUD nesnelerini koddan kurar (eskiz: skor sol ust, coin sag ust, near-miss rozeti,
    /// Flow cubugu, guclendirici ikonlari + halka sayac, duraklat sag alt).
    /// Koordinatlar 1080 genislikli kanvas birimi; dokunma hedefi >= 132 birim
    /// (390 px genis telefonda ~48 px).
    /// </summary>
    public static class HudBuilder
    {
        private const float M = 48f;

        public static HudView Build(Transform frame)
        {
            RectTransform root = UiKit.NewRect("Hud", frame);
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<HudView>();
            view.Group = root.gameObject.AddComponent<CanvasGroup>();

            // --- Ust grup: yukaridan iner, olumde yukari cekilir
            RectTransform top = UiKit.NewRect("Top", root);
            UiKit.Stretch(top);
            view.TopPose = top.gameObject.AddComponent<UiSpringPose>();
            view.TopPose.HiddenOffset = 420f;

            // Skor (sol ust)
            Text score = UiKit.NewText(top, "Score", "0", UiTypography.Score, TextAnchor.MiddleLeft, Palette.HudText, digits: true);
            UiKit.Place(score.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(M, -(M + 55f)), new Vector2(640, 120));
            view.ScoreText = score;
            view.ScoreRect = score.rectTransform;

            // Near-miss carpan rozeti (yalniz > 1)
            Text badge = UiKit.NewText(top, "NearMissBadge", UiStrings.NearMiss(2), UiTypography.Caption, TextAnchor.MiddleLeft, Palette.CoinBody, digits: true);
            UiKit.Place(badge.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(M, -(M + 150f)), new Vector2(420, 76));
            view.BadgeText = badge;
            view.BadgeRect = badge.rectTransform;
            badge.rectTransform.localScale = Vector3.zero;
            badge.enabled = false;

            // Flow cubugu
            Image bar = UiKit.NewImage(top, "FlowBar", UiKit.PanelSprite(Palette.Shadow, false, 5), Color.white, 4f);
            UiKit.Place(bar.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(M, -(M + 232f)), new Vector2(560, 48));
            view.BarRect = bar.rectTransform;

            RectTransform inner = UiKit.NewRect("Inner", bar.rectTransform);
            UiKit.Stretch(inner, 12f);
            Image fill = UiKit.NewBlock(inner, "Fill", Palette.Accent);
            UiKit.Stretch(fill.rectTransform);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            view.BarFill = fill.rectTransform;
            view.BarFillImage = fill;

            Text flow = UiKit.NewText(top, "FlowLabel", UiStrings.Flow, UiTypography.Label, TextAnchor.MiddleLeft, Palette.HudText);
            UiKit.Place(flow.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(M + 560f + 22f, -(M + 232f)), new Vector2(240, 60));
            view.FlowLabel = flow;

            // Fever carpani (x2/x3/x4): skor boyutunda, sicak (CoinBody, near-miss rozetiyle ayni ton); "FEVER" yazisinin
            // hemen sagina HudView yerlestirir (yazi genisligine gore). Yalniz Fever'da gorunur.
            Text mult = UiKit.NewText(top, "FeverMultiplier", UiStrings.FeverMultiplierLabel(1), UiTypography.Score, TextAnchor.MiddleLeft, Palette.CoinBody, digits: true);
            UiKit.Place(mult.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(M + 560f + 22f + 200f, -(M + 232f)), new Vector2(260, 120));
            view.MultText = mult;
            view.MultRect = mult.rectTransform;
            view.FlowLabelX = M + 560f + 22f;
            mult.enabled = false;

            // Coin (sag ust): ikon + sayi, sag hizali
            RectTransform coin = UiKit.NewRect("Coin", top);
            UiKit.Place(coin, new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-M, -(M + 55f)), new Vector2(200, 100));
            var layout = coin.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.spacing = 16f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = coin.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image coinIcon = UiKit.NewImage(coin, "Icon", PixelIcons.Coin(), Color.white);
            var iconLe = coinIcon.gameObject.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 84f;
            iconLe.preferredHeight = 84f;
            Text coinText = UiKit.NewText(coin, "Count", "0", UiTypography.Coin, TextAnchor.MiddleRight, Palette.HudText, digits: true);
            var textLe = coinText.gameObject.AddComponent<LayoutElement>();
            textLe.minHeight = 84f;
            view.CoinText = coinText;
            view.CoinRect = coin;

            // Guclendirici ikonlari (sag, coin'in altinda): halka sayac + 12x12 piksel ikon
            BuildIcon(view, top, PowerUpKind.Invincible, PixelIcons.Invincible());
            BuildIcon(view, top, PowerUpKind.CoinsDoubled, PixelIcons.CoinsDoubled());
            BuildIcon(view, top, PowerUpKind.HighJump, PixelIcons.HighJump());
            BuildIcon(view, top, PowerUpKind.Magnet, PowerUpIcons.Magnet());
            PowerUpHud powerHud = PowerUpHud.Build(top, M);   // guclendirici adi toast'i + coin "x2" rozeti (ayri dosya)

            // Grumbo yakinligi: alt kenar dither bandi + tek satir; alt grubun altinda (duraklat ustte kalir).
            view.ChaserEdge = ChaserEdge.Build(root, M);

            // --- Alt grup: duraklat (sag alt)
            RectTransform bottom = UiKit.NewRect("Bottom", root);
            UiKit.Stretch(bottom);
            view.BottomPose = bottom.gameObject.AddComponent<UiSpringPose>();
            view.BottomPose.HiddenOffset = -420f;

            UiButton pause = UiButton.Create(bottom, "PauseButton", "", new Vector2(150, 150),
                                             Palette.HudText, Palette.Ink, UiTypography.Label, 6f, 10);
            UiKit.Place((RectTransform)pause.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-M, M + 24f), new Vector2(150, 150));
            Image barL = UiKit.NewBlock(pause.transform, "BarLeft", Palette.Ink);
            UiKit.Place(barL.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-21f, 6f), new Vector2(24, 66));
            Image barR = UiKit.NewBlock(pause.transform, "BarRight", Palette.Ink);
            UiKit.Place(barR.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(21f, 6f), new Vector2(24, 66));
            pause.Pose.CaptureBase();
            pause.Clicked += view.HandlePauseClicked;
            view.PauseButton = pause;

            powerHud.BuildStock(bottom, M);   // depo guclendirici rozeti (sol alt, duraklat dugmesinin aynasi)

            BuildSpeedToast(root);

            top.GetComponent<UiSpringPose>().CaptureBase();
            bottom.GetComponent<UiSpringPose>().CaptureBase();

            // Baslangic: gizli
            view.TopPose.PlaceHidden();
            view.BottomPose.PlaceHidden();
            view.Group.interactable = false;
            view.Group.blocksRaycasts = false;
            return view;
        }

        // Hiz etiketi: ortada, skor satirinin altinda (ust grubun disinda: kendi yaylari var). Baslangicta gizli.
        private static void BuildSpeedToast(RectTransform root)
        {
            RectTransform host = UiKit.NewRect("SpeedToast", root);
            UiKit.Stretch(host);
            var toast = host.gameObject.AddComponent<SpeedToast>();

            RectTransform body = UiKit.NewRect("Body", host);
            UiKit.Place(body, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -(M + 330f)), new Vector2(360, 150));
            toast.Body = body;
            toast.Group = body.gameObject.AddComponent<CanvasGroup>();
            toast.Group.interactable = false;
            toast.Group.blocksRaycasts = false;

            Text label = UiKit.NewText(body, "Label", UiStrings.SpeedToast, UiTypography.Toast, TextAnchor.MiddleCenter, Palette.HudText);
            UiKit.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(480, 100));
            toast.Text = label;

            toast.Dots = new Image[SpeedToast.MaxDots];
            const float dot = 18f, gap = 14f;
            float x0 = -(SpeedToast.MaxDots - 1) * (dot + gap) * 0.5f;
            for (int i = 0; i < SpeedToast.MaxDots; i++)
            {
                Image d = UiKit.NewBlock(body, "Dot" + i, Color.white);
                UiKit.Place(d.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(x0 + i * (dot + gap), 26f), new Vector2(dot, dot));
                var o = d.gameObject.AddComponent<Outline>();
                o.effectColor = Palette.Ink;
                o.effectDistance = new Vector2(3f, -3f);
                toast.Dots[i] = d;
            }
            toast.Hide();
        }

        private static void BuildIcon(HudView view, Transform parent, PowerUpKind kind, Sprite sprite)
        {
            RectTransform rt = UiKit.NewRect("PowerUp_" + kind, parent);
            UiKit.Place(rt, new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(HudView.IconSize, HudView.IconSize));

            // Arka disk (Ink %55: acik bulutta da halka okunsun), halka izi + dolu kisim (radyal)
            Image disc = UiKit.NewImage(rt, "Disc", PixelIcons.Disc(), new Color(Palette.Ink.r / 255f, Palette.Ink.g / 255f, Palette.Ink.b / 255f, 0.55f));
            UiKit.Stretch(disc.rectTransform);
            Image track = UiKit.NewImage(rt, "RingTrack", PixelIcons.Ring(), new Color(1f, 1f, 1f, 0.3f));
            UiKit.Stretch(track.rectTransform);
            Image ring = UiKit.NewImage(rt, "RingFill", PixelIcons.Ring(), Palette.HudText);
            UiKit.Stretch(ring.rectTransform);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = false;
            ring.fillAmount = 1f;

            Image icon = UiKit.NewImage(rt, "Icon", sprite, Color.white);
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(72, 72));
            icon.preserveAspect = true;

            rt.gameObject.SetActive(false);
            view.Icons[(int)kind] = new HudView.PowerIcon { Kind = kind, Root = rt, Ring = ring };
        }
    }
}
