using System.Collections.Generic;
using Bendrunner.World;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// Gercek sahnede bulut yerlesiminin dislama kutulari: yol koridoru (yol, engel, coin, korkuluk), uzak adalar
    /// (WorldStreamer akisi) ve yol kenari dekor yuvalari (BiomeDecorRing). Hepsi dunya konumunda, yalniz okunur;
    /// CloudSim ~4 Hz toplar (liste onceden ayrilmis: kare basina GC yok).
    /// </summary>
    public sealed class WorldCloudBlockers : ICloudBlockerSource
    {
        /// <summary>Yol koridoru: yol yari genisligi (WorldLayout.RoadHalfWidth) + korkuluk/kenar payi.</summary>
        public static readonly float CorridorHalfX = WorldLayout.RoadHalfWidth + 0.4f;

        /// <summary>Koridor yuksekligi (dunya y): yol yuzeyinin biraz alti ile balon ve ucan nesne yuksekligi.</summary>
        public const float CorridorMinY = -1.2f, CorridorMaxY = 7.5f;

        private readonly WorldStreamer _world;
        private readonly BiomeScene _biome;
        private readonly Transform _origin;

        public WorldCloudBlockers(WorldStreamer world, BiomeScene biome, Transform origin)
        {
            _world = world;
            _biome = biome;
            _origin = origin;
        }

        public void Collect(List<CloudBlocker> into)
        {
            // Yol koridoru: kameranin gerisinden ada akisinin sonuna dek. Kamera ile birlikte ilerler.
            float z0 = _origin != null ? _origin.position.z : 0f;
            into.Add(new CloudBlocker
            {
                Min = new Vector3(-CorridorHalfX, CorridorMinY, z0 - 30f),
                Max = new Vector3(CorridorHalfX, CorridorMaxY, z0 + CloudSim.IslandHorizon)
            });

            if (_world != null)
            {
                IReadOnlyList<WorldStreamer.ActiveChunk> chunks = _world.ActiveChunks;
                for (int i = 0; i < chunks.Count; i++)
                {
                    List<GameObject> islands = chunks[i].Islands;
                    for (int j = 0; j < islands.Count; j++)
                    {
                        GameObject go = islands[j];
                        if (go == null || !go.activeInHierarchy) continue;
                        MeshRenderer r = go.GetComponent<MeshRenderer>();
                        if (r == null) continue;
                        Bounds b = r.bounds;
                        // Yel degirmeni kanatlari (ayri alt nesne) ve nefes sapmasi icin olcekle orantili pay.
                        float pad = 0.8f + 0.45f * go.transform.localScale.x;
                        into.Add(new CloudBlocker { Min = b.min - new Vector3(pad, pad, pad), Max = b.max + new Vector3(pad, pad, pad) });
                    }
                }
            }

            if (_biome != null && _biome.Ring != null)
            {
                BiomeDecorRing ring = _biome.Ring;
                for (int i = 0; i < BiomeDecorRing.SlotCount; i++)
                {
                    Vector3 min, max;
                    if (ring.TryGetSlotBounds(i, out min, out max)) into.Add(new CloudBlocker { Min = min, Max = max });
                }
            }
        }
    }
}
