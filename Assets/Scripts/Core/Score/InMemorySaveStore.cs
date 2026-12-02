using System.Collections.Generic;

namespace Bendrunner.Core.Score
{
    /// <summary>Bellekte tutulan depo; testler icin (gercek veriye dokunmaz).</summary>
    public sealed class InMemorySaveStore : ISaveStore
    {
        private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();

        /// <summary>Save() kac kez cagrildi (test gozlemi).</summary>
        public int SaveCount { get; private set; }

        public int GetInt(string key, int defaultValue)
        {
            return _ints.TryGetValue(key, out int value) ? value : defaultValue;
        }

        public void SetInt(string key, int value)
        {
            _ints[key] = value;
        }

        public void Save()
        {
            SaveCount++;
        }
    }
}
