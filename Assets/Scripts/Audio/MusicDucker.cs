using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Muzik sesini yayla kisar/geri acar (oyun sonu: 1 -> DuckedVolume). Sure yok; kutle-yay-sonumleme
    /// (SoftSlowHeavy). Ses icin ReducedMotion gerekmez.
    /// </summary>
    public sealed class MusicDucker
    {
        public const float FullVolume = 1f;
        public const float DuckedVolume = 0.35f;

        private readonly Spring _spring = SpringPresets.Create(SpringPreset.SoftSlowHeavy, FullVolume);

        public bool Ducked { get; private set; }

        /// <summary>Mevcut carpan (0..1).</summary>
        public float Volume => Mathf.Clamp01(_spring.Value);

        public void SetDucked(bool ducked) => Ducked = ducked;

        /// <summary>Yayi dt kadar ilerletir, yeni carpani dondurur.</summary>
        public float Step(float dt)
        {
            _spring.Step(Ducked ? DuckedVolume : FullVolume, dt);
            return Volume;
        }

        /// <summary>Aninda tam sese doner (yeniden baslatma).</summary>
        public void Snap()
        {
            Ducked = false;
            _spring.Snap(FullVolume);
        }
    }
}
