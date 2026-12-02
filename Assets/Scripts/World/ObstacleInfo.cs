using Bendrunner.Core.Chunks;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Yerlestirilmis engelin kimligi. Id kosu boyunca benzersiz; ZStart/ZEnd dunya z'si.
    /// ToLane (MovingBlock'un kayacagi serit), FinalKind (SwingBar kilidi), Flags ChunkObstacle ile ayni.
    /// Biome: derinin biyomu (havuz anahtari).
    /// </summary>
    public sealed class ObstacleInfo : MonoBehaviour
    {
        public int Id;
        public int Lane;
        public ObstacleKind Kind;
        public float ZStart;
        public float ZEnd;
        public int ToLane;
        public ObstacleKind FinalKind;
        public byte Flags;
        public int Biome;
    }
}
