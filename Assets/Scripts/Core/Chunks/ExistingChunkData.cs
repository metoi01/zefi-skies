namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Mevcut 8 zemin prefab'indan (Assets/Tiles/Ground1..8Prefab.prefab) cikarilan ustveri.
    /// URETILDI: docs/chunk-extraction-notes.md icindeki hesaba gore; elle degistirirsen notu da guncelle.
    /// Z koordinati: parca merkezi (prefab koku) = 9.5, parca basi = 0, sonu = 19. Tum engeller Block (muhafazakar):
    /// alcak/yuksek ayrimi kolider yuksekliginden guvenle cikarilamadi (bkz. not, "Unity'de gorsel teyit").
    /// Tier = engel sayisindan ONERI (&lt;=3: 0, 4: 1, &gt;=5: 2); yapimci belirler.
    /// </summary>
    public static class ExistingChunkData
    {
        /// <summary>tileLength ile ayni.</summary>
        public const float ChunkLength = 19f;

        /// <summary>StartingGround.prefab: engelsiz duz zemin. Havuza GIRMEZ; oyun basi ve bos yedek icin.</summary>
        public static readonly ChunkMeta StartingGround = new ChunkMeta("StartingGround", ChunkLength, new ChunkObstacle[0], 0);

        /// <summary>Ground1..Ground8 (sirasiyla).</summary>
        public static readonly ChunkMeta[] All = new ChunkMeta[]
        {
            Ground1(),
            Ground2(),
            Ground3(),
            Ground4(),
            Ground5(),
            Ground6(),
            Ground7(),
            Ground8()
        };

        private static ChunkMeta Ground1()
        {
            return new ChunkMeta("Ground1Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(1, 3.192f, 4.086f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(2, 7.199f, 8.094f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(0, 10.947f, 11.841f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(1, 13.952f, 14.847f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.21..1.79
                new ChunkObstacle(2, 16.662f, 17.557f, ObstacleKind.Block) // Cube (Obstacle), y 0.29..1.29
            }, 2);
        }

        private static ChunkMeta Ground2()
        {
            return new ChunkMeta("Ground2Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 3.809f, 4.704f, ObstacleKind.Block), // Sphere (Obstacle), y -0.07..0.93
                new ChunkObstacle(0, 4.391f, 5.285f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.05..1.95
                new ChunkObstacle(2, 11.081f, 11.976f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(1, 15.374f, 15.374f, ObstacleKind.Block) // Quad (Obstacle), y 0.21..1.21
            }, 1);
        }

        private static ChunkMeta Ground3()
        {
            return new ChunkMeta("Ground3Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 0.231f, 0.231f, ObstacleKind.Block), // Quad (Obstacle), y -0.07..0.93
                new ChunkObstacle(1, 6.358f, 7.253f, ObstacleKind.Block), // Cube (UntaggedSolid), y 0.21..1.21
                new ChunkObstacle(0, 12.244f, 13.138f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.05..1.95
                new ChunkObstacle(1, 14.4f, 15.294f, ObstacleKind.Block) // Sphere (Obstacle), y 0.21..1.21
            }, 1);
        }

        private static ChunkMeta Ground4()
        {
            return new ChunkMeta("Ground4Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 4.292f, 5.187f, ObstacleKind.Block), // Cube (Obstacle), y -0.07..0.93
                new ChunkObstacle(1, 11.153f, 12.047f, ObstacleKind.Block), // Cube (Obstacle), y 0.21..1.21
                new ChunkObstacle(2, 15.911f, 16.806f, ObstacleKind.Block) // Cylinder (Obstacle), y 0.02..2.02
            }, 0);
        }

        private static ChunkMeta Ground5()
        {
            return new ChunkMeta("Ground5Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(1, 3.192f, 4.086f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(2, 7.199f, 8.094f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(0, 10.947f, 11.841f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(1, 13.952f, 14.847f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.21..1.79
                new ChunkObstacle(2, 16.662f, 17.557f, ObstacleKind.Block) // Cube (Obstacle), y 0.29..1.29
            }, 2);
        }

        private static ChunkMeta Ground6()
        {
            return new ChunkMeta("Ground6Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 3.809f, 4.704f, ObstacleKind.Block), // Sphere (Obstacle), y -0.07..0.93
                new ChunkObstacle(0, 4.391f, 5.285f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.05..1.95
                new ChunkObstacle(2, 11.081f, 11.976f, ObstacleKind.Block), // Cube (Obstacle), y -0.00..1.00
                new ChunkObstacle(1, 15.374f, 15.374f, ObstacleKind.Block) // Quad (Obstacle), y 0.21..1.21
            }, 1);
        }

        private static ChunkMeta Ground7()
        {
            return new ChunkMeta("Ground7Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 0.231f, 0.231f, ObstacleKind.Block), // Quad (Obstacle), y -0.07..0.93
                new ChunkObstacle(1, 6.358f, 7.253f, ObstacleKind.Block), // Cube (UntaggedSolid), y 0.21..1.21
                new ChunkObstacle(0, 12.244f, 13.138f, ObstacleKind.Block), // Cylinder (Obstacle), y -0.05..1.95
                new ChunkObstacle(1, 14.4f, 15.294f, ObstacleKind.Block) // Sphere (Obstacle), y 0.21..1.21
            }, 1);
        }

        private static ChunkMeta Ground8()
        {
            return new ChunkMeta("Ground8Prefab", ChunkLength, new ChunkObstacle[]
            {
                new ChunkObstacle(2, 4.292f, 5.187f, ObstacleKind.Block), // Cube (Obstacle), y -0.07..0.93
                new ChunkObstacle(1, 11.153f, 12.047f, ObstacleKind.Block), // Cube (Obstacle), y 0.21..1.21
                new ChunkObstacle(2, 15.911f, 16.806f, ObstacleKind.Block) // Cylinder (Obstacle), y 0.02..2.02
            }, 0);
        }
    }
}
