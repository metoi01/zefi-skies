using Bendrunner.Core.Chunks;

namespace Bendrunner.Core.Chase
{
    /// <summary>
    /// Sersemleme + ikinci sans + kovalayici Grumbo sabitlerinin TEK yeri (dunya cesitliligi
    /// tasarimindaki "Kurallar" tablosu). Saf C#; Unity'ye bagli degil.
    /// </summary>
    public static class ChaseTuning
    {
        // ---- Toparlanma ----

        /// <summary>Toparlanma: bu kadar saniye temiz kosu (ikinci sersemleme olmadan).</summary>
        public const float RecoverySeconds = 10f;

        /// <summary>Toparlanma sirasinda alinan her coin toparlanmayi bu kadar saniye kisaltir.</summary>
        public const float RecoveryCoinCredit = 0.2f;

        /// <summary>Toparlanma en az bu kadar saniye surer (coin indirimi ne olursa olsun).</summary>
        public const float RecoveryMinSeconds = 6f;

        // ---- Sersemleme ani ----

        /// <summary>Sersemlemeden sonra bu kadar saniye yalniz engellere dokunulmazlik (ayni engel ikinci kez saymaz).</summary>
        public const float InvulnerableSeconds = 1.2f;

        /// <summary>Hiz carpani sersemlemede bu degere duser, SoftSlowHeavy yayiyla 1'e doner (v_lo = 0,65 x 12 = 7,8).</summary>
        public const float StumbleSpeedFactor = PassabilityTuning.StumbleSpeedFactor;

        /// <summary>Kombo (near-miss carpani) bu kadar basamak duser; sifirlanmaz.</summary>
        public const int ComboStepDown = 1;

        /// <summary>Flow gostergesinden dusulen oran (0,3 = %30). Fever surer (Fever sirasinda gosterge dolu kalir).</summary>
        public const float FlowDrainFraction = 0.3f;

        // ---- Haksizlik guvencesi (baglama GameWiring'de: ChunkClearer + telegraph bastirma) ----

        /// <summary>Sersemlemede [pz, pz + v x ClearLeadSeconds] icindeki engeller seker kirintisina doner.</summary>
        public const float ClearLeadSeconds = 1.6f;

        /// <summary>Sersemlemeden sonra bu kadar saniye yeni Drop telegraph'i baslamaz.</summary>
        public const float TelegraphSuppressSeconds = 1.2f;

        /// <summary>Kirinti efektinin en cok quad sayisi (havuzlu).</summary>
        public const int MaxCrumbQuads = 12;

        // ---- Grumbo mesafesi (m, oyuncunun arkasinda) ----

        /// <summary>Gizli: Grumbo bu kadar geride (kadrajda yok).</summary>
        public const float HiddenDistance = 14f;

        /// <summary>Sersemleme aninda hedef mesafe; toparlanma ilerledikce dogrusal olarak HiddenDistance'a doner.</summary>
        public const float NearDistance = 3.5f;

        // ---- HUD ----

        /// <summary>Ekran alt kenari dither bandinin en buyuk yuksekligi (ic piksel; 320 ic piksel yuksekliginde).</summary>
        public const int EdgeMaxInternalPixels = 10;
    }
}
