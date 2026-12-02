namespace Bendrunner.Sky
{
    /// <summary>
    /// Kucuk, tohumlu xorshift32. Ayni tohum her platformda ayni diziyi verir
    /// (atlas ve bulut cesitliligi deterministik olsun diye UnityEngine.Random kullanilmaz).
    /// </summary>
    public struct SkyRng
    {
        private uint _s;

        public SkyRng(int seed)
        {
            unchecked
            {
                _s = (uint)seed * 2654435761u + 0x9E3779B9u;
            }
            if (_s == 0u) _s = 0x6D2B79F5u;
            NextUInt();
            NextUInt();
        }

        public uint NextUInt()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return _s;
        }

        /// <summary>[0, 1)</summary>
        public float Next01()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * Next01();
        }

        /// <summary>[min, maxExclusive)</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextUInt() % (uint)(maxExclusive - min));
        }
    }
}
