using System;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Hiz kilometre taslari (saf): Speed01 ThemeTuning.SpeedMilestones esiklerini (%25/%50/%75/%100) her
    /// kosuda bir kez gecince Reached(seviye 1..4). Tek karede birden cok esik gecilirse sirayla hepsi gelir.
    /// Reset yeni kosuda.
    /// </summary>
    public sealed class SpeedMilestones
    {
        public event Action<int> Reached;

        /// <summary>Bu kosuda ulasilan en yuksek seviye (0 = hic).</summary>
        public int Level { get; private set; }

        public void Update(float speed01)
        {
            if (float.IsNaN(speed01)) return;
            float[] th = ThemeTuning.SpeedMilestones;
            while (Level < th.Length && speed01 >= th[Level] - ThemeTuning.MilestoneEpsilon)
            {
                Level++;
                Action<int> h = Reached;
                if (h != null) h(Level);
            }
        }

        public void Reset()
        {
            Level = 0;
        }
    }
}
