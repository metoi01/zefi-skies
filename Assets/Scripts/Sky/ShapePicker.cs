namespace Bendrunner.Sky
{
    /// <summary>
    /// Bir bulut katmaninin sekil secici. Kural (sanat yonu 5.1): son 2 sekil yeniden secilmez;
    /// dolayisiyla ayni sekil art arda gelmez. Havuz 3'ten kucukse yalniz mumkun olan kadar dislar.
    /// </summary>
    public sealed class ShapePicker
    {
        private readonly int[] _pool;
        private readonly int[] _candidates;
        private SkyRng _rng;
        private int _last1 = -1;
        private int _last2 = -1;

        public ShapePicker(int[] pool, int seed)
        {
            if (pool == null || pool.Length == 0)
                throw new System.ArgumentException("Sekil havuzu bos olamaz.", nameof(pool));
            _pool = (int[])pool.Clone();
            _candidates = new int[pool.Length];
            _rng = new SkyRng(seed);
        }

        public int Next()
        {
            int n = 0;
            for (int i = 0; i < _pool.Length; i++)
            {
                int s = _pool[i];
                if (s == _last1 || s == _last2) continue;
                _candidates[n++] = s;
            }

            int pick;
            if (n > 0)
            {
                pick = _candidates[_rng.Range(0, n)];
            }
            else
            {
                // Havuz cok kucuk: en azindan art arda tekrari engelle.
                int m = 0;
                for (int i = 0; i < _pool.Length; i++)
                {
                    if (_pool[i] == _last1) continue;
                    _candidates[m++] = _pool[i];
                }
                pick = m > 0 ? _candidates[_rng.Range(0, m)] : _pool[0];
            }

            _last2 = _last1;
            _last1 = pick;
            return pick;
        }
    }
}
