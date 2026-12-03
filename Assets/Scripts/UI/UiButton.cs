using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Bendrunner.UI
{
    /// <summary>
    /// Piksel stili dugme. Basinca %94'e (Snappy yayi) basilir, birakinca geri seker;
    /// klavye ile odaklaninca 1 piksellik Accent cerceve (yalnizca klavye/ok ile: fare/dokunma
    /// odak halkasi cizmez). Enter/Submit ve Press() (Space) tiklar.
    /// ReducedMotion: olcek yok, basis yalniz renk degisimi.
    /// </summary>
    public sealed class UiButton : Selectable, IPointerClickHandler, ISubmitHandler
    {
        public const float PressedScale = 0.94f;

        public event Action Clicked;
        /// <summary>Pasif (interactable=false) dugmeye dokunuldu: tiklama yok, gorunur bir "olmaz" tepkisi icin.</summary>
        public event Action Refused;

        internal UiSpringPose Pose;
        internal Image Face;
        internal Image Ring;
        internal Text Label;

        public string LabelText { get { return Label != null ? Label.text : null; } }

        public bool FocusRingVisible { get { return Ring != null && Ring.enabled; } }

        /// <summary>Odak halkasini elle ac/kapat (arac ve gosterim icin).</summary>
        public void SetFocusRingVisible(bool visible) { if (Ring != null) Ring.enabled = visible; }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Press();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            Press();
        }

        /// <summary>Tiklama (fare, Enter, Space). Pasifken tiklama yok; yalniz Refused (dugmenin kendisi pasifse).</summary>
        public void Press()
        {
            if (!IsActive()) return;
            if (!IsInteractable())
            {
                if (!interactable) Refused?.Invoke();
                return;
            }
            Clicked?.Invoke();
        }

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            if (Ring != null) Ring.enabled = !(eventData is PointerEventData);
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            base.OnDeselect(eventData);
            if (Ring != null) Ring.enabled = false;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (Pose == null || Face == null) return;
            bool pressed = state == SelectionState.Pressed;
            Pose.SetScaleTarget(pressed ? PressedScale : 1f);
            if (state == SelectionState.Disabled)
                Face.color = new Color(1f, 1f, 1f, 0.5f);
            else if (pressed && Pose.ReducedMotion)
                Face.color = new Color(0.8f, 0.8f, 0.8f, 1f); // olcek yok: basis yalniz renk
            else
                Face.color = Color.white;
        }

        /// <summary>Piksel dugme kurar: yuz (Panel), etiket, odak halkasi, yay.</summary>
        public static UiButton Create(Transform parent, string name, string label, Vector2 size,
                                      Color32 fill, Color32 textColor, int fontSize, float unit, int radius)
        {
            RectTransform rt = UiKit.NewRect(name, parent);
            rt.sizeDelta = size;

            Image face = UiKit.NewImage(rt, "Face", UiKit.PanelSprite(fill, true, radius), Color.white, unit);
            face.raycastTarget = true;
            UiKit.Stretch(face.rectTransform);

            Image ring = UiKit.NewImage(rt, "FocusRing", UiKit.FocusRingSprite(), Color.white, UiKit.Px * 0.75f);
            ring.fillCenter = false;
            UiKit.Stretch(ring.rectTransform, -UiKit.Px * 2f);
            ring.enabled = false;

            Text text = UiKit.NewText(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, textColor);
            UiKit.Stretch(text.rectTransform);
            // Dudak 2 piksel: etiketi biraz yukari al, dengeli dursun.
            text.rectTransform.offsetMin = new Vector2(0f, unit);

            var btn = rt.gameObject.AddComponent<UiButton>();
            btn.transition = Transition.None;
            btn.targetGraphic = face;
            btn.Face = face;
            btn.Ring = ring;
            btn.Label = text;
            btn.Pose = rt.gameObject.AddComponent<UiSpringPose>();
            btn.Pose.FadeWithProgress = false;
            return btn;
        }
    }
}
