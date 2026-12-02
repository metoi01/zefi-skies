using System;
using Bendrunner.Core.Motion;
using Bendrunner.Core.Score;
using Bendrunner.UI;
using UnityEngine;

namespace Bendrunner.Fever
{
    /// <summary>
    /// Fever Boost'un oyuncu tarafi (saf C#; PlayerController sahibi, her Playing karesinde Tick). Seviyeyi ve kalan
    /// sureyi RunSession'dan (UiRoot.Instance.Session) okur; test icin LevelSource/RemainingSource verilebilir.
    ///
    /// (a) Hiz: oran yayi SoftSlowHeavy ("agir ama hafif": m 3, k 224, c 45; f ~1,37 Hz, zeta ~0,87, asmasi ~%0,3)
    ///     hedef FeverSpeedBoostFor(seviye) (0 / 0,10 / 0,15 / 0,20); Fever bitince ayni yayla 0'a doner. Sinir:
    ///     FeverSpeed.Apply (min(1,3 v_taban, 31,2)). Elle sure yok.
    /// (b) Dokunulmazlik: seviye &gt; 0 iken ve Fever sonrasi hiz yayi tabana donene dek engel temasi ceza vermez (Bump: FeverEvents.Bumped -&gt; kamera durtusu).
    ///     Gap: Fever'da zemin varmis gibi (BridgeGap); Fever o an bir Gap ustunde biterse kopru Gap bitene dek surer.
    ///     Rampasiz vagon onu: Fever'da on yuz temasi ceza vermez ve zemin kurali Pufo'yu tek karede guverteye alir (gorunur
    ///     sicrama; kalkanla ayni davranis, kabul edilen tasarim). Govdenin icinden gecilmez.
    /// (c) Bitis uyarisi: son FeverWarningSeconds'ta tek "cekme" ile sonumlu osilator (m 1, f 3 Hz, zeta 0,12: ~1 sn'de %10'a
    ///     soner) Blink01'i kisa yanip sondurur; gokkusagi seridi bunu kullanir. Hareketi azalt: yanip sonme yok.
    /// Aura YOK (kontur parlamasi hicbir karede okunmuyordu; kaldirildi).
    /// </summary>
    public sealed class FeverBoost
    {
        public const float BlinkFrequency = 3f;
        public const float BlinkDampingRatio = 0.12f;
        /// <summary>Yanip sonmede seridin en cok kisilma orani.</summary>
        public const float BlinkDepth = 0.6f;

        /// <summary>Test kancasi: verilirse seviye buradan okunur (yoksa RunSession, yalniz Playing'de).</summary>
        public Func<int> LevelSource { get; set; }
        /// <summary>Test kancasi: verilirse kalan sure buradan okunur.</summary>
        public Func<double> RemainingSource { get; set; }

        private readonly Spring _speed = SpringPresets.Create(SpringPreset.SoftSlowHeavy);
        private readonly Spring _blink;
        private bool _bridging;
        private bool _warned;

        public FeverBoost()
        {
            double wd = 2.0 * Math.PI * BlinkFrequency;
            double wn = wd / Math.Sqrt(1.0 - BlinkDampingRatio * BlinkDampingRatio);
            _blink = new Spring(1f, (float)(wn * wn), (float)(2.0 * BlinkDampingRatio * wn));
        }

        /// <summary>Son Tick'teki Fever seviyesi (0 = yok).</summary>
        public int Level { get; private set; }
        public bool Active => Level > 0;
        /// <summary>
        /// Fever dokunulmazligi: engel temasi ve Gap dususu ceza vermez. Fever bitince kuyruk: hiz yayi tabana donene dek
        /// (artis &gt; TailBoostEnd; SoftSlowHeavy'de ~0,5 sn) VE Fever bitisinde havada/eylemdeyse (ziplama, kayma, dalis) yere
        /// basip eylem bitene dek; ikisi de en cok MaxTailSeconds (2 sn). Bitisten sonra yeni ziplama kuyrugu yeniden acmaz.
        /// </summary>
        public bool Invulnerable => Level > 0 || (_sinceEnd < MaxTailSeconds && (_speed.Value > TailBoostEnd || _airHold));

