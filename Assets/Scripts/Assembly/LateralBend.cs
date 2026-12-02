using Bendrunner.Render;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Wiring
{
    /// <summary>
    /// Yolun yana kivrim hedefini CurvePlan'dan yazar (yol-renkli): biyom ritmi (yavas S), onumuzdeki adalarin yan dengesi
    /// (yol adalarin dizildigi yone kivrilir) ve kapilarda duz yol. Eskiden her 1,5 parcada tohumlu rastgele hedef seciyordu
    /// (amacsiz sallanma). Hedefe gecis BendController'in yana kivrim yayiyla (burada zamanlama yok). ReducedMotion: hedef 0.
    /// Yalniz gorsel: oyuncu serit x'i ve fizik bu degeri okumaz.
    /// </summary>
    public sealed class LateralBend : MonoBehaviour
    {
        public BendController Bend;
        public Transform Player;
        public WorldStreamer World; // bos ise ilk karede sahnede aranir (bir kez)
        public bool ReducedMotion;

        public float Target { get; private set; }

        /// <summary>Viraj yonu degisim sayisi (hedefin isareti +-TurnHysteresis disinda degistikce).</summary>
        public int Turns { get; private set; }

        /// <summary>Son ada dengesi (-1 sol .. +1 sag).</summary>
        public float IslandBalance { get; private set; }

        private const float TurnHysteresis = 0.15f;
        private int _lastSign;
        private bool _searched;

        private void OnEnable() { GameLogic.OnGameReset += HandleReset; }
        private void OnDisable() { GameLogic.OnGameReset -= HandleReset; }

        private void HandleReset()
        {
            _lastSign = 0;
            Target = 0f;
        }

        private void Update()
        {
            if (Bend == null || Player == null) return;
            if (World == null && !_searched)
            {
                _searched = true;
                World = FindFirstObjectByType<WorldStreamer>();
            }
            if (ReducedMotion)
            {
                Target = 0f;
                Bend.SetLateralTarget(0f);
                return;
            }
            float pz = Player.position.z;
            float d = World != null ? World.DistanceAt(pz) : pz;
            IslandBalance = World != null ? Balance(World, pz) : 0f;
            Target = CurvePlan.Target(d, IslandBalance);
            int sign = Target > TurnHysteresis ? 1 : (Target < -TurnHysteresis ? -1 : 0);
            if (sign != 0 && sign != _lastSign)
            {
                Turns++;
                _lastSign = sign;
            }
            Bend.SetLateralTarget(Target);
        }

        // Onumuzdeki [pz + Near, pz + Far] adalarinin yan dengesi; olcek agirlikli. Tahsissiz (indeksli dongu).
        private static float Balance(WorldStreamer world, float pz)
        {
            float signed = 0f, weight = 0f;
            var chunks = world.ActiveChunks;
            for (int c = 0; c < chunks.Count; c++)
            {
                var islands = chunks[c].Islands;
                for (int i = 0; i < islands.Count; i++)
                {
                    GameObject go = islands[i];
                    if (go == null || !go.activeInHierarchy) continue;
                    Transform t = go.transform;
                    Vector3 p = t.position;
                    float ahead = p.z - pz;
                    if (ahead < CurvePlan.IslandWindowNear || ahead > CurvePlan.IslandWindowFar) continue;
                    float s = t.localScale.x;
                    signed += p.x >= 0f ? s : -s;
                    weight += s;
                }
            }
            return CurvePlan.IslandBalance(signed, weight);
        }
    }
}
