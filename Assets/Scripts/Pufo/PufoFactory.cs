using UnityEngine;

namespace Bendrunner.Pufo
{
    public static class PufoFactory
    {
        /// <summary>"Pufo" nesnesini parent altinda kurar (yerel konum/donus sifir). Collider yok.</summary>
        public static PufoRig Create(Transform parent)
        {
            var go = new GameObject("Pufo");
            if (parent != null) go.transform.SetParent(parent, false);
            var rig = go.AddComponent<PufoRig>(); // oynatma modunda Awake kurar
            rig.Build();                          // duzenleyicide (Awake yok) acik kurulum; ikinci cagri etkisiz
            return rig;
        }
    }
}
