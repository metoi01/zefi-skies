using System;
using Bendrunner.Core.Chunks;

namespace Bendrunner.Core.Score
{
    /// <summary>
    /// Depodaki guclendiriciler ve coin cuzdani (Unity'siz cekirdek). Kayit ISaveStore uzerinden, "bendrunner.v1.*" anahtarlariyla.
    ///
    /// Varsayimlar:
    ///  - Her tur icin adet 0..MaxPerKind (99); kalici; her degisiklik hemen yazilir ve Save() edilir.
    ///  - Cuzdan bakiyesi = TotalCoins - SpentCoins. TotalCoins (SaveData.SubmitRun) omur boyu istatistiktir: ARTMAYA devam eder,
    ///    burada hic azalmaz ve hic yazilmaz. Harcama ayri anahtarda (SaveData.KeySpentCoins) toplanir. Balance asla negatif olmaz.
    ///  - TotalCoins her okumada depodan alinir (SaveData baska bir ornekte SubmitRun ile guncelleyebilir); adetler bellekte
    ///    onbelleklidir (tek sahip: RunSession.Inventory), ayni depodan yeni ornek kurulunca diskten okunur.
    ///  - Kosu SIRASINDA toplanan coin, kosu bitip kayda islenene (SaveData.SubmitRun) dek bakiyeye girmez.
    ///  - Secili tur bellekte tutulur (kayitli degil): en az bir adedi olan turlerden biridir; adedi bitince siradaki dolu
    ///    ture gecer; hic adet yoksa Selected null.
    /// Eski kayitlar (bu anahtarlar yok) sifir envanter ve sifir harcamayla okunur.
    /// </summary>
    public sealed class PowerUpInventory
    {
        /// <summary>Bir turden depoda tutulabilecek en cok adet.</summary>
        public const int MaxPerKind = 99;

        static readonly PowerUpKind[] Order =
        {
            PowerUpKind.Invincible, PowerUpKind.CoinsDoubled, PowerUpKind.HighJump, PowerUpKind.Magnet
        };

        readonly ISaveStore _store;
        readonly int[] _counts = new int[Order.Length];
        int _selectedIndex;

        public PowerUpInventory(ISaveStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            Reload();
        }

        /// <summary>Adet, secili tur ya da bakiye degisti (satin alma, tuketim, Cycle, Reload).</summary>
        public event Action Changed;

        /// <summary>Omur boyu toplanan coin (depodan; yalniz okunur).</summary>
        public int TotalCoins { get { return Math.Max(0, _store.GetInt(SaveData.KeyTotalCoins, 0)); } }

        /// <summary>Magazada harcanan toplam coin.</summary>
        public int SpentCoins { get { return Math.Max(0, _store.GetInt(SaveData.KeySpentCoins, 0)); } }

        /// <summary>Harcanabilir coin = TotalCoins - SpentCoins (en az 0).</summary>
        public int Balance
        {
            get { return (int)Math.Max(0L, (long)TotalCoins - SpentCoins); }
        }

        /// <summary>Turun depodaki adedi (0..MaxPerKind); gecersiz tur 0.</summary>
        public int Count(PowerUpKind kind)
        {
            int i = IndexOf(kind);
            return i < 0 ? 0 : _counts[i];
        }

        /// <summary>Turun fiyati (coin); ShopTuning.Price.</summary>
        public int Price(PowerUpKind kind)
        {
            return ShopTuning.Price(kind);
        }

        /// <summary>TryBuy basarili olur mu (yan etkisiz).</summary>
        public bool CanBuy(PowerUpKind kind)
        {
            int i = IndexOf(kind);
            return i >= 0 && _counts[i] < MaxPerKind && Balance >= ShopTuning.Price(kind);
        }

        /// <summary>
        /// 1 adet satin alir: bakiye yetmiyorsa ya da adet MaxPerKind'deyse false ve hicbir sey degismez. Basarida SpentCoins
        /// fiyat kadar artar (TotalCoins'e dokunulmaz), adet 1 artar, kaydedilir. Hic secili tur yoksa alinan tur secilir.
        /// </summary>
        public bool TryBuy(PowerUpKind kind)
        {
            if (!CanBuy(kind)) return false;
            int i = IndexOf(kind);
            long spent = (long)SpentCoins + ShopTuning.Price(kind);
            _counts[i]++;
            _store.SetInt(SaveData.KeySpentCoins, (int)Math.Min(spent, int.MaxValue));
            _store.SetInt(CountKey(i), _counts[i]);
            _store.Save();
            Normalize();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Secili tur: adedi &gt; 0 olan turlerden biri; hic yoksa null.</summary>
        public PowerUpKind? Selected
        {
            get { return _counts[_selectedIndex] > 0 ? Order[_selectedIndex] : (PowerUpKind?)null; }
        }

        /// <summary>
        /// Seciliyi, adedi olan bir sonraki ture gecirir (donerek). Degisim oldu mu: true. Tek dolu tur ya da hic yoksa false.
        /// </summary>
        public bool CycleSelected()
        {
            for (int step = 1; step < Order.Length; step++)
            {
                int j = (_selectedIndex + step) % Order.Length;
                if (_counts[j] <= 0) continue;
                _selectedIndex = j;
                Changed?.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Seciliyi dogrudan verilen ture koyar (magaza karti). Yalniz adedi &gt; 0 olan tur secilir: aksi halde false ve
        /// hicbir sey degismez. Tur zaten seciliyse true doner, olay yok; secim degisince Changed bir kez.
        /// </summary>
        public bool Select(PowerUpKind kind)
        {
            int i = IndexOf(kind);
            if (i < 0 || _counts[i] <= 0) return false;
            if (i == _selectedIndex) return true;
            _selectedIndex = i;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Secili turden 1 adet dusurur, kaydeder, tuketilen turu doner; secili yoksa null ve hicbir sey degismez.
        /// Etkinlestirme kurallari (kosu suruyor mu, tur zaten aktif mi) cagiranin isidir (PowerUpsManager.UseSelected).
        /// </summary>
        public PowerUpKind? TryConsume()
        {
            PowerUpKind? selected = Selected;
            if (!selected.HasValue) return null;
            int i = _selectedIndex;
            _counts[i]--;
            _store.SetInt(CountKey(i), _counts[i]);
            _store.Save();
            Normalize();
            Changed?.Invoke();
            return selected;
        }

        /// <summary>Adetleri depodan yeniden okur (bozuk/negatif deger 0, tavandan fazlasi MaxPerKind'e cekilir).</summary>
        public void Reload()
        {
            for (int i = 0; i < Order.Length; i++)
                _counts[i] = Math.Max(0, Math.Min(MaxPerKind, _store.GetInt(CountKey(i), 0)));
            Normalize();
            Changed?.Invoke();
        }

        // Secili turun adedi bittiyse siradaki dolu ture gecer (hicbiri yoksa konum kalir, Selected null).
        void Normalize()
        {
            if (_counts[_selectedIndex] > 0) return;
            for (int step = 1; step < Order.Length; step++)
            {
                int j = (_selectedIndex + step) % Order.Length;
                if (_counts[j] > 0) { _selectedIndex = j; return; }
            }
        }

        static int IndexOf(PowerUpKind kind)
        {
            for (int i = 0; i < Order.Length; i++)
                if (Order[i] == kind) return i;
            return -1;
        }

        static string CountKey(int index)
        {
            return SaveData.KeyPowerUpCountPrefix + (int)Order[index];
        }
    }
}
