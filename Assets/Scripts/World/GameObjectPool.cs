using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>Basit nesne havuzu: Get etkinlestirir, Return pasiflestirip eve (home) asar.</summary>
    public sealed class GameObjectPool
    {
        private readonly Func<GameObject> _create;
        private readonly Transform _home;
        private readonly Stack<GameObject> _free = new Stack<GameObject>();

        public int CreatedCount { get; private set; }
        public int FreeCount { get { return _free.Count; } }

        public GameObjectPool(Func<GameObject> create, Transform home)
        {
            if (create == null) throw new ArgumentNullException("create");
            _create = create;
            _home = home;
        }

        public GameObject Get(Transform parent)
        {
            GameObject go;
            if (_free.Count > 0)
            {
                go = _free.Pop();
            }
            else
            {
                go = _create();
                CreatedCount++;
            }
            go.transform.SetParent(parent, false);
            go.SetActive(true);
            return go;
        }

        public void Return(GameObject go)
        {
            go.SetActive(false);
            go.transform.SetParent(_home, false);
            _free.Push(go);
        }
    }
}
