using System.Collections.Generic;
using Bendrunner.Vfx;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Magnet
{
    /// <summary>
    /// Miknatis guclendiricisi: acikken Pufo govde merkezinin Radius (7 m) icindeki toplanmamis coin'leri yakalar ve
    /// Pufo'ya ceker. Toplama yine CARPISMAYLA (coin oyuncunun tetikleyicisine girince CollisionDetection) olur.
    ///
    /// Model (his: "miknatisli, cevik"): her coin oyuncuyla birlikte hareket eden bir cerceve icinde birim kutleli
    /// yay-sonumleyiciye baglanir: u' = -k r - c u, |u| &lt;= MaxPullSpeed, r' = u. f 2,2 Hz (k = (2 pi f)^2 ~ 191):
    /// ~0,4 sn'de varir, okunur ama ani degil; zeta 0,9 (c = 2 zeta omega ~ 24,9): asmasiz, hedefte titremez.
    /// Yakalanan coin'in ilk goreli hizi = -oyuncu hizi (dunyada duruyordu: konum/hiz sicramasi yok).
    /// Sure bitince yeni coin yakalanmaz; havadakiler varisini tamamlar. ReducedMotion oynanisi DEGISTIRMEZ
    /// (cekim surer); yalniz iz (VfxDirector.MagnetTrail) cikmaz.
    /// </summary>
    public sealed class CoinMagnet : MonoBehaviour
    {
        public const float Frequency = 2.2f;
        public const float Zeta = 0.9f;
        public const float MaxPullSpeed = 30f;
        public const float CenterY = 1f;
        /// <summary>Iz noktalari arasi yol (m).</summary>
        public const float TrailStride = 0.7f;

        public static float Stiffness { get { float w = 2f * Mathf.PI * Frequency; return w * w; } }
        public static float Damping { get { return 2f * Zeta * 2f * Mathf.PI * Frequency; } }

        public WorldStreamer World;
        public Transform Player;
        public PowerUpsManager Manager;
        public VfxDirector Vfx;
        public float Radius = PowerUpConfig.MagnetRadius;

        /// <summary>Test: Manager olmadan acik/kapali zorlamak icin (null = Manager'a bak).</summary>
        public bool? ForceActive;

        private sealed class Pull
        {
            public GameObject Coin;
            public CoinPickup Pickup;
            public Vector3 Offset;
            public Vector3 Velocity;
            public StridePhase Trail;
        }

        private readonly List<Pull> _pulls = new List<Pull>();
        private readonly HashSet<GameObject> _pulled = new HashSet<GameObject>();
        private Vector3 _lastCenter;
        private bool _hasLast;

        public bool Active
        {
            get
            {
                if (ForceActive.HasValue) return ForceActive.Value;
                return Manager != null && Manager.IsMagnetActive();
            }
        }

        /// <summary>Su an cekilen coin sayisi.</summary>
        public int PullingCount { get { return _pulls.Count; } }

        /// <summary>Bu kosuda yakalanan toplam coin (test/izleme).</summary>
        public int CapturedTotal { get; private set; }

        public bool IsPulling(GameObject coin) { return _pulled.Contains(coin); }

        private void OnEnable()
        {
            GameLogic.OnGameReset += Clear;
        }

        private void OnDisable()
        {
            GameLogic.OnGameReset -= Clear;
        }

        public void Clear()
        {
            _pulls.Clear();
            _pulled.Clear();
            _hasLast = false;
            CapturedTotal = 0;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (Player == null || !(dt > 0f)) return;
            Vector3 center = Player.position + Vector3.up * CenterY;
            Vector3 playerVel = _hasLast ? (center - _lastCenter) / dt : Vector3.zero;
            if (playerVel.sqrMagnitude > 60f * 60f) playerVel = Vector3.zero; // yeniden konumlanma sicramasi
            _lastCenter = center;
            _hasLast = true;

            if (Active && World != null) Capture(center, playerVel);

            float k = Stiffness, c = Damping;
            for (int i = _pulls.Count - 1; i >= 0; i--)
            {
                Pull p = _pulls[i];
                if (p.Coin == null || !p.Coin.activeInHierarchy || p.Pickup == null || p.Pickup.Collected)
                {
                    _pulled.Remove(p.Coin);
                    _pulls.RemoveAt(i);
                    continue;
                }
                p.Velocity += (-k * p.Offset - c * p.Velocity) * dt;   // yari ortuk Euler
                if (p.Velocity.sqrMagnitude > MaxPullSpeed * MaxPullSpeed) p.Velocity = p.Velocity.normalized * MaxPullSpeed;
                Vector3 step = p.Velocity * dt;
                p.Offset += step;
                p.Coin.transform.position = center + p.Offset;
                if (Vfx != null && p.Trail.Advance(step.magnitude, TrailStride) > 0) Vfx.MagnetTrail(p.Coin.transform.position);
            }
        }

        private void Capture(Vector3 center, Vector3 playerVel)
        {
            float r2 = Radius * Radius;
            IReadOnlyList<WorldStreamer.ActiveChunk> chunks = World.ActiveChunks;
            for (int ci = 0; ci < chunks.Count; ci++)
            {
                List<GameObject> coins = chunks[ci].Coins;
                for (int i = 0; i < coins.Count; i++)
                {
                    GameObject coin = coins[i];
                    if (coin == null || _pulled.Contains(coin)) continue;
                    Vector3 offset = coin.transform.position - center;
                    if (offset.sqrMagnitude > r2) continue;
                    CoinPickup pickup = coin.GetComponent<CoinPickup>();
                    if (pickup == null || pickup.Collected) continue;
                    _pulled.Add(coin);
                    _pulls.Add(new Pull { Coin = coin, Pickup = pickup, Offset = offset, Velocity = -playerVel });
                    CapturedTotal++;
                }
            }
        }
    }
}
