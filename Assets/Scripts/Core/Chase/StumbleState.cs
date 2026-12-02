using System;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Motion;

namespace Bendrunner.Core.Chase
{
    /// <summary>Bir carpismanin (StrikeClassifier sonucu) kurallardan gecmis hali.</summary>
    public enum StrikeOutcome
    {
        /// <summary>Sayilmadi: dokunulmazlik suruyor (yalniz engeller).</summary>
        Ignored = 0,

        /// <summary>Shield yuttu (ShieldBlocked); sersemleme sayilmaz.</summary>
        Absorbed = 1,

        /// <summary>Birinci sersemleme: uyari, kosu surer, toparlanma baslar.</summary>
        Stumbled = 2,

        /// <summary>Toparlanma surerken ikinci sersemleme: Grumbo yakaladi (Game over).</summary>
        Caught = 3,

        /// <summary>On yuz carpmasi: Game over.</summary>
        Crashed = 4
    }

    /// <summary>Kosunun bitis nedeni (oyun sonu ekrani).</summary>
    public enum RunEndCause
    {
        Crash = 0,
        Caught = 1
    }

    /// <summary>
    /// Sersemleme ve ikinci sans kurallari, saf C#; zaman disaridan (dt) verilir.
    ///  - Toparlanma disinda Stumble = uyari (Stumbled); toparlanma surerken Stumble = Caught.
    ///  - Crash her zaman Crashed; Absorbed (Shield) hicbir sey degistirmez.
    ///  - Sersemlemeden sonra InvulnerableSeconds boyunca engel temaslari Ignored (Shield yine Absorbed).
    ///  - Toparlanma: RecoverySeconds temiz kosu; toparlanmada alinan her coin RecoveryCoinCredit kisaltir; en az RecoveryMinSeconds.
    ///  - Hiz carpani sersemlemede StumbleSpeedFactor'e (0,65) iner, SoftSlowHeavy yayiyla (m 3, k 224, c 45) 1'e doner.
    /// Kombo/Flow cezasi ve gorunum cagirana aittir (Stumbled sonucunu gorunce uygular).
    /// </summary>
    public sealed class StumbleState
    {
        // His "yumusak, yavas, agir" (Feel.words "soft, slow, heavy": m 3, f 1,37 Hz, zeta 0,87): hiz geri yavas, asmasiz gelir.
        private readonly Spring _speed = SpringPresets.Create(SpringPreset.SoftSlowHeavy, 1f);

        public bool IsRecovering { get; private set; }

        /// <summary>Toparlanmada gecen temiz kosu suresi (sn).</summary>
        public float RecoveryElapsed { get; private set; }

        /// <summary>Toparlanmada alinan coin sayisi.</summary>
        public int RecoveryCoins { get; private set; }

        /// <summary>Kalan dokunulmazlik (sn).</summary>
        public float InvulnerableLeft { get; private set; }

        /// <summary>Bu kosudaki sersemleme sayisi (Caught dahil degil).</summary>
        public int StumbleCount { get; private set; }

        /// <summary>Bu kosuda kac kez toparlanildi.</summary>
        public int RecoveryCount { get; private set; }

        public bool IsInvulnerable => InvulnerableLeft > 0f;

        /// <summary>Hiz carpani (1 = normal; sersemlemede 0,65'ten yayla 1'e).</summary>
        public float SpeedFactor => _speed.Value;

        /// <summary>Gereken toparlanma suresi: max(RecoveryMinSeconds, RecoverySeconds - coin x RecoveryCoinCredit).</summary>
        public float RequiredRecoverySeconds => RequiredSeconds(RecoveryCoins);

        /// <summary>Toparlanma ilerlemesi 0..1 (toparlanma yoksa 1).</summary>
        public float Recovery01 => IsRecovering ? Clamp01(RecoveryElapsed / RequiredRecoverySeconds) : 1f;

        public static float RequiredSeconds(int coins)
        {
            return Math.Max(ChaseTuning.RecoveryMinSeconds, ChaseTuning.RecoverySeconds - coins * ChaseTuning.RecoveryCoinCredit);
        }

        /// <summary>Siniflandirici sonucunu kurallardan gecirir ve durumu gunceller.</summary>
        public StrikeOutcome Strike(StrikeResult result)
        {
            if (result == StrikeResult.Absorbed) return StrikeOutcome.Absorbed;
            if (IsInvulnerable) return StrikeOutcome.Ignored;
            if (result == StrikeResult.Crash) return StrikeOutcome.Crashed;
            if (IsRecovering) return StrikeOutcome.Caught;

            IsRecovering = true;
            RecoveryElapsed = 0f;
            RecoveryCoins = 0;
            InvulnerableLeft = ChaseTuning.InvulnerableSeconds;
            StumbleCount++;
            _speed.Snap(ChaseTuning.StumbleSpeedFactor);
            return StrikeOutcome.Stumbled;
        }

        /// <summary>Kosu surerken her karede. true: bu adimda toparlanma bitti (ikinci hak geri geldi).</summary>
        public bool Tick(float dt)
        {
            if (!(dt > 0f)) return false;
            _speed.Step(1f, dt);
            if (InvulnerableLeft > 0f) InvulnerableLeft = Math.Max(0f, InvulnerableLeft - dt);
            if (!IsRecovering) return false;
            RecoveryElapsed += dt;
            if (RecoveryElapsed < RequiredRecoverySeconds) return false;
            IsRecovering = false;
            RecoveryCount++;
            return true;
        }

        /// <summary>Coin alindi: toparlanma suruyorsa gereken sureyi kisaltir.</summary>
        public void AddCoin()
        {
            if (IsRecovering) RecoveryCoins++;
        }

        /// <summary>Yeni kosu: her sey sifir.</summary>
        public void Reset()
        {
            IsRecovering = false;
            RecoveryElapsed = 0f;
            RecoveryCoins = 0;
            InvulnerableLeft = 0f;
            StumbleCount = 0;
            RecoveryCount = 0;
            _speed.Snap(1f);
        }

        private static float Clamp01(float x)
        {
            return x < 0f ? 0f : (x > 1f ? 1f : x);
        }
    }
}
