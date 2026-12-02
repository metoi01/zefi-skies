using System.Collections.Generic;

namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Near-miss karari. Her obstacleId en cok 1 kez sayilir; yalniz engel gectikten
    /// sonra, 0 &lt; lateralGap &lt;= esik iken. gap &lt;= 0 carpismadir, sayilmaz.
    /// Reddedilen cagri (cok uzak, carpisma, henuz gecilmedi) id'yi tuketmez.
    /// </summary>
    public sealed class NearMissTracker
    {
        private readonly HashSet<int> _counted = new HashSet<int>();

        /// <returns>true: bu cagrida near-miss sayildi.</returns>
        public bool Evaluate(int obstacleId, float lateralGap, bool playerPassedObstacle)
        {
            if (!playerPassedObstacle) return false;
            // NaN karsilastirmasi false verir; NaN gap hic sayilmaz.
            if (!(lateralGap > 0f && lateralGap <= ScoreTuning.NearMissThreshold)) return false;
            return _counted.Add(obstacleId);
        }

        public void Reset()
        {
            _counted.Clear();
        }
    }
}
