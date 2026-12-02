using System;
using System.Collections.Generic;
using Bendrunner.Theme;
using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// z boyunca tekrarlayan yuzey deseni: bir periyot Edges (0 ... Period) ile hucrelere bolunur, hucre rengi Slots'tan.
    /// Dunya z'si w icin hucre = (w mod Period). Renk periyodu (ornegin dama: 2 m hucre, 4 m renk dongusu) Period'dur.
    /// </summary>
    public sealed class RoadZPattern
    {
        public readonly float Period;
        public readonly float[] Edges;
        public readonly RoadSlot[] Slots;

        public RoadZPattern(float period, float[] edges, RoadSlot[] slots)
        {
            Period = period;
            Edges = edges;
            Slots = slots;
        }

        public RoadSlot SlotAt(float w)
        {
            float t = w - Mathf.Floor(w / Period) * Period;
            for (int i = 0; i < Slots.Length; i++)
                if (t < Edges[i + 1]) return Slots[i];
            return Slots[Slots.Length - 1];
        }

        /// <summary>Parca icindeki (0, length) hucre sinirlari (yerel z), phase = parca basinin dunya z'sinin periyottaki kalani.</summary>
        public void Breakpoints(float length, float phase, List<float> marks)
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                int k = Mathf.CeilToInt((phase - Edges[i]) / Period - 1e-5f);
                for (; ; k++)
                {
                    float local = Edges[i] + k * Period - phase;
                    if (local >= length - 1e-4f) break;
                    if (local > 1e-4f) marks.Add(local);
                }
            }
        }
    }

    /// <summary>
    /// Sag yari kesit parcasi (yol ustten disari, sonra alta; saat yonu: normal = (-dy, dx) disa/yukari). Sol yari aynadan gelir.
    /// A.x ya da B.x = 0 ve duz (A.y = B.y) parca aynalanmaz, tek parca [-x, x] olur. MaxStep: z halka araligi ust siniri.
    /// </summary>
    public struct RoadSeg
    {
        public Vector2 A;
        public Vector2 B;
        public RoadSlot Slot;
        public RoadPart Part;
        public float MaxStep;
        public RoadZPattern Pattern;

        public RoadSeg(float ax, float ay, float bx, float by, RoadSlot slot, RoadPart part, float maxStep, RoadZPattern pattern)
        {
            A = new Vector2(ax, ay);
            B = new Vector2(bx, by);
            Slot = slot;
            Part = part;
            MaxStep = maxStep;
            Pattern = pattern;
        }

        public RoadSeg WithEnds(Vector2 a, Vector2 b)
        {
            RoadSeg s = this;
            s.A = a;
            s.B = b;
            return s;
        }
    }

    /// <summary>Dekor yazici (direk, kubbe, ip, sarkit...): phaseMeters ve length RoadMeshBuilder.Build'den.</summary>
    public delegate void RoadPropWriter(RoadMeshWriter writer, float phaseMeters, float length);

    /// <summary>
    /// Biyom yol profili: sag yari kesit + z desenleri + dekor. PhasePeriod = tum desen/dekor periyotlarinin ortak kati (m):
    /// parca basinin dunya z'si bu periyoda gore fazlanir (parca 19 m, desenler 19'u bolmez).
    /// </summary>
    public sealed class RoadProfile
    {
        public readonly string Name;
        public readonly int Biome;
        public readonly float PhasePeriod;
        public readonly RoadSeg[] Right;
        public readonly RoadPropWriter Props;
        private List<RoadSeg> _full;

        public RoadProfile(string name, int biome, float phasePeriod, RoadSeg[] right, RoadPropWriter props)
        {
            Name = name;
            Biome = biome;
            PhasePeriod = phasePeriod;
            Right = right;
            Props = props;
        }

        /// <summary>Tam kesit (sag + ayna, ortadaki duz parcalar birlesik).</summary>
        public List<RoadSeg> FullSection()
        {
            if (_full != null) return _full;
            List<RoadSeg> full = new List<RoadSeg>(Right.Length * 2);
            for (int i = 0; i < Right.Length; i++)
            {
                RoadSeg s = Right[i];
                bool flat = Mathf.Approximately(s.A.y, s.B.y);
                if (flat && s.A.x == 0f)
                    full.Add(s.WithEnds(new Vector2(-s.B.x, s.B.y), s.B));
                else if (flat && s.B.x == 0f)
                    full.Add(s.WithEnds(s.A, new Vector2(-s.A.x, s.A.y)));
                else
                {
                    full.Add(s);
                    full.Add(s.WithEnds(new Vector2(-s.B.x, s.B.y), new Vector2(-s.A.x, s.A.y))); // ayna (yon ters: normal yine disa)
                }
            }
            _full = full;
            return full;
        }
    }

    /// <summary>
    /// Biyoma ozgu yol zemini (dunya cesitliligi). Biyom = ThemeData sirasi: 0 Candy Ribbon, 1 Mint Terrace,
    /// 2 Sunset Planks, 3 Frost Glass, 4 Star Bridge. Yol yuzeyi her profilde y = 0, genislik +-6 m (GroundY ve serit sozlesmesi);
    /// cesitlilik desen (yalniz kose rengi), kenar ve alt kesitten gelir. Her profil 19 m'de &lt;= 600 kose.
    ///
    /// Baglama (WorldStreamer, saf API): parca olusturulurken
    ///   Mesh m = RoadProfiles.MeshFor(chunk.Meta.Biome, chunk.StartZ - originZ, chunk.Meta.Length);
    ///   root.GetComponent&lt;MeshFilter&gt;().sharedMesh = m;
    /// MeshFor onbellekli (biyom, faz, uzunluk) basina bir mesh dondurur; ardisik parcalarda desen kesintisiz akar.
    /// </summary>
    public static class RoadProfiles
    {
        public const int Count = 5;

        private sealed class Entry
        {
            public Mesh Mesh;
            public byte[] Slots; // kose basina renk slotu (mesh kurulurken bir kez okunur)
        }

        // Tema adimi ortak tamponlari: tablo (8 renk) ve en buyuk mesh kadar Color32 tamponu; adim basina tahsis yok.
        private static readonly Color32[] TableBuf = new Color32[RoadPalette.SlotCount];
        private static Color32[] _shared = new Color32[0];

        private static readonly Dictionary<long, Entry> Cache = new Dictionary<long, Entry>();
        private static readonly ThemeData[] Themes = InitThemes();
        private static readonly List<float> Pos = new List<float>(16);
        private static readonly List<float> RopeRings = new List<float>(16);
        private static readonly List<RoadSlot> PropSlots = new List<RoadSlot>(16);
        private static readonly List<Vector2> RopeFull = new List<Vector2>(8);
        private static readonly List<Vector2> RopeClipped = new List<Vector2>(8);

        private static ThemeData[] InitThemes()
        {
            ThemeData[] t = new ThemeData[Count];
            for (int i = 0; i < Count; i++) t[i] = ThemeData.At(i);
            return t;
        }

        // ---------------------------------------------------------------- desenler

        private static readonly RoadZPattern CheckerCenter = new RoadZPattern(4f, new[] { 0f, 2f, 4f }, new[] { RoadSlot.Pink, RoadSlot.Cream });
        private static readonly RoadZPattern CheckerOuter = new RoadZPattern(4f, new[] { 0f, 2f, 4f }, new[] { RoadSlot.Cream, RoadSlot.Pink });
        // Sabah: 0,8 m pembe + 0,4 m krema bandi = 1,2 m (yol genisliginde enine bant).
        private static readonly RoadZPattern CandyBands = new RoadZPattern(1.2f, new[] { 0f, 0.8f, 1.2f }, new[] { RoadSlot.Pink, RoadSlot.Cream });
        // Tahta 1,08 m + derz 0,12 m = 1,2 m; tahta rengi her tahtada ters (renk periyodu 2,4 m).
        private static readonly RoadZPattern Planks = new RoadZPattern(2.4f, new[] { 0f, 1.08f, 1.2f, 2.28f, 2.4f },
            new[] { RoadSlot.Pink, RoadSlot.Edge, RoadSlot.PinkDark, RoadSlot.Edge });

        private static RoadSeg S(float ax, float ay, float bx, float by, RoadSlot slot, RoadPart part, float step, RoadZPattern pat = null)
        {
            return new RoadSeg(ax, ay, bx, by, slot, part, step, pat);
        }

        // ---------------------------------------------------------------- profiller

        /// <summary>0 Sabah "kek seridi": mevcut kesit (kek katmanli kenar, krem serit cizgileri) + yol genisliginde 0,4 m krema bantlari; butceli.</summary>
        public static readonly RoadProfile CandyRibbon = new RoadProfile("CandyRibbon", 0, 1.2f, new[]
        {
            S(0f, 0f, 6f, 0f, RoadSlot.Pink, RoadPart.Surface, 1.2f, CandyBands),   // 0,4 m krema bantlari, 1,2 m aralik
            S(6f, 0f, 6f, 0.15f, RoadSlot.Edge, RoadPart.Edge, 1.9f),        // kenar bandi 0,6 x 0,15
            S(6f, 0.15f, 6.6f, 0.15f, RoadSlot.Edge, RoadPart.Edge, 1.9f),
            S(6.6f, 0.15f, 6.6f, -0.15f, RoadSlot.Edge, RoadPart.Edge, 1.9f),
            S(6.6f, -0.15f, 6.6f, -0.6f, RoadSlot.Cream, RoadPart.Edge, 1.9f),  // kek katmani 1 (krem)
            S(6.6f, -0.6f, 6.5f, -0.75f, RoadSlot.Edge, RoadPart.Edge, 1.9f),
            S(6.5f, -0.75f, 6.4f, -1.15f, RoadSlot.Pink, RoadPart.Edge, 1.9f),  // kek katmani 2 (pembe)
            S(6.4f, -1.15f, 5.9f, -1.6f, RoadSlot.Pink, RoadPart.Under, 9.5f),  // yuvarlak alt
            S(5.9f, -1.6f, 4.5f, -1.9f, RoadSlot.Pink, RoadPart.Under, 9.5f),
            S(4.5f, -1.9f, 0f, -2f, RoadSlot.Pink, RoadPart.Under, 9.5f)
        }, CandyProps);

        /// <summary>1 Nane ogle: 2 m'lik dama (serit basina faz kaymali), yuvarlak bordur + 1,5 m'lik dalgali (0,3 m yuksek) krem kapaklar, basamakli teras.</summary>
        public static readonly RoadProfile MintTerrace = new RoadProfile("MintTerrace", 1, 12f, new[]
        {
            S(0f, 0f, 2f, 0f, RoadSlot.Pink, RoadPart.Surface, 2f, CheckerCenter),
            S(2f, 0f, 6f, 0f, RoadSlot.Cream, RoadPart.Surface, 2f, CheckerOuter),
            S(6f, 0f, 6f, 0.22f, RoadSlot.Edge, RoadPart.Edge, 2f),             // bordur 0,5 x 0,3 (yuvarlak)
            S(6f, 0.22f, 6.08f, 0.3f, RoadSlot.Edge, RoadPart.Edge, 3.8f),
            S(6.08f, 0.3f, 6.42f, 0.3f, RoadSlot.Edge, RoadPart.Edge, 3.8f),    // ustte 1,5 m'lik dalgali krem kapaklar (MintProps)
            S(6.42f, 0.3f, 6.5f, 0.22f, RoadSlot.Edge, RoadPart.Edge, 3.8f),
            S(6.5f, 0.22f, 6.5f, -0.1f, RoadSlot.Edge, RoadPart.Edge, 3.8f),
            S(6.5f, -0.1f, 6.5f, -0.9f, RoadSlot.PinkDark, RoadPart.Under, 9.5f),  // teras kat 1
            S(6.5f, -0.9f, 5.9f, -0.9f, RoadSlot.Pink, RoadPart.Under, 9.5f),      // 0,6 m girinti
            S(5.9f, -0.9f, 5.9f, -1.8f, RoadSlot.PinkDark, RoadPart.Under, 9.5f),  // teras kat 2
            S(5.9f, -1.8f, 0f, -1.8f, RoadSlot.Pink, RoadPart.Under, 9.5f)
        }, MintProps);

        /// <summary>2 Gun batimi: 1,2 m'de enine tahtalar + 0,08 m derz; 6 m'de direk + sarkan ip; ince kafes kiris.</summary>
        public static readonly RoadProfile SunsetPlanks = new RoadProfile("SunsetPlanks", 2, 12f, new[]
        {
            S(0f, 0f, 6f, 0f, RoadSlot.Pink, RoadPart.Surface, 1.2f, Planks),
            S(6f, 0f, 6f, 0.12f, RoadSlot.Edge, RoadPart.Edge, 2f),             // tahta kenar dudagi
            S(6f, 0.12f, 6.4f, 0.12f, RoadSlot.PinkDark, RoadPart.Edge, 3.8f),
            S(6.4f, 0.12f, 6.4f, -0.1f, RoadSlot.Edge, RoadPart.Edge, 3.8f),
            S(6.4f, -0.1f, 5.2f, -1.1f, RoadSlot.Cream, RoadPart.Under, 4.75f),    // kafes: 3 capraz quad (acik)
            S(5.2f, -1.1f, 4f, -0.1f, RoadSlot.Cream, RoadPart.Under, 4.75f),
            S(4f, -0.1f, 2.8f, -1.1f, RoadSlot.Cream, RoadPart.Under, 4.75f),
            S(2.8f, -1.1f, 0f, -1.1f, RoadSlot.CreamDark, RoadPart.Under, 4.75f)
        }, SunsetProps);

        /// <summary>3 Alacakaranlik: serit ortasi 1,2 m buzlu bant, 3 m'de 0,1 m oluk; 0,4 m buz kenari + 0,5 m'de sarkit; ters sivri buz kutlesi.</summary>
        public static readonly RoadProfile FrostGlass = new RoadProfile("FrostGlass", 3, 3f, new[]
        {
            S(0f, 0f, 0.6f, 0f, RoadSlot.Cream, RoadPart.Surface, 2f),
            S(0.6f, 0f, 3.4f, 0f, RoadSlot.Pink, RoadPart.Surface, 2f),
            S(3.4f, 0f, 4.6f, 0f, RoadSlot.Cream, RoadPart.Surface, 2f),
            S(4.6f, 0f, 6f, 0f, RoadSlot.Pink, RoadPart.Surface, 2f),
            S(6f, 0f, 6f, 0.4f, RoadSlot.CreamDark, RoadPart.Edge, 2f),         // buz kenari 0,4 m
            S(6f, 0.4f, 6.4f, 0.4f, RoadSlot.Cream, RoadPart.Edge, 3.8f),
            S(6.4f, 0.4f, 6.4f, -0.2f, RoadSlot.CreamDark, RoadPart.Edge, 3.8f),
            S(6.4f, -0.2f, 3.4f, -1.5f, RoadSlot.Edge, RoadPart.Under, 9.5f),      // ters sivri buz kutlesi, derinlik 2,4 m
            S(3.4f, -1.5f, 0f, -2.4f, RoadSlot.EdgeDark, RoadPart.Under, 9.5f)
        }, FrostProps);

        /// <summary>4 Gece: pembe zemin + serit cizgilerinde 2 m'de yildiz civisi; alcak bordur + 12 m'de fener diregi; yuvarlak tas kemer.</summary>
        public static readonly RoadProfile StarBridge = new RoadProfile("StarBridge", 4, 12f, new[]
        {
            S(0f, 0f, 6f, 0f, RoadSlot.Pink, RoadPart.Surface, 2f),
            S(6f, 0f, 6f, 0.15f, RoadSlot.Edge, RoadPart.Edge, 2f),             // alcak bordur 0,5 x 0,15
            S(6f, 0.15f, 6.5f, 0.15f, RoadSlot.Edge, RoadPart.Edge, 3.8f),
            S(6.5f, 0.15f, 6.5f, -0.1f, RoadSlot.EdgeDark, RoadPart.Edge, 3.8f),
            S(6.5f, -0.1f, 6.25f, -0.8f, RoadSlot.PinkDark, RoadPart.Under, 9.5f), // yuvarlak tas kemer
            S(6.25f, -0.8f, 5.4f, -1.4f, RoadSlot.PinkDark, RoadPart.Under, 9.5f),
            S(5.4f, -1.4f, 3.9f, -1.8f, RoadSlot.PinkDark, RoadPart.Under, 9.5f),
            S(3.9f, -1.8f, 2f, -1.95f, RoadSlot.PinkDark, RoadPart.Under, 9.5f),
            S(2f, -1.95f, 0f, -1.95f, RoadSlot.Shade, RoadPart.Under, 9.5f)        // alt orta CloudShade
        }, StarProps);

        private static readonly RoadProfile[] All = { CandyRibbon, MintTerrace, SunsetPlanks, FrostGlass, StarBridge };

        // ---------------------------------------------------------------- dekor

        // Boyali cizgi/dekor yuzeyin 1 cm ustunde (Pufo blob golgesi 2 cm: golge cizgilerin ustunde kalir; yuzey y = 0 degismez).
        private const float DecalY = 0.01f;
        public const float CapHeight = 0.3f;
        public const float StudRadius = 0.225f;
        public const float StudHeight = 0.15f;

        // x ekseninde width genisliginde, z boyunca surekli serit (yuzeyin DecalY ustunde).
        private static void LineDecal(RoadMeshWriter w, float xCenter, float width, RoadSlot slot, float length)
        {
            RoadMeshBuilder.Rings(length, 4.75f, null, 0f, RopeRings);
            PropSlots.Clear();
            for (int i = 0; i + 1 < RopeRings.Count; i++) PropSlots.Add(slot);
            w.Strip(new Vector2(xCenter - width * 0.5f, DecalY), new Vector2(xCenter + width * 0.5f, DecalY), RopeRings, PropSlots, RoadPart.Prop);
        }

        private static void CandyProps(RoadMeshWriter w, float phase, float length)
        {
            // Serit cizgileri x = +-2, 0,2 m krem (eski kesitteki cizgi; krema bantlarinin ustunde de okunur).
            LineDecal(w, -2f, 0.2f, RoadSlot.Cream, length);
            LineDecal(w, 2f, 0.2f, RoadSlot.Cream, length);
        }

        private static void MintProps(RoadMeshWriter w, float phase, float length)
        {
            // Dalgali krem kapaklar: 1,5 m periyot, periyotta 3 ornek (0,5 m aralik): vadi 0, tepe 0,3 m, tepe 0,3 m;
            // yamac - plato - yamac. Parca sinirinda ayni egriden kirpilir. Ornekler x.25 / x.75'te (sinira denk gelmez).
            RopeFull.Clear();
            int j0 = Mathf.FloorToInt((phase - 1.5f - 0.25f) / 0.5f);
            int j1 = Mathf.CeilToInt((phase + length + 1.5f - 0.25f) / 0.5f);
            for (int j = j0; j <= j1; j++)
            {
                float z = 0.25f + 0.5f * j - phase;
                float h = (((j % 3) + 3) % 3) == 0 ? 0f : CapHeight;
                RopeFull.Add(new Vector2(z, h));
            }
            ClipPolyline(RopeFull, 0f, length, RopeClipped);
            if (RopeClipped.Count < 2) return;
            w.Ridge(RopeClipped, 6.08f, 6.42f, 0.3f, RoadSlot.Cream);
            w.Ridge(RopeClipped, -6.42f, -6.08f, 0.3f, RoadSlot.Cream);
        }

        private static void SunsetProps(RoadMeshWriter w, float phase, float length)
        {
            // Serit rayi: x = +-2'de 0,08 m (yuzey y = 0 kalir).
            LineDecal(w, -2f, 0.08f, RoadSlot.Edge, length);
            LineDecal(w, 2f, 0.08f, RoadSlot.Edge, length);

            // Direk: 6 m'de bir, 0,25 kare, 1,1 m (ofset 0,5: parca sinirina denk gelmez).
            RoadMeshWriter.Positions(Pos, 6f, 0.5f, phase, length, 6.5f);
            for (int i = 0; i < Pos.Count; i++)
            {
                w.Post(6.2f, 0.12f, 1.1f, 0.125f, Pos[i], length, -1f, RoadSlot.EdgeDark);
                w.Post(-6.2f, 0.12f, 1.1f, 0.125f, Pos[i], length, 1f, RoadSlot.EdgeDark);
            }

            // Sarkan ip: iki direk arasi 5 noktali kavis; parca sinirinda ayni kavisten kirpilir (kesintisiz).
            for (int i = 0; i + 1 < Pos.Count; i++)
            {
                RopeFull.Clear();
                for (int k = 0; k < 5; k++)
                {
                    float f = k * 0.25f;
                    RopeFull.Add(new Vector2(Mathf.Lerp(Pos[i], Pos[i + 1], f), 0.95f - 0.35f * 4f * f * (1f - f)));
                }
                ClipPolyline(RopeFull, 0f, length, RopeClipped);
                if (RopeClipped.Count < 2) continue;
                w.Ribbon(RopeClipped, 6.06f, 0.05f, -1f, RoadSlot.EdgeDark);
                w.Ribbon(RopeClipped, -6.06f, 0.05f, 1f, RoadSlot.EdgeDark);
            }
        }

        private static void FrostProps(RoadMeshWriter w, float phase, float length)
        {
            // Oluk: 3 m'de bir, 0,1 m, tum yol genisliginde (boyali cizgi, yuzeyin DecalY ustunde).
            RoadMeshWriter.Positions(Pos, 3f, 1.5f, phase, length, 0.2f);
            for (int i = 0; i < Pos.Count; i++)
            {
                float z0 = Mathf.Max(Pos[i] - 0.05f, 0f), z1 = Mathf.Min(Pos[i] + 0.05f, length);
                if (z1 - z0 < 1e-4f) continue;
                w.Quad(new Vector3(-6f, DecalY, z0), new Vector3(6f, DecalY, z0), new Vector3(6f, DecalY, z1), new Vector3(-6f, DecalY, z1),
                    Vector3.up, RoadSlot.Edge, RoadPart.Prop);
            }

            // Sarkit: 0,5 m'de bir 3 kose; buz kenarinin ust dudagindan yolun icine bakan yuzde 0,3 m sarkar
            // (alta asilan sarkit oyun kamerasindan hic gorunmezdi). Yalniz parca icine tam siganlar.
            RoadMeshWriter.Positions(Pos, 0.5f, 0f, phase, length, 0f);
            while (Pos.Count > 0 && Pos[0] < -1e-3f) Pos.RemoveAt(0);
            while (Pos.Count > 0 && Pos[Pos.Count - 1] > length + 1e-3f) Pos.RemoveAt(Pos.Count - 1);
            int count = Pos.Count - 1;
            if (count < 1) return;
            w.Curtain(5.985f, 0.4f, 0.3f, Pos[0], 0.5f, count, -1f, RoadSlot.Cream);
            w.Curtain(-5.985f, 0.4f, 0.3f, Pos[0], 0.5f, count, 1f, RoadSlot.Cream);
        }

        private static void StarProps(RoadMeshWriter w, float phase, float length)
        {
            // Serit cizgisi: x = +-2'de surekli 0,06 m RoadEdge (uc serit net okunur), ustunde yildiz civileri.
            LineDecal(w, -2f, 0.06f, RoadSlot.Edge, length);
            LineDecal(w, 2f, 0.06f, RoadSlot.Edge, length);

            // Yildiz civisi: serit cizgilerinde 2 m'de bir, 6 kenarli kubbe (0,45 m cap, 0,15 m yuksek).
            RoadMeshWriter.Positions(Pos, 2f, 0.5f, phase, length, 0.3f);
            for (int i = 0; i < Pos.Count; i++)
            {
                w.Dome(2f, Pos[i], StudRadius, StudHeight, 6, length, RoadSlot.Cream);
                w.Dome(-2f, Pos[i], StudRadius, StudHeight, 6, length, RoadSlot.Cream);
            }

            // Fener diregi: 12 m'de bir, 1,6 m; tepe kuresi CoinLight (kontursuz: yol malzemesi).
            RoadMeshWriter.Positions(Pos, 12f, 0.5f, phase, length, 1f);
            for (int i = 0; i < Pos.Count; i++)
            {
                float z = Pos[i];
                w.Post(6.25f, 0.15f, 1.4f, 0.06f, z, length, -1f, RoadSlot.EdgeDark);
                w.Post(-6.25f, 0.15f, 1.4f, 0.06f, z, length, 1f, RoadSlot.EdgeDark);
                if (z - 0.2f < 0f || z + 0.2f > length) continue;
                w.Sphere(new Vector3(6.25f, 1.4f, z), 0.2f, 6, RoadSlot.Lantern);
                w.Sphere(new Vector3(-6.25f, 1.4f, z), 0.2f, 6, RoadSlot.Lantern);
            }
        }

        /// <summary>Kirpma: (z, y) noktalari [lo, hi] araligina; sinirdan gecen aralik dogrusal kesisim noktasi ekler.</summary>
        private static void ClipPolyline(List<Vector2> pts, float lo, float hi, List<Vector2> result)
        {
            result.Clear();
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pts[i];
                if (i > 0)
                {
                    Vector2 q = pts[i - 1];
                    if (q.x < lo && p.x > lo) result.Add(Cross(q, p, lo));
                    if (q.x < hi && p.x > hi) result.Add(Cross(q, p, hi));
                }
                if (p.x >= lo && p.x <= hi) result.Add(p);
            }
        }

        private static Vector2 Cross(Vector2 q, Vector2 p, float z)
        {
            float t = (z - q.x) / (p.x - q.x);
            return new Vector2(z, Mathf.Lerp(q.y, p.y, t));
        }

        // ---------------------------------------------------------------- API

        /// <summary>Biyomun profili; biyom dongusel (negatif ve 5+ gecerli).</summary>
        public static RoadProfile For(int biome)
        {
            return All[((biome % Count) + Count) % Count];
        }

        /// <summary>Parca basinin (kosu goreli) z'sinin profil faz periyodundaki kalani, santimetre (periyotsuz profilde 0).</summary>
        public static int PhaseCm(RoadProfile profile, float startZ)
        {
            if (profile.PhasePeriod <= 0f) return 0;
            int periodCm = Mathf.RoundToInt(profile.PhasePeriod * 100f);
            long cm = Mathf.RoundToInt(startZ * 100f);
            return (int)(((cm % periodCm) + periodCm) % periodCm);
        }

        /// <summary>
        /// Parcanin yol mesh'i: biyom profili, fazi startZ'den, uzunlugu length (19/38/57). Onbellekli: ayni (biyom, faz, uzunluk)
        /// ayni mesh'i dondurur. Renkler biyomun temasindan (SetTheme ile degistirilebilir). startZ ardisik parcalarda
        /// onceki startZ + onceki uzunluk olmali (desen kesintisiz akar).
        /// </summary>
        public static Mesh MeshFor(int biome, float startZ, float length)
        {
            RoadProfile profile = For(biome);
            int phaseCm = PhaseCm(profile, startZ);
            int lengthCm = Mathf.RoundToInt(length * 100f);
            long key = profile.Biome | ((long)phaseCm << 8) | ((long)lengthCm << 32);
            Entry e;
            if (Cache.TryGetValue(key, out e) && e.Mesh != null) return e.Mesh;
            if (!_tintApplied) ApplyTint(Themes[profile.Biome]);
            Mesh mesh = RoadMeshBuilder.Build(profile, length, phaseCm / 100f, Themes[profile.Biome]);
            mesh.name = mesh.name + "_p" + phaseCm + "_l" + lengthCm;
            Cache[key] = new Entry { Mesh = mesh, Slots = RoadMeshBuilder.SlotsOf(mesh) };
            if (_shared.Length < mesh.vertexCount) _shared = new Color32[mesh.vertexCount];
            return mesh;
        }

        /// <summary>
        /// Biyomun renk temasi (varsayilan ThemeData.At(biome)); onbellekteki mesh'ler hemen boyanir, yeniler bu renkle kurulur.
        /// DIKKAT: renkli yol tonlari (RoadTint) KURESEL shader degiskeni: bu cagri tonu bu temaya yazar (tum biyomlar icin).
        /// Uretimde yalniz SetThemeAll cagrilir (WorldStreamer); SetTheme test/arac icindir.
        /// </summary>
        public static void SetTheme(int biome, ThemeData theme)
        {
            int b = For(biome).Biome;
            Themes[b] = theme;
            ApplyTint(theme);
            RoadPalette.Fill(theme, TableBuf);
            foreach (KeyValuePair<long, Entry> kv in Cache)
            {
                if ((int)(kv.Key & 0xFF) != b || kv.Value.Mesh == null) continue;
                RoadMeshBuilder.RecolorSlots(kv.Value.Mesh, kv.Value.Slots, TableBuf, _shared);
            }
        }

        /// <summary>
        /// Tum biyom profillerini tek temayla boyar (ThemeDirector'in o anki karisim rengi). Bugunku tek yol mesh'i gibi:
        /// kapidan once karisim 90 m'de sonraki temaya gelir, kapida yeni profil ayni renkle baslar (dikis gorunmez).
        /// Tablo bir kez doldurulur, ortak Color32 tamponu kullanilir: adim basina yonetilen tahsis 0 B (RoadThemeCostTests olcer).
        /// </summary>
        public static void SetThemeAll(ThemeData theme)
        {
            for (int i = 0; i < Count; i++) Themes[i] = theme;
            ApplyTint(theme);
            RoadPalette.Fill(theme, TableBuf); // tablo bir kez, mesh basina tekrar kurulmaz
            foreach (KeyValuePair<long, Entry> kv in Cache)
                if (kv.Value.Mesh != null) RoadMeshBuilder.RecolorSlots(kv.Value.Mesh, kv.Value.Slots, TableBuf, _shared);
        }

        /// <summary>Biyomun tum fazlarini onceden kurar (parca akisinda ilk mesh kurulumu sicramasin): 19 m'de 6/12/12/3/12 mesh.</summary>
        public static void Prewarm(int biome, float length)
        {
            RoadProfile p = For(biome);
            int phases = 1;
            if (p.PhasePeriod > 0f)
            {
                int periodCm = Mathf.RoundToInt(p.PhasePeriod * 100f);
                int a = periodCm, b = Mathf.Max(1, Mathf.RoundToInt(length * 100f));
                while (b != 0) { int t = a % b; a = b; b = t; }
                phases = periodCm / a; // k * length (mod periyot) dizisinin ayri deger sayisi
            }
            for (int k = 0; k < phases; k++) MeshFor(biome, k * length, length);
        }

        public static ThemeData ThemeOf(int biome)
        {
            return Themes[For(biome).Biome];
        }

        public static int CachedCount { get { return Cache.Count; } }

        // Renkli yol tonlari (RoadTint) kuresel: son SetTheme/SetThemeAll temasindan; hic cagrilmadiysa ilk mesh kurulurken.
        private static bool _tintApplied;

        private static void ApplyTint(ThemeData theme)
        {
            RoadTint.Apply(theme);
            _tintApplied = true;
        }

        /// <summary>Onbellegi bosaltir, mesh'leri yok eder, temalari varsayilana alir (test temizligi / sahne degisimi).</summary>
        public static void Release()
        {
            foreach (KeyValuePair<long, Entry> kv in Cache)
                if (kv.Value.Mesh != null) UnityEngine.Object.DestroyImmediate(kv.Value.Mesh);
            Cache.Clear();
            for (int i = 0; i < Count; i++) Themes[i] = ThemeData.At(i);
            _tintApplied = false;
        }
    }
}
