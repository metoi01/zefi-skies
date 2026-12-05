namespace Bendrunner.World
{
    /// <summary>Dunya olculeri (sozlesme): seritler x = -4, 0, +4; yol yuzeyi y = 0.</summary>
    public static class WorldLayout
    {
        public const float LaneSpacing = 4f;
        public const float RoadHalfWidth = 6f;

        /// <summary>Engel genisligi (Block ve Low/High collider'i).</summary>
        public const float ObstacleWidth = 3.4f;
        public const float BlockHeight = 2.5f;

        /// <summary>
        /// Uzun barikat (Block + ObstacleFlags.Tall) collider ve gorsel boyu: yuksek ziplama ayak tepesi (2,2) + Pufo gorsel
        /// boyu (1,2) + 0,4 pay. Yerden ziplamada tepede bile Pufo'nun ustu barikatin altinda kalir: "atlanabilir gorunup carpan" engel olmaz.
        /// Tasarim notu: guverteden (ayak 2,5) ziplayan oyuncu (JumpV0 5,4: tepe 3,99) uzun barikati ~0,19 m payla, ayagi
        /// barikat ustunde ~0,39 sn kalarak asabilir; vagon ustu bu kasitli bir cikis yoludur.
        /// Vagon on yuzu ve guverte BlockHeight'ta kalir.
        /// </summary>
        public const float TallBlockHeight = 3.8f;
        public const float LowHeight = 0.8f;

        /// <summary>High kemerinin ALT kenari: egilen 0.9'luk oyuncu gecer, ayakta 2.0'lik carpar.</summary>
        public const float HighBottom = 1.2f;
        public const float HighTop = 2.0f;

        public static float LaneX(int lane)
        {
            return (lane - 1) * LaneSpacing;
        }
    }
}
