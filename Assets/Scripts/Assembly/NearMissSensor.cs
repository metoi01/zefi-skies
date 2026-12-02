using System.Collections.Generic;
using Bendrunner.Audio;
using Bendrunner.UI;
using Bendrunner.Vfx;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Near-miss algilayici. Oyuncunun z'si bir engelin [ZStart, ZEnd] araligiyla (oyuncu yaricapi payiyla)
    /// cakisirken en kucuk YANAL boslugu izler: bosluk = |oyuncu.x - engel.x| - (engel yari genisligi + oyuncu
    /// yaricapi). Oyuncu engeli tamamen gecince (z > ZEnd + yaricap) ve bu kosuda carpisma yoksa
    /// UiRoot.ReportNearMiss(id, enKucukBosluk, true) cagrilir; esik ve "engel basina bir kez" karari
    /// RunSession/NearMissTracker'dadir. Sayilirsa AudioDirector.PlayNearMiss.
    /// </summary>
    public sealed class NearMissSensor : MonoBehaviour
    {
        public WorldStreamer World;
        public Transform Player;
        public AudioDirector Audio;

        /// <summary>Sayilan near-miss'te engel kenarinda "vuus" cizgisi (GameWiring calisma aninda atar).</summary>
        public VfxDirector Vfx;

        public float PlayerRadius = PlayerTuning.Radius;
        public float ObstacleHalfWidth = WorldLayout.ObstacleWidth * 0.5f;

        /// <summary>Bu sahnede sayilan near-miss toplami (test/izleme).</summary>
        public int CountedTotal { get; private set; }

        /// <summary>Gecilip raporlanan engel sayisi (sayilsin ya da sayilmasin).</summary>
        public int ReportedTotal { get; private set; }

        private readonly Dictionary<int, float> _minGap = new Dictionary<int, float>();
        private readonly HashSet<int> _done = new HashSet<int>();
        private bool _hit;

        private void OnEnable()
        {
            PlayerEvents.Hit += HandleHit;
            GameLogic.OnGameReset += HandleReset;
            GameLogic.OnGameStarted += HandleReset;
        }

        private void OnDisable()
        {
            PlayerEvents.Hit -= HandleHit;
            GameLogic.OnGameReset -= HandleReset;
            GameLogic.OnGameStarted -= HandleReset;
        }

        private void HandleHit() { _hit = true; }

        private void HandleReset()
        {
            _hit = false;
            _minGap.Clear();
            _done.Clear();
        }

        // LateUpdate: oyuncu ve dunya bu karede ilerledikten sonra.
        private void LateUpdate()
        {
            if (GameLogic._gameState != GameLogic.GameState.Playing) return;
            Sense();
        }

        /// <summary>Bir olcum adimi (LateUpdate cagirir).</summary>
        public void Sense()
        {
            if (World == null || Player == null) return;
            Vector3 p = Player.position;
            float r = PlayerRadius;

            IReadOnlyList<WorldStreamer.ActiveChunk> chunks = World.ActiveChunks;
            for (int c = 0; c < chunks.Count; c++)
            {
                List<GameObject> obstacles = chunks[c].Obstacles;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    GameObject go = obstacles[i];
                    if (go == null) continue;
                    ObstacleInfo info = go.GetComponent<ObstacleInfo>();
                    if (info == null || _done.Contains(info.Id)) continue;
                    if (p.z + r < info.ZStart) continue; // henuz ulasilmadi

                    float gap = Mathf.Abs(p.x - go.transform.position.x) - (ObstacleHalfWidth + r);
                    if (p.z - r <= info.ZEnd)
                    {
                        float prev;
                        _minGap[info.Id] = _minGap.TryGetValue(info.Id, out prev) ? Mathf.Min(prev, gap) : gap;
                        continue;
                    }

                    // Gecildi.
                    _done.Add(info.Id);
                    float min;
                    if (_minGap.TryGetValue(info.Id, out min))
                    {
                        _minGap.Remove(info.Id);
                        Report(info.Id, min, go.transform.position);
                    }
                }
            }
        }

        private void Report(int id, float gap, Vector3 obstaclePos)
        {
            if (_hit) return;
            UiRoot ui = UiRoot.Instance;
            if (ui == null) return;
            ReportedTotal++;
            if (ui.ReportNearMiss(id, gap, true))
            {
                CountedTotal++;
                if (Audio != null) Audio.PlayNearMiss();
                if (Vfx != null) Vfx.NotifyNearMiss(EdgePoint(obstaclePos));
            }
        }

        /// <summary>Engelin oyuncuya bakan yan kenari, gogus hizasinda, oyuncunun z'sinde.</summary>
        public Vector3 EdgePoint(Vector3 obstaclePos)
        {
            Vector3 p = Player != null ? Player.position : obstaclePos;
            float side = p.x >= obstaclePos.x ? 1f : -1f;
            return new Vector3(obstaclePos.x + side * ObstacleHalfWidth, 1f, p.z);
        }
    }
}
