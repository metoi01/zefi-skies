namespace Bendrunner.Core.Input
{
    public enum JumpDecision
    {
        /// <summary>Yok say (havada, zemine uzak).</summary>
        Reject,
        /// <summary>Hemen zipla.</summary>
        JumpNow,
        /// <summary>Tampona al: inince hemen zipla.</summary>
        Buffer
    }

    /// <summary>
    /// Ziplama tamponu ve hosgoru kurallari: ZAMANLAYICI YOK, yalniz yukseklik/mesafe.
    /// - Yerde: hemen.
    /// - Ziplamadan zeminden ayrildiysa ve dusus &lt;= coyoteDrop: hemen (coyote).
    /// - Duserken (dikey hiz &lt;= 0) zemine kalan yukseklik &lt; bufferHeight: tampon (inince hemen).
    /// - Gerisi: yok say.
    /// </summary>
    public static class ActionRules
    {
        public static JumpDecision Jump(bool onGround, bool inJump, float verticalVelocity,
                                        float heightAboveGround, float dropSinceGround,
                                        float bufferHeight, float coyoteDrop)
        {
            if (onGround) return JumpDecision.JumpNow;
            if (!inJump && dropSinceGround <= coyoteDrop) return JumpDecision.JumpNow;
            if (verticalVelocity <= 0f && heightAboveGround < bufferHeight) return JumpDecision.Buffer;
            return JumpDecision.Reject;
        }

        /// <summary>PlayerTuning esikleriyle.</summary>
        public static JumpDecision Jump(bool onGround, bool inJump, float verticalVelocity,
                                        float heightAboveGround, float dropSinceGround)
        {
            return Jump(onGround, inJump, verticalVelocity, heightAboveGround, dropSinceGround,
                PlayerTuning.JumpBufferHeight, PlayerTuning.CoyoteDrop);
        }

        /// <summary>
        /// Havada egilme dalisi: yercekimine ek asagi ivme, hiz -diveSpeed'e kadar SUREKLI azalir (sicrama yok).
        /// Hiz zaten -diveSpeed'in altindaysa dokunmaz.
        /// </summary>
        public static float DiveVelocity(float verticalVelocity, float diveAccel, float diveSpeed, float dt)
        {
            if (verticalVelocity <= -diveSpeed || !(dt > 0f)) return verticalVelocity;
            float v = verticalVelocity - diveAccel * dt;
            return v < -diveSpeed ? -diveSpeed : v;
        }
    }
}
