using System;
using System.Collections.Generic;
using System.Text;
using Bendrunner.Core.Chunks;
using Bendrunner.World;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.World
{
    /// <summary>
    /// Renkli yol (RoadTint) bolge kodunu kose alfasinda tasir: PixelToonPlain shader'i alfa &lt; 255 olan koseyi yol sanip
    /// pastel tona boyar. Bu yuzden yol DISI, PixelToonPlain ile cizilen her mesh'in kose alfasi 255 olmali. Kaynaklar
    /// dogrudan taranir (malzeme kopyalari dahil: suzgec SHADER ADINA gore): adalar (tum varyantlar), dekor (tum turler),
    /// engeller (tum tur x 5 biyom, ornek GameObject'teki Plain shader'li renderer'lar), coin ve guclendiriciler.
    /// Okunamayan mesh sessizce atlanmaz: sayilir, loglanir ve test kirmizi olur.
    /// </summary>
    public class PlainAlphaTests
    {
        private static bool IsPlain(Renderer r)
        {
            return r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == WorldMaterials.PlainShaderName;
        }

        private sealed class Scan
        {
            public int Meshes, Unreadable, WagonMeshes;
            public readonly HashSet<Mesh> Seen = new HashSet<Mesh>();
            public readonly StringBuilder Bad = new StringBuilder();
            public readonly StringBuilder UnreadableNames = new StringBuilder();

            public void Check(Mesh m, string where)
            {
                if (m == null || !Seen.Add(m)) return;
                if (m.name.StartsWith("Road_")) return;
                if (!m.isReadable) { Unreadable++; UnreadableNames.Append(where + ":" + m.name + " "); return; }
                Meshes++;
                Color32[] c = m.colors32;
                for (int i = 0; i < c.Length; i++)
                {
                    if (c[i].a == 255) continue;
                    Bad.Append(where + ":" + m.name + " kose " + i + " alfa " + c[i].a + "; ");
                    return;
                }
            }

            public void CheckObject(GameObject go, string where)
            {
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (!IsPlain(r)) continue;
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null) Check(mf.sharedMesh, where);
                }
            }
        }

        private static Scan ScanAll()
        {
            var s = new Scan();
            for (int v = 0; v < IslandFactory.VariantCount; v++) s.Check(IslandFactory.GetMesh(v), "ada " + v);
            for (int k = 0; k < DecorFactory.KindCount; k++) s.Check(DecorFactory.GetMesh((DecorKind)k), "dekor " + (DecorKind)k);
            var created = new List<GameObject>();
            try
            {
                foreach (ObstacleKind kind in Enum.GetValues(typeof(ObstacleKind)))
                    for (int b = 0; b < 5; b++)
                    {
                        GameObject go = ObstacleFactory.Create(kind, b);
                        created.Add(go);
                        s.CheckObject(go, "engel " + kind + " b" + b);
                    }
                // Vagon (WagonFactory): PixelToonPlain kopyasi malzeme; kalip kutuphanesindeki her (uzunluk, bayrak) x 5 biyom
                // + 4 rampa bayrak bileseni. Mesh'ler WagonFactory.GetMesh'ten (yolun disindan: Road_ adi yok).
                int meshesBeforeWagon = s.Meshes;
                byte[] wagonFlags = { 0, ObstacleFlags.RampFront, ObstacleFlags.RampBack, (byte)(ObstacleFlags.RampFront | ObstacleFlags.RampBack) };
                for (int b = 0; b < ZoneRules.BiomeCount; b++)
                {
                    foreach (byte f in wagonFlags) s.Check(WagonFactory.GetMesh(b, WagonFactory.DefaultLength, f), "vagon b" + b + " f" + f);
                    foreach (Phrase p in PatternLibrary.All)
                        foreach (PhraseItem it in p.Items)
                            if (it.Kind == ObstacleKind.Wagon) s.Check(WagonFactory.GetMesh(b, it.Depth, it.Flags), "vagon kalip " + p.Id + " b" + b);
                }
                s.WagonMeshes = s.Meshes - meshesBeforeWagon;
                GameObject coin = CoinFactory.Create();
                created.Add(coin);
                s.CheckObject(coin, "coin");
                foreach (Bendrunner.Core.Chunks.PowerUpKind p in Enum.GetValues(typeof(Bendrunner.Core.Chunks.PowerUpKind)))
                {
                    GameObject go = PowerUpFactory.Create(p);
                    created.Add(go);
                    s.CheckObject(go, "guclendirici " + p);
                }
            }
            finally
            {
                foreach (GameObject go in created) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
            return s;
        }

        [Test]
        public void EveryNonRoadPlainMesh_HasAlpha255_AndIsReadable()
        {
            Scan s = ScanAll();
            TestContext.WriteLine("[PLAINALPHA] PixelToonPlain ile cizilen yol disi mesh: " + s.Meshes + ", okunamayan " + s.Unreadable
                                  + (s.Unreadable > 0 ? " (" + s.UnreadableNames + ")" : ""));
            Assert.AreEqual(0, s.Unreadable, "okunamayan mesh atlanmaz: " + s.UnreadableNames);
            Assert.AreEqual("", s.Bad.ToString(), "alfa 255 olmayan Plain mesh (renkli yol tonu ona da uygulanir)");
            Assert.GreaterOrEqual(s.Meshes, 20, "taranan mesh sayisi anlamli");
        }

        [Test]
        public void Scan_CatchesAnAlpha128Vertex_PositiveControl()
        {
            var s = new Scan();
            Mesh m = UnityEngine.Object.Instantiate(IslandFactory.GetMesh(0));
            try
            {
                Color32[] c = m.colors32;
                Assert.Greater(c.Length, 0);
                c[c.Length / 2].a = 128;
                m.colors32 = c;
                m.name = "Island_0_mutasyon";
                s.Check(m, "pozitif kontrol");
                StringAssert.Contains("alfa 128", s.Bad.ToString(), "tarama alfa 128'i yakalar");
            }
            finally { UnityEngine.Object.DestroyImmediate(m); }
        }
    }
}