        /// <summary>Fever sonrasi kuyruk dokunulmazliginin tavani (sn).</summary>
        public const float MaxTailSeconds = 2f;
        private float _sinceEnd = float.PositiveInfinity; // Fever bitisinden beri (Fever surerken 0)
        private bool _airHold;                           // bitiste havadaydi/eylemdeydi ve hala oyle

        /// <summary>Fever sonrasi dokunulmazligin bittigi hiz artisi orani (%1: hiz tabanin %1'i icinde).</summary>
        public const float TailBoostEnd = 0.01f;
        /// <summary>Kalan sure FeverWarningSeconds'in altinda (bitis uyarisi).</summary>
        public bool Warning { get; private set; }
        /// <summary>Hiz artisi orani (yay degeri; carpan 1 + bu).</summary>
        public float SpeedBoost => _speed.Value;
        /// <summary>Yanip sonme carpani 0..1 (1 = tam parlak); gokkusagi seridi bunu kullanir.</summary>
        public float Blink01 { get; private set; } = 1f;
        /// <summary>Yutulan engel temasi sayisi (test/izleme).</summary>
        public int Bumps { get; private set; }

        private static RunSession Session => UiRoot.Instance != null ? UiRoot.Instance.Session : null;

        private int ReadLevel()
        {
            if (LevelSource != null) return LevelSource();
            RunSession s = Session;
            return s != null && GameLogic._gameState == GameLogic.GameState.Playing ? s.FeverLevel : 0;
        }

        private double ReadRemaining()
        {
            if (RemainingSource != null) return RemainingSource();
            RunSession s = Session;
            return s != null ? s.FeverRemaining : 0.0;
        }

        /// <summary>inAirAction: oyuncu havada ya da ziplama/kayma/dalis eyleminde (PlayerController verir).</summary>
        public void Tick(float dt, bool reducedMotion, bool inAirAction = false)
        {
            Level = ReadLevel();
            if (Level > 0) { _sinceEnd = 0f; _airHold = true; }
            else { if (_sinceEnd < float.PositiveInfinity) _sinceEnd += dt; _airHold = _airHold && inAirAction; }
            bool active = Level > 0;
            Warning = active && ReadRemaining() <= ScoreTuning.FeverWarningSeconds;
            if (Warning && !_warned && !reducedMotion) _blink.Snap(1f); // uyari basinda tek cekme
            _warned = Warning;

            _speed.Step(ScoreTuning.FeverSpeedBoostFor(Level), dt);

            if (reducedMotion)
            {
                _blink.Snap(0f);
            }
            else
            {
                _blink.Step(0f, dt);
            }
            // Osilator +-1 arasi sonumlu: |x| kadar kisilir (cekmede tam kisik, sonra soner).
            Blink01 = 1f - BlinkDepth * Mathf.Clamp01(Mathf.Abs(_blink.Value));
        }

        /// <summary>Fever'li hiz (FeverSpeed.Apply): baseSpeed Fever'siz hiz, designSpeed egri hizi.</summary>
        public float ApplySpeed(float baseSpeed, float designSpeed)
        {
            return FeverSpeed.Apply(baseSpeed, designSpeed, _speed.Value);
        }

        /// <summary>
        /// Gap koprusu: true ise o karede Gap yokmus gibi davranilir. Fever surerken hep true; Fever bittiginde oyuncu
        /// bir Gap ustundeyse o Gap bitene dek true kalir (koprunun ortasinda dusmez).
        /// </summary>
        public bool BridgeGap(bool overGap)
        {
            _bridging = Invulnerable || (_bridging && overGap);
            return _bridging;
        }

        /// <summary>Dokunulmazlik bir engel temasini yuttu: olay yayilir (kamera durtusu). Ceza yok.</summary>
        public void Bump(Vector3 pos)
        {
            Bumps++;
            FeverEvents.RaiseBumped(pos);
        }

        public void Reset()
        {
            Level = 0;
            Warning = false;
            _warned = false;
            _bridging = false;
            _speed.Snap(0f);
            _sinceEnd = float.PositiveInfinity;
            _airHold = false;
            _blink.Snap(0f);
            Blink01 = 1f;
        }
    }
}
