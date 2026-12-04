using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// SwingBar-Low yayinin coin izi: ip hatti (merkez +- SwingCoinClearMeters) bos kalir, ama yay seridine ancak ip
    /// hattinin yakininda yerlesen (havada serit degisimi) kisa parcada iz ipten once de baslar.
    /// </summary>
    public class SwingCoinTests
    {
        private const float Speed = 10f;

        // Ogretici bicimi: 19 m parca, sol seridde SwingBar-Low (z 11,5..12,2), oyuncu orta seritten gelir.
        private static List<CoinSpot> BuildTutorialSwing(out float center)
        {
            ChunkObstacle swing = new ChunkObstacle(0, 11.5f, 12.2f, ObstacleKind.SwingBar, 0, ObstacleKind.Low, 30f, 0);
            ChunkMeta chunk = new ChunkMeta("swing-low-tutorial", 19f, new[] { swing }, 0);
            center = 0.5f * (swing.ZStart + swing.ZEnd);
            return CoinPath.Build(chunk, 1, Speed, 777, 4);
        }

        [Test]
        public void SwingLow_AirLaneChange_KeepsCoinJustBeforeRopeClearZone()
        {
            float c;
            List<CoinSpot> coins = BuildTutorialSwing(out c);
            int swingLane = 0, edge = 0, total = 0;
            foreach (CoinSpot s in coins)
            {
                if (s.Lane != swingLane) continue;
                total++;
                Assert.GreaterOrEqual(System.Math.Abs(s.Z - c), CoinPath.SwingCoinClearMeters - 1e-3f, "ip hatti bos kalir (z " + s.Z + ")");
                float before = c - s.Z;
                if (before >= CoinPath.SwingCoinClearMeters - 1e-3f && before <= CoinPath.SwingCoinClearMeters + 0.2f) edge++;
            }
            Assert.AreEqual(1, edge, "bos bolgenin hemen onunde yay seridinde bir coin");
            Assert.GreaterOrEqual(total, 4, "yay seridinde ip oncesi coin + ip sonrasi 3 coin");
        }
    }
}
