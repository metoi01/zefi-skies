using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Combo
{
    /// <summary>
    /// Kombo seviyesi (saf C#). Girdi: near-miss carpani (1..5) ve Fever. Cikti: tam sayi Level (0..5) ve
    /// yayla yumusatilmis Level01 (0..1; SoftSlowHeavy: "yumusak, agir", ~1,4 Hz, zeta ~0,87, asmasiz).
    /// Cikis ve dusus ayni yayla (carpisma carpani 1'e dusurunce seviye yavasca iner). ReducedMotion: tek adim.
    /// </summary>
    public sealed class ComboState
    {
        private readonly Spring _level01 = SpringPresets.Create(SpringPreset.SoftSlowHeavy);

        public int Level { get; private set; }
        public int Multiplier { get; private set; } = ComboTuning.BaseMultiplier;
        public bool Fever { get; private set; }

        /// <summary>Yumusatilmis seviye (0..1).</summary>
        public float Level01 => Mathf.Clamp01(_level01.Value);

        /// <summary>Yumusatilmis seviye, seviye biriminde (0..5).</summary>
        public float SmoothLevel => Level01 * ComboTuning.MaxLevel;

        /// <summary>Son Update'te carpan artisiyla seviye yukseldi mi (ses/pop icin).</summary>
        public bool RoseFromMultiplier { get; private set; }

        /// <summary>Son Update'teki seviye farki (+ yukseldi, - dustu).</summary>
        public int LastDelta { get; private set; }

        /// <summary>Tasarim tablosu: carpan 1-&gt;0 ... 5-&gt;4; Fever +1; 0..5 kiskac.</summary>
        public static int MapLevel(int multiplier, bool fever)
        {
            int level = multiplier - ComboTuning.BaseMultiplier;
            if (fever) level += ComboTuning.FeverBonus;
            return Mathf.Clamp(level, 0, ComboTuning.MaxLevel);
        }

        public void Update(int multiplier, bool fever, float dt, bool reducedMotion)
        {
            int level = MapLevel(multiplier, fever);
            LastDelta = level - Level;
            RoseFromMultiplier = level > Level && multiplier > Multiplier;
            Level = level;
            Multiplier = multiplier;
            Fever = fever;

            float target = level / (float)ComboTuning.MaxLevel;
            if (reducedMotion) _level01.Snap(target);
            else _level01.Step(target, dt);
        }

        public void Reset()
        {
            Level = 0;
            Multiplier = ComboTuning.BaseMultiplier;
            Fever = false;
            LastDelta = 0;
            RoseFromMultiplier = false;
            _level01.Snap(0f);
        }
    }
}
