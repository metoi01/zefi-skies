using System;
using UnityEngine;

namespace Bendrunner.Chaser
{
    /// <summary>
    /// Haksizlik guvencesi kancasi: sersemlemede [zFrom, zTo] icindeki engeller seker kirintisina donusup
    /// havuza doner. Uygulayan: engel havuzunun sahibi (WorldStreamer; Drop'lar icin SkyDropDirector). Cagiran: ChaserDirector
    /// (GameWiring baglar). Kural: kutusu [zFrom, zTo] ile kesisen (zMax &gt;= zFrom ve zMin &lt;= zTo) etkin engel
    /// (Block/Low/High/MovingBlock/SwingBar/Tunnel/Drop) havuza doner; her biri icin onCleared(merkez) bir kez cagrilir
    /// (kirinti efekti oradan cikar). Pad, rampa, Gap ve coin dokunulmaz.
    /// </summary>
    public interface IChunkClearer
    {
        void ClearObstaclesInRange(float zFrom, float zTo, Action<Vector3> onCleared);
    }
}
