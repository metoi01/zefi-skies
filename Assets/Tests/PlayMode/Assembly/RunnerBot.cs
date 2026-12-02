using System.Collections.Generic;
using Bendrunner.Core.Chunks;
using Bendrunner.Core.Input;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Tests.Assembly
{
    /// <summary>
    /// Basit oynayan bot: oyuncunun seridindeki en yakin engele bakar; Block -> bos komsu seride gec,
    /// Low -> zipla, High -> egil. Komutlar InputManager.Inject ile (gercek girdi yolu). Her engel icin bir kez.
    /// </summary>
    public sealed class RunnerBot
    {
        private readonly WorldStreamer _world;
        private readonly PlayerController _player;
        private readonly HashSet<int> _handled = new HashSet<int>();
        private int _lane = 1;

        public int Commands { get; private set; }

        public RunnerBot(WorldStreamer world, PlayerController player)
        {
            _world = world;
            _player = player;
        }

        public void Reset()
        {
            _handled.Clear();
            _lane = 1;
        }

        public void Step()
        {
            if (GameLogic._gameState != GameLogic.GameState.Playing) return;
            Vector3 p = _player.player.transform.position;
            float speed = Mathf.Max(1f, _player.forwardSpeed);

            ObstacleInfo next = null;
            foreach (ObstacleInfo o in AssemblyTestUtil.Obstacles(_world))
            {
                if (o.Lane != _lane || o.ZEnd < p.z - 0.5f || _handled.Contains(o.Id)) continue;
                if (next == null || o.ZStart < next.ZStart) next = o;
            }
            if (next == null) return;

            float dist = next.ZStart - p.z;
            switch (next.Kind)
            {
                case ObstacleKind.Block:
                    if (dist > speed * 0.6f + 2f) return;
                    int target = PickFreeLane(p.z, next.ZEnd + 2f);
                    if (target == _lane) return;
                    Issue(target < _lane ? InputCommand.LaneLeft : InputCommand.LaneRight);
                    _lane += target < _lane ? -1 : 1;
                    if (_lane == target) _handled.Add(next.Id);
                    break;
                case ObstacleKind.Low:
                    if (dist > speed * 0.22f + 0.6f) return;
                    Issue(InputCommand.Jump);
                    _handled.Add(next.Id);
                    break;
                case ObstacleKind.High:
                    if (dist > speed * 0.12f + 0.6f) return;
                    Issue(InputCommand.Slide);
                    _handled.Add(next.Id);
                    break;
            }
        }

        private int PickFreeLane(float fromZ, float toZ)
        {
            int best = _lane;
            for (int d = 1; d <= 2; d++)
            {
                foreach (int cand in new[] { _lane - d, _lane + d })
                {
                    if (cand < 0 || cand > 2) continue;
                    if (LaneBlocked(cand, fromZ, toZ)) continue;
                    return cand;
                }
            }
            return best;
        }

        private bool LaneBlocked(int lane, float fromZ, float toZ)
        {
            foreach (ObstacleInfo o in AssemblyTestUtil.Obstacles(_world))
                if (o.Lane == lane && o.Kind == ObstacleKind.Block && o.ZEnd >= fromZ && o.ZStart <= toZ) return true;
            return false;
        }

        private void Issue(InputCommand c)
        {
            Commands++;
            InputManager.Inject(c);
        }
    }
}
