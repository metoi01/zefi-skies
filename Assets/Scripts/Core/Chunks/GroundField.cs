using System;
using System.Collections.Generic;

namespace Bendrunner.Core.Chunks
{
    /// <summary>
    /// Vagon guvertesi (ChunkMeta.Decks; Wagon engellerinden turetilir). Z, parca koordinati (GroundField'a dunya
    /// koordinatinda eklenirken kaydirilir). Profil (serit merkezinde): on rampa [ZStart, ZStart + RampFrontLen)
    /// TopY x (z - ZStart) / RampFrontLen; arka rampa (ZEnd - RampBackLen, ZEnd] TopY x (ZEnd - z) / RampBackLen;
    /// arasi TopY; [ZStart, ZEnd] disi 0. Rampa uzunlugu 0 = rampasiz yuz (on yuz ya da dusulen uc).
    /// </summary>
    public readonly struct Deck
    {
        public readonly int Lane;
        public readonly float ZStart;
        public readonly float ZEnd;
        public readonly float TopY;
        public readonly float RampFrontLen;
        public readonly float RampBackLen;

        /// <exception cref="ArgumentOutOfRangeException">Serit 0..2 disi ya da TopY &lt;= 0.</exception>
        /// <exception cref="ArgumentException">ZEnd &lt; ZStart, rampa uzunlugu negatif ya da
        /// RampFrontLen + RampBackLen &gt; ZEnd - ZStart (rampalar boya sigmali; ChunkMeta kurucusu da bu yolla atar).
        /// Uzunluk 12-30 m (DeckMinMeters/DeckMaxMeters) kurucuda zorlanmaz: kalip kuralidir, PatternLibrary testinde sinanir.</exception>
        public Deck(int lane, float zStart, float zEnd, float topY, float rampFrontLen, float rampBackLen)
        {
            if (lane < 0 || lane >= PassabilityTuning.LaneCount)
                throw new ArgumentOutOfRangeException("lane", "Serit 0..2 olmali.");
            if (float.IsNaN(zStart) || float.IsNaN(zEnd) || zEnd < zStart)
                throw new ArgumentException("ZEnd, ZStart'tan kucuk olamaz.");
            if (!(topY > 0f)) throw new ArgumentOutOfRangeException("topY", "TopY > 0 olmali.");
            if (!(rampFrontLen >= 0f) || !(rampBackLen >= 0f) || rampFrontLen + rampBackLen > zEnd - zStart + 1e-4f)
                throw new ArgumentException("Rampalar vagon boyuna sigmali.");
            Lane = lane;
            ZStart = zStart;
            ZEnd = zEnd;
            TopY = topY;
            RampFrontLen = rampFrontLen;
            RampBackLen = rampBackLen;
        }

        /// <summary>Wagon engelinden guverte: TopY = DeckTopY, rampa = DeckRampMeters (RampFront/RampBack bayragi varsa).</summary>
        public static Deck FromWagon(ChunkObstacle o)
        {
            if (o.Kind != ObstacleKind.Wagon) throw new ArgumentException("Wagon degil: " + o.Kind, "o");
            return new Deck(o.Lane, o.ZStart, o.ZEnd, PassabilityTuning.DeckTopY,
                o.HasFlag(ObstacleFlags.RampFront) ? PassabilityTuning.DeckRampMeters : 0f,
                o.HasFlag(ObstacleFlags.RampBack) ? PassabilityTuning.DeckRampMeters : 0f);
        }

        /// <summary>z kadar kaydirilmis kopya (parca -&gt; dunya koordinati).</summary>
        public Deck Shifted(float dz)
        {
            return new Deck(Lane, ZStart + dz, ZEnd + dz, TopY, RampFrontLen, RampBackLen);
        }

        /// <summary>Serit merkezindeki yukseklik profili (m); [ZStart, ZEnd] disinda 0.</summary>
        public float ProfileAt(float z)
        {
            if (!(z >= ZStart) || z > ZEnd) return 0f;
            if (RampFrontLen > 0f && z < ZStart + RampFrontLen) return TopY * (z - ZStart) / RampFrontLen;
            if (RampBackLen > 0f && z > ZEnd - RampBackLen) return TopY * (ZEnd - z) / RampBackLen;
            return TopY;
        }

        /// <summary>Oyuncu merkezi (x) bu guvertenin govdesi ustunde mi (|x - seritX| &lt;= DeckHalfWidth)?</summary>
        public bool Covers(float x)
        {
            return Math.Abs(x - GroundField.LaneX(Lane)) <= PassabilityTuning.DeckHalfWidth;
        }
    }

    /// <summary>
    /// Analitik yer yuksekligi (bolum 1B; fizik collider'i degil, determinist, WebGL'de fizik sorgusu yok).
    /// HeightAt(x, z) = govdesi x'in altinda olan (|x - seritX| &lt;= 1,7) guvertelerin profil yuksekliklerinin en
    /// buyugu; hicbiri yoksa 0 (sahne tabani). Kaynak: etkin parcalarin ChunkMeta.Decks listesi (AddChunk ile, dunya
    /// z'sinde). Ayirma: listeler kapasiteye ulasinca buyur; Clear + AddChunk dongusu kare basina ayirmaz.
    /// Tuketici: PlayerController (floor = groundY + HeightAt), CameraFollow, ChaserDirector, WorldStreamer.
    /// </summary>
    public sealed class GroundField
    {
        private readonly List<Deck> _decks = new List<Deck>();

        /// <summary>Kayitli guverteler (dunya koordinati).</summary>
        public IReadOnlyList<Deck> Decks { get { return _decks; } }

        /// <summary>Serit merkezinin x'i: (lane - 1) x LaneSpacing (-4, 0, +4).</summary>
        public static float LaneX(int lane)
        {
            return (lane - 1) * PassabilityTuning.LaneSpacing;
        }

        public void Clear()
        {
            _decks.Clear();
        }

        /// <summary>Tek guverte ekler (zaten dunya koordinatindaysa offsetZ = 0). Cekirdekte cagrilmaz; dunya katmani
        /// (1c, parca disi tek vagon) icin public API'de tutulur.</summary>
        public void Add(Deck deck, float offsetZ)
        {
            _decks.Add(offsetZ == 0f ? deck : deck.Shifted(offsetZ));
        }

        /// <summary>Parcanin tum guvertelerini, parca basi dunyada startZ iken ekler.</summary>
        public void AddChunk(ChunkMeta chunk, float startZ)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            IReadOnlyList<Deck> decks = chunk.Decks;
            for (int i = 0; i < decks.Count; i++) _decks.Add(decks[i].Shifted(startZ));
        }

        /// <summary>Dunya (x, z)'deki yer yuksekligi (m, sahne tabanina gore).</summary>
        public float HeightAt(float x, float z)
        {
            return HeightAt(_decks, x, z);
        }

        /// <summary>Verilen guverte listesinde (ayni koordinatta) (x, z) yuksekligi: kapsayan guvertelerin en yuksegi, yoksa 0.</summary>
        public static float HeightAt(IReadOnlyList<Deck> decks, float x, float z)
        {
            float h = 0f;
            for (int i = 0; i < decks.Count; i++)
            {
                Deck d = decks[i];
                if (!d.Covers(x)) continue;
                float p = d.ProfileAt(z);
                if (p > h) h = p;
            }
            return h;
        }
    }
}
