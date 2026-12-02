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
