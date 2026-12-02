using Bendrunner.Core.Motion;

namespace Bendrunner.Core.Chase
{
    /// <summary>
    /// Grumbo'nun oyuncunun arkasindaki mesafesi d (m), saf C#. Hedef durumdan cikar, hareket yaydan:
    ///   toparlanma yok: HiddenDistance (14 m, gizli);
    ///   toparlanma suruyor: NearDistance + (HiddenDistance - NearDistance) x Recovery01 (3,5 -&gt; 14 dogrusal).
    /// Yay SoftSlowHeavy (m 3, k 224, c 45; Feel.words "soft, slow, heavy": 1,37 Hz, zeta 0,87, ~%0,4 asma):
    /// sersemlemede agir bir bulut gibi yaklasir, asmadan oturur. Hareketi azalt: hedefe aninda (yaklasma yine gorunur,
    /// oyun bilgisi: hedef toparlanmayla dogrusal ilerler).
    /// </summary>
    public sealed class ChaserDistance
    {
        private readonly Spring _d = SpringPresets.Create(SpringPreset.SoftSlowHeavy, ChaseTuning.HiddenDistance);

        public float Distance => _d.Value;

        public float Velocity => _d.Velocity;

        /// <summary>Yakinlik 0..1: 0 gizli (14 m), 1 en yakin (3,5 m). Kiskacli.</summary>
        public float Closeness01 => Closeness(_d.Value);

        public static float Closeness(float distance)
        {
            float c = (ChaseTuning.HiddenDistance - distance) / (ChaseTuning.HiddenDistance - ChaseTuning.NearDistance);
            return c < 0f ? 0f : (c > 1f ? 1f : c);
        }

        /// <summary>Durumdan hedef mesafe.</summary>
        public static float Target(StumbleState state)
        {
            if (state == null || !state.IsRecovering) return ChaseTuning.HiddenDistance;
            return ChaseTuning.NearDistance + (ChaseTuning.HiddenDistance - ChaseTuning.NearDistance) * state.Recovery01;
        }

        public float Tick(StumbleState state, float dt, bool reducedMotion)
        {
            float target = Target(state);
            if (reducedMotion) _d.Snap(target);
            else _d.Step(target, dt);
            return _d.Value;
        }

        public void Reset()
        {
            _d.Snap(ChaseTuning.HiddenDistance);
        }
    }
}
