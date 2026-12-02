using UnityEngine;

namespace Bendrunner.World
{
    internal static class PickupVisibility
    {
        /// <summary>Nesnenin (ve cocuklarinin) tum Renderer ve Collider'larini acar/kapatir.</summary>
        public static void Set(GameObject root, bool visible)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = visible;
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = visible;
        }
    }
}
