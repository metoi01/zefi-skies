using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Kameranin yakin kirpma duzlemine giren (gecilmis) engel, coin ve guclendiricilerin GORUNTUSUNU gizler.
    /// Neden: bunlar PixelToon'un iki pasli kontur malzemesiyle (WorldMaterials.Outlined) cizilir: on yuz
    /// Cull Back + ters kabuk kontur Cull Front. Yakin duzlem nesneyi kesince on yuzler kirpilir; engelde kabugun
    /// ici Ink renginde dev bir dikdortgen, coin'de dev sari yarim disk olarak kalir (Fever ekran goruntusunde gorulen).
    /// Duzleme degen nesne oyuncunun ~3 m gerisindedir; yalniz Renderer kapanir (collider/oyun ayni).
    /// Vagonlar haric: tek pasli kontursuz malzemeleri kesilince kabuk birakmaz ve oyuncu ustlerinde kosarken gorunur kalmalidir.
    ///
    /// Coin/guclendirici Renderer'larini toplama mantigi da yonetir (PickupVisibility): burada AYRI bir
    /// "cullHidden" kaydi tutulur ve gorunurluk = !Collected &amp;&amp; !cullHidden. Kirpmadan cikan nesne yalniz
    /// toplanmamissa acilir; toplanmis (gizli) coin yanlislikla acilmaz. Havuzdan yeniden kullanim
    /// (ResetPickup) Renderer'i kendisi acar; nesne hala duzlemdeyse bir sonraki adim yeniden gizler.
    /// LateUpdate: CameraFollow (0) ve CameraJuice (50) kamerayi yerlestirdikten sonra, cizimden once.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class NearClipCuller : MonoBehaviour
    {
        public WorldStreamer World;
        public Camera Viewer;

        /// <summary>Yakin duzlemden bu kadar once (m) gizle: kabugun genisligi + kare arasi ilerleme payi.</summary>
        public float Margin = 0.25f;

        /// <summary>Su an kirpma yuzunden gizli tutulan nesne sayisi (test/izleme).</summary>
        public int HiddenCount { get { return _cullHidden.Count; } }

        private readonly HashSet<GameObject> _cullHidden = new HashSet<GameObject>();
        private readonly Dictionary<GameObject, Renderer[]> _renderers = new Dictionary<GameObject, Renderer[]>();
        private readonly List<GameObject> _scratch = new List<GameObject>();
        private static readonly Vector3[] Corners = new Vector3[8];

        private Vector3 _camPos, _fwd;
        private float _limit;

        /// <summary>Bu nesne kirpma yuzunden mi gizli (toplanmadan bagimsiz kayit).</summary>
        public bool IsCullHidden(GameObject go) { return _cullHidden.Contains(go); }

        private void LateUpdate()
        {
            Cull();
        }

        /// <summary>Bir adim (LateUpdate cagirir; testler elle de cagirabilir).</summary>
        public void Cull()
        {
            if (World == null || Viewer == null) return;
            Transform ct = Viewer.transform;
            _camPos = ct.position;
            _fwd = ct.forward;
            _limit = Viewer.nearClipPlane + Margin;

            IReadOnlyList<WorldStreamer.ActiveChunk> chunks = World.ActiveChunks;
            for (int c = 0; c < chunks.Count; c++)
            {
                Process(chunks[c].Obstacles);
                Process(chunks[c].Coins);
                Process(chunks[c].PowerUps);
            }

            // Dunyadan cikmis (havuza donmus ya da yok edilmis) kayitlar: gorunurluk sahibine (pickup) birakilir.
            if (_cullHidden.Count == 0) return;
            _scratch.Clear();
            foreach (GameObject go in _cullHidden)
                if (go == null || !go.activeInHierarchy) _scratch.Add(go);
            for (int i = 0; i < _scratch.Count; i++)
            {
                _cullHidden.Remove(_scratch[i]);
                if (_scratch[i] != null) Restore(_scratch[i]);
            }
        }

        private void Process(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                GameObject go = list[i];
                if (go == null || !go.activeInHierarchy) continue;
                Renderer[] rs = RenderersOf(go);
                if (rs.Length == 0) continue;

                bool sliced = false;
                for (int k = 0; k < rs.Length && !sliced; k++)
                    sliced = MinDepth(rs[k].bounds, _camPos, _fwd) < _limit;

                if (sliced)
                {
                    _cullHidden.Add(go);
                    for (int k = 0; k < rs.Length; k++) if (rs[k].enabled) rs[k].enabled = false;
                }
                else if (_cullHidden.Remove(go))
                {
                    Restore(go);
                }
            }
        }

        // Gorunurluk = !Collected && !cullHidden (cullHidden burada yeni kalkti).
        private void Restore(GameObject go)
        {
            bool visible = !IsCollected(go);
            Renderer[] rs = RenderersOf(go);
            for (int k = 0; k < rs.Length; k++) rs[k].enabled = visible;
        }

        private static bool IsCollected(GameObject go)
        {
            CoinPickup coin = go.GetComponent<CoinPickup>();
            if (coin != null) return coin.Collected;
            PowerUpPickup power = go.GetComponent<PowerUpPickup>();
            if (power != null) return power.Collected;
            return false;
        }

        private Renderer[] RenderersOf(GameObject go)
        {
            Renderer[] rs;
            if (!_renderers.TryGetValue(go, out rs))
            {
                rs = IsWagon(go) ? NoRenderers : go.GetComponentsInChildren<Renderer>(true);
                _renderers[go] = rs;
            }
            return rs;
        }

        private static readonly Renderer[] NoRenderers = new Renderer[0];

        // Vagon kirpilmaz: tek pasli kontursuz malzeme (WagonFactory.Material), kesilince Ink kabugu birakmaz. Ustelik uzundur:
        // kamera rampa basini gecince sinir kutusunun en yakin kosesi yakin duzlemin gerisine duser ve oyuncu guvertedeyken
        // butun vagon gizlenirdi. Havuz nesnesinin turu degismez (ObstacleInfo.Kind), bu yuzden karar onbellege alinir.
        private static bool IsWagon(GameObject go)
        {
            ObstacleInfo info = go.GetComponent<ObstacleInfo>();
            return info != null && info.Kind == ObstacleKind.Wagon;
        }

        /// <summary>Kutunun kameraya en yakin kosesinin bakis yonundeki derinligi (m).</summary>
        public static float MinDepth(Bounds b, Vector3 camPos, Vector3 forward)
        {
            Vector3 mn = b.min, mx = b.max;
            Corners[0] = new Vector3(mn.x, mn.y, mn.z);
            Corners[1] = new Vector3(mx.x, mn.y, mn.z);
            Corners[2] = new Vector3(mn.x, mx.y, mn.z);
            Corners[3] = new Vector3(mx.x, mx.y, mn.z);
            Corners[4] = new Vector3(mn.x, mn.y, mx.z);
            Corners[5] = new Vector3(mx.x, mn.y, mx.z);
            Corners[6] = new Vector3(mn.x, mx.y, mx.z);
            Corners[7] = new Vector3(mx.x, mx.y, mx.z);
            float min = float.MaxValue;
            for (int i = 0; i < 8; i++) min = Mathf.Min(min, Vector3.Dot(Corners[i] - camPos, forward));
            return min;
        }
    }
}
