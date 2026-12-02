namespace Bendrunner.Vfx
{
    /// <summary>
    /// Saf yuva havuzu: sabit kapasite, kirala/geri ver, aktif yuvalarin yogun listesi (O(1) ekle/cikar).
    /// Unity'ye bagli degil; QuadPool bunun ustune kurulur. Cift geri verme yok sayilir (false doner).
    /// </summary>
    public sealed class SlotPool
    {
        private readonly int[] _free;
        private readonly int[] _active;
        private readonly int[] _pos; // yuva -> _active indeksi, -1 = bosta
        private int _freeCount;
        private int _activeCount;

        public SlotPool(int capacity)
        {
            if (capacity < 1) throw new System.ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
            _free = new int[capacity];
            _active = new int[capacity];
            _pos = new int[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _free[i] = capacity - 1 - i; // 0 once verilir
                _pos[i] = -1;
            }
            _freeCount = capacity;
        }

        public int Capacity { get; }
        public int ActiveCount => _activeCount;
        public int FreeCount => _freeCount;
        public int PeakActive { get; private set; }

        public int ActiveAt(int index) { return _active[index]; }

        public bool IsActive(int id) { return id >= 0 && id < Capacity && _pos[id] >= 0; }

        /// <summary>Bos yuva varsa kiralar; havuz doluysa false (cagiran efekti atlar, yeni nesne YOK).</summary>
        public bool TryRent(out int id)
        {
            if (_freeCount == 0) { id = -1; return false; }
            id = _free[--_freeCount];
            _pos[id] = _activeCount;
            _active[_activeCount++] = id;
            if (_activeCount > PeakActive) PeakActive = _activeCount;
            return true;
        }

        /// <summary>Yuvayi geri verir; zaten bostaysa ya da gecersizse false.</summary>
        public bool Return(int id)
        {
            if (!IsActive(id)) return false;
            int idx = _pos[id];
            int last = _active[--_activeCount];
            _active[idx] = last;
            _pos[last] = idx;
            _pos[id] = -1;
            _free[_freeCount++] = id;
            return true;
        }

        public void ReturnAll()
        {
            while (_activeCount > 0) Return(_active[_activeCount - 1]);
        }
    }
}
