using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Visual;
using UnityEngine;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Oyun sonu paneli: mesafe, skor, coin; rekorsa "New record!" ve tek dokunusla "Again" (metinler UiStrings'ten).
    /// Panel asagidan LightBouncy ile cikar; rekor yazisi panel OTURUNCA SnappyBouncy durtusu
    /// alir (zamanlayici yok: pose.Settled). Tekrar -> RestartRequested (GameWiring baglar).
    /// ReducedMotion: panel yerinde belirir, rekor yazisi sabit.
    /// </summary>
    public sealed class GameOverView : MonoBehaviour
    {
        private const float RecordPulseVelocity = 4f;
        private const float RiseFrom = -1500f;

        public event Action RestartRequested;

        internal CanvasGroup Group;
        internal UiSpringPose Card, RecordPose;
        internal Text DistanceValue, ScoreValue, CoinValue;
        internal GameObject RecordRoot;
        public UiButton RestartButton { get; internal set; }

        public bool IsShown { get; private set; }
        public bool RecordVisible { get { return RecordRoot != null && RecordRoot.activeSelf; } }
        public float RecordScale { get { return RecordPose != null ? RecordPose.Scale : 1f; } }
        public string ScoreString { get { return ScoreValue != null ? ScoreValue.text : null; } }
        public string DistanceString { get { return DistanceValue != null ? DistanceValue.text : null; } }
        public string CoinString { get { return CoinValue != null ? CoinValue.text : null; } }

        /// <summary>Baslik metni (Run over / Grumbo caught you!).</summary>
        internal Text Title;
        public string TitleString { get { return Title != null ? Title.text : null; } }

        /// <summary>Basligi degistirir (oyun sonu nedeni; UiStrings.RunOverTitle).</summary>
        public void SetTitle(string text)
        {
            if (Title != null) Title.text = text;
        }

        private bool _reduced;
        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                foreach (var p in GetComponentsInChildren<UiSpringPose>(true)) p.ReducedMotion = value;
            }
        }

        private bool _pulsePending;

        public void Show(int score, int distanceMeters, int coins, bool newRecord)
        {
            ScoreValue.text = UiKit.FormatInt(score);
            DistanceValue.text = UiStrings.DistanceMeters(distanceMeters);
            CoinValue.text = UiKit.FormatInt(coins);
            RecordRoot.SetActive(newRecord);
            RecordPose.SnapToTarget();
            _pulsePending = newRecord && !_reduced;

            if (IsShown) return;
            IsShown = true;
            Group.interactable = true;
            Group.blocksRaycasts = true;
            Card.PlaceHidden();
            Card.MoveTo(1f, 0f);   // asagidan LightBouncy
        }

        public void Hide()
        {
            if (!IsShown) return;
            IsShown = false;
            _pulsePending = false;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            Card.MoveTo(1f, Card.HiddenOffset);
        }

        private void Update()
        {
            Tick();
        }

        public void Tick()
        {
            if (_pulsePending && IsShown && Card.Progress >= 0.9f && Card.Settled)
            {
                _pulsePending = false;
                RecordPose.Pulse(RecordPulseVelocity);   // yazi, panel oturunca sekme
            }
        }

        internal void RaiseRestart() { RestartRequested?.Invoke(); }

        // --- Kurulum -----------------------------------------------------------

        public static GameOverView Build(Transform frame)
        {
            RectTransform root = UiKit.NewRect("GameOver", frame);
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<GameOverView>();
            view.Group = root.gameObject.AddComponent<CanvasGroup>();

            Image card = UiKit.NewImage(root, "Card", UiKit.PanelSprite(Palette.HudText, true, 6), Color.white, 8f);
            UiKit.Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 90f), new Vector2(900, 1060));
            view.Card = card.gameObject.AddComponent<UiSpringPose>();
            view.Card.HiddenOffset = RiseFrom;          // LightBouncy offset yayi (varsayilan)
            view.Card.CaptureBase();

            Text title = UiKit.NewText(card.transform, "Title", UiStrings.RunOver, UiTypography.Heading, TextAnchor.MiddleCenter, Palette.Ink);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 440f), new Vector2(800, 110));
            view.Title = title;

            // Yeni rekor: yazi + Accent "yeni rekor cizgisi"
            RectTransform record = UiKit.NewRect("Record", card.transform);
            UiKit.Place(record, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 285f), new Vector2(700, 120));
            Text recordText = UiKit.NewText(record, "Text", UiStrings.NewRecord, UiTypography.Record, TextAnchor.MiddleCenter, Palette.Ink);
            UiKit.Place(recordText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, 0), new Vector2(700, 96));
            Image line = UiKit.NewBlock(record, "Line", Palette.Accent);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(360, 12));
            view.RecordPose = record.gameObject.AddComponent<UiSpringPose>();
            view.RecordPose.FadeWithProgress = false;
            view.RecordPose.SetScalePreset(SpringPreset.SnappyBouncy);
            view.RecordPose.CaptureBase();
            view.RecordRoot = record.gameObject;

            view.DistanceValue = Row(card.transform, UiStrings.Distance, UiStrings.DistanceMeters(0), 105f, true);
            view.ScoreValue = Row(card.transform, UiStrings.Score, "0", -35f, false);
            view.CoinValue = Row(card.transform, UiStrings.Coins, "0", -175f, true);

            UiButton again = UiButton.Create(card.transform, "RestartButton", UiStrings.Again, new Vector2(720, 170),
                                             Palette.Accent, Palette.Ink, UiTypography.ButtonBig, 6f, 11);
            UiKit.Place((RectTransform)again.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -395f), new Vector2(720, 170));
            again.Pose.CaptureBase();
            again.Clicked += view.RaiseRestart;
            view.RestartButton = again;

            view.Group.interactable = false;
            view.Group.blocksRaycasts = false;
            view.Card.PlaceHidden();
            return view;
        }

        // Ton basamagiyla ayrilan satir (alternatif zemin), etiket solda, deger sagda.
        private static Text Row(Transform parent, string label, string value, float y, bool tinted)
        {
            RectTransform row = UiKit.NewRect("Row_" + label, parent);
            UiKit.Place(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(780, 124));
            if (tinted)
            {
                Image bg = UiKit.NewBlock(row, "Bg", Palette.CloudBase);
                UiKit.Stretch(bg.rectTransform);
            }
            Text l = UiKit.NewText(row, "Label", label, UiTypography.Label, TextAnchor.MiddleLeft, Palette.Shadow);
            UiKit.Place(l.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28f, 0), new Vector2(300, 100));
            Text v = UiKit.NewText(row, "Value", value, UiTypography.Value, TextAnchor.MiddleRight, Palette.Ink);
            UiKit.Place(v.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-28f, 0), new Vector2(460, 110));
            return v;
        }
    }
}
