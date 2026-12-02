using UnityEngine;

namespace Bendrunner.Audio
{
    /// <summary>
    /// Klip kataloğu. Oyunda yalniz muzik baglidir; SFX alanlari bos (SFX SfxSynth ile sentezlenir, eski klipler build'e
    /// girmesin). Alanlar serilestirme uyumu ve yedek icin duruyor. Editor'da Bendrunner.EditorTools.AudioCatalogBuilder kodla uretir
    /// (Assets/Audio/Resources/AudioCatalog.asset; Resources altinda oldugu icin
    /// Resources.Load&lt;AudioCatalog&gt;("AudioCatalog") ile de bulunur).
    /// </summary>
    public sealed class AudioCatalog : ScriptableObject
    {
        public AudioClip coin;
        public AudioClip gameOver;
        public AudioClip feverStart;
        public AudioClip feverEnd;
        public AudioClip newRecord;
        public AudioClip whoosh;      // NearMiss + Slide
        public AudioClip powerUp;
        public AudioClip jump;
        public AudioClip click;
        public AudioClip music;

        public AudioClip GetClip(SfxId id)
        {
            switch (id)
            {
                case SfxId.Coin:       return coin;
                case SfxId.GameOver:   return gameOver;
                case SfxId.FeverStart: return feverStart;
                case SfxId.FeverEnd:   return feverEnd;
                case SfxId.NewRecord:  return newRecord;
                case SfxId.NearMiss:   return whoosh;
                case SfxId.Slide:      return whoosh;
                case SfxId.PowerUp:    return powerUp;
                case SfxId.Jump:       return jump;
                case SfxId.Click:      return click;
                case SfxId.FeverLevelUp: return feverStart;   // yedek klip (oyunda sentez calar)
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(id), id, "Bilinmeyen SfxId.");
            }
        }
    }
}
