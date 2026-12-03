using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.UI
{
    /// <summary>
    /// Bir RectTransform'un olcek ve dikey kaymasini iki YAY ile surer (elle sure/ease yok).
    /// Hedef degisince yay mevcut konum ve hizdan devam eder (yarida tutma).
    ///
    /// Gizli durum: HiddenOffset (kayma) ya da HiddenScale (olcek) ile tanimlanir; saydamlik
    /// bu durumdan TURETILIR (zamanlayici yok): ilerleme 0 = gizli, 1 = gorunur.
    /// ReducedMotion: yay yok, hedefe tek adimda gider; durtu yok.
    /// </summary>
    public sealed class UiSpringPose : MonoBehaviour
    {
        public float TargetScale = 1f;
        public float TargetOffset;
        /// <summary>Gizliyken dikey kayma (0: kayma ile gizlenmez).</summary>
        public float HiddenOffset;
        /// <summary>Gizliyken olcek (1: olcek ile gizlenmez).</summary>
        public float HiddenScale = 1f;
        public bool FadeWithProgress = true;

        private RectTransform _rt;
        private CanvasGroup _group;
        private Spring _scale;
        private Spring _offset;
        private Vector2 _basePos;
        private bool _ready;
        private bool _reduced;

        public bool ReducedMotion
        {
            get { return _reduced; }
            set
            {
                _reduced = value;
                if (value) SnapToTarget();
            }
        }

        public float Scale { get { Ensure(); return _scale.Value; } }
        public float Offset { get { Ensure(); return _offset.Value; } }

        /// <summary>0 = gizli, 1 = tamamen gorunur (yay asimda 1'i gecebilir).</summary>
        public float Progress
        {
            get
            {
                Ensure();
                if (Mathf.Abs(HiddenOffset) > 0.0001f)
                    return 1f - Mathf.Abs(_offset.Value) / Mathf.Abs(HiddenOffset);
                if (Mathf.Abs(1f - HiddenScale) > 0.0001f)
                    return (_scale.Value - HiddenScale) / (1f - HiddenScale);
                return 1f;
            }
        }

        public bool Settled
        {
            get
            {
                Ensure();
                return Mathf.Abs(_scale.Value - TargetScale) < 0.002f && Mathf.Abs(_scale.Velocity) < 0.02f
                    && Mathf.Abs(_offset.Value - TargetOffset) < 0.1f && Mathf.Abs(_offset.Velocity) < 1f;
            }
        }

        private void Ensure()
        {
            if (_ready) return;
            _rt = (RectTransform)transform;
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _scale = SpringPresets.Create(SpringPreset.Snappy, 1f);
            _offset = SpringPresets.Create(SpringPreset.LightBouncy, 0f);
            _basePos = _rt.anchoredPosition;
            _ready = true;
        }

        /// <summary>Su anki anchoredPosition taban konum olur (dizilimi bitirdikten sonra cagir).</summary>
        public void CaptureBase()
        {
            Ensure();
            _basePos = _rt.anchoredPosition - new Vector2(0f, _offset.Value);
        }

        public UiSpringPose SetScalePreset(SpringPreset p) { Ensure(); Copy(SpringPresets.Create(p), _scale); return this; }
        public UiSpringPose SetOffsetPreset(SpringPreset p) { Ensure(); Copy(SpringPresets.Create(p), _offset); return this; }

        /// <summary>Kayma yayini dogrudan kutle/sertlik/sonumlemeyle kurar (on ayarda olmayan bir his icin).</summary>
        public UiSpringPose SetOffsetSpring(float mass, float stiffness, float damping)
        {
            Ensure();
            Copy(new Spring(mass, stiffness, damping), _offset);
            return this;
        }

        /// <summary>Olcek yayini dogrudan kutle/sertlik/sonumlemeyle kurar.</summary>
        public UiSpringPose SetScaleSpring(float mass, float stiffness, float damping)
        {
            Ensure();
            Copy(new Spring(mass, stiffness, damping), _scale);
            return this;
        }

        private static void Copy(Spring from, Spring to)
        {
            to.Mass = from.Mass;
            to.Stiffness = from.Stiffness;
            to.Damping = from.Damping;
        }

        /// <summary>Yeni hedef; yay mevcut durumdan devam eder.</summary>
        public void MoveTo(float scale, float offset)
        {
            Ensure();
            TargetScale = scale;
            TargetOffset = offset;
            if (_reduced) SnapToTarget();
            else enabled = true;
        }

        /// <summary>Yalniz olcek hedefi (basis/birakis). ReducedMotion'da olcek degismez.</summary>
        public void SetScaleTarget(float scale)
        {
            Ensure();
            if (_reduced) return;
            TargetScale = scale;
            enabled = true;
        }

        /// <summary>Gizli durumu aninda koyar (yay durur).</summary>
        public void PlaceHidden()
        {
            Ensure();
            TargetScale = HiddenScale;
            TargetOffset = HiddenOffset;
            SnapToTarget();
        }

        public void SnapToTarget()
        {
            Ensure();
            _scale.Snap(TargetScale);
            _offset.Snap(TargetOffset);
            Apply();
        }

        /// <summary>Olcege hiz ekler (durtu). ReducedMotion'da yok sayilir.</summary>
        public void Pulse(float velocity)
        {
            Ensure();
            if (_reduced) return;
            _scale.Impulse(velocity);
            enabled = true;
        }

        public void Tick(float dt)
        {
            Ensure();
            _scale.Step(TargetScale, dt);
            _offset.Step(TargetOffset, dt);
            Apply();
            if (Settled)
            {
                _scale.Snap(TargetScale);
                _offset.Snap(TargetOffset);
                Apply();
                enabled = false;
            }
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        private void Apply()
        {
            float s = Mathf.Max(0f, _scale.Value);
            _rt.localScale = new Vector3(s, s, 1f);
            _rt.anchoredPosition = _basePos + new Vector2(0f, _offset.Value);
            if (FadeWithProgress) _group.alpha = Mathf.Clamp01(Progress * 2f);
        }
    }
}
