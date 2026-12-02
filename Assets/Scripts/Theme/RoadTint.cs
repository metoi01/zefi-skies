using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Renkli yol (yol-renkli): yolun uzak kismi ve kenar bandi, dunya z'sine bagli pastel ton bantlariyla boyanir.
    /// Tonlar YENI PALET DEGIL: temanin kendi alanlarindan (gok, bulut, krem, kenar, ada) Lab tonu alinir, parlaklik yolun
    /// biraz ustune konur, doygunluk okunabilirlik kurallarini (ThemeRules esikleri + engel kontrasti yoldaki kadar) bozmayan
    /// en buyuk degere (<= 40) indirilir; dort bant ardisik farki en buyuk olacak sekilde secilir (yesil yolda yesil bant yok). Boylece uzak yol ve kenar "rengarenk" olur, engel/coin/Pufo/kontur yoldan en az
    /// eskisi kadar ayrisir.
    ///
    /// Cizim: ek malzeme, ek pass, ek kose YOK. Yol koselerinin alfa kanali bolge kodu tasir (255 = yok, 254 = yuzey,
    /// 253 = kenar, 252 = alt kesit); PixelToonPlain kuresel _RoadHue0..3, _RoadTint ve _RoadTintW ile kose rengini bu tonlara
    /// karistirir. Diger tum Plain nesnelerin alfasi 255: etkilenmez. Karisim agirligi uzakliga gore Bayer ile 3 basamaga
    /// kirpilir (piksel stili; duz gradyan yok). Evaluate shader'in CPU esidir (testler bunu ve kuresel degerleri olcer).
    /// </summary>
    public static class RoadTint
    {
        public const int HueCount = 4;

        /// <summary>Bolge kodlari (255 - alfa).</summary>
        public const byte CodeNone = 0, CodeSurface = 1, CodeEdge = 2, CodeUnder = 3;

        /// <summary>
        /// Yuzey: bu goz uzakligina (m) kadar ton yok. Oyuncu kameradan ~9 m: Pufo'nun hemen onu yalin kalir. Tasarim
        /// incelemesi: 14 m / 26 m ile renk yalniz orta mesafede gorunuyordu (ufuk satirlarinda %2-4 degisim).
        /// </summary>
        public const float FarStart = 10f;

        /// <summary>FarStart'tan sonra tam agirliga bu kadar metrede cikar.</summary>
        public const float FarSpan = 16f;

        /// <summary>Ton bandi boyu (m, dunya z): 4 ton x 10 m = 40 m'de bir donus (uzakta birkac piksele ezilmesin).</summary>
        public const float BandLength = 10f;

        /// <summary>Agirliklar: yuzey uzakta, kenar yakinda / uzakta, alt kesit uzakta.</summary>
        public const float SurfaceFar = 1f, EdgeNear = 0.9f, EdgeFar = 1f, UnderFar = 0.7f;

        /// <summary>Ton doygunlugu (Lab kroma) ust siniri: pastel kalsin.</summary>
        public const float MaxChroma = 40f;

        /// <summary>Agirlik basamak sayisi (Bayer ile).</summary>
        public const float Steps = 3f;

        private static readonly int Hue0 = Shader.PropertyToID("_RoadHue0");
        private static readonly int Hue1 = Shader.PropertyToID("_RoadHue1");
        private static readonly int Hue2 = Shader.PropertyToID("_RoadHue2");
        private static readonly int Hue3 = Shader.PropertyToID("_RoadHue3");
        private static readonly int TintId = Shader.PropertyToID("_RoadTint");
        private static readonly int TintWId = Shader.PropertyToID("_RoadTintW");

        /// <summary>Alfa -&gt; kod.</summary>
        public static byte CodeOf(byte alpha) { return (byte)(255 - alpha); }

        /// <summary>Kod -&gt; alfa.</summary>
        public static byte AlphaOf(byte code) { return (byte)(255 - code); }

        /// <summary>Ton kaynagi olabilen tema alanlari (yol zemini haric 11 alan; yeni hex yok).</summary>
        public const int FieldCount = 11;

        /// <summary>Temanin kaynak alani f (0..FieldCount-1).</summary>
        public static Color32 Field(ThemeData t, int f)
        {
            switch (f)
            {
                case 0: return t.SkyTop;
                case 1: return t.SkyMid;
                case 2: return t.Horizon;
                case 3: return t.CloudLight;
                case 4: return t.CloudBase;
                case 5: return t.CloudMid;
                case 6: return t.CloudShade;
                case 7: return t.RoadCream;
                case 8: return t.RoadEdge;
                case 9: return t.IslandGrass;
                default: return t.IslandSoil;
            }
        }

        /// <summary>Saf temanin bant tonu icin secilen kaynak alani (rapor/test).</summary>
        public static int PureSourceField(int theme, int band) { EnsurePure(); return PureFields[theme * HueCount + band]; }

        /// <summary>Dort ton (tahsissiz; hues en az HueCount uzunlukta).</summary>
        public static void Hues(ThemeData t, Color32[] hues)
        {
            EnsurePure(); // saf tema tonlari (bir kez); BaseBuf'i kullandigi icin Bases(t)'den once
            Bases(t);
            Color32 road = t.RoadPink;
            float obstacleFloor = Mathf.Max(ThemeRules.MinObstacleContrast, Palette.ContrastRatio(Palette.ObstacleDark, road) - 1e-3f);
            // Tema karisimi (ThemeDirector her karede): saf temalarin onceden secilmis tonlari karisim oraninda karistirilir ve
            // dogrulanir (kare basina ucuz). Tutmazsa ton yol rengine dogru cekilir (3/4, 1/2, 1/4, 0) ilk guvenli noktaya.
            int pair;
            float mix;
            bool blend = FindBlend(t, out pair, out mix);
            for (int i = 0; i < HueCount; i++)
            {
                Color32 h;
                if (blend)
                {
                    Color32 a = PureHues[pair * HueCount + i], b = PureHues[((pair + 1) % PureCount) * HueCount + i];
                    h = new Color32(Mix(a.r, b.r, mix), Mix(a.g, b.g, mix), Mix(a.b, b.b, mix), 255);
                }
                else h = Solve(road, Field(t, PureFields[i]), LightLift[0]); // bilinmeyen tema: Sabah'in alan secimi
                hues[i] = road;
                for (int k = 4; k >= 1; k--)
                {
                    float f = k / 4f;
                    Color32 c = new Color32(Mix(road.r, h.r, f), Mix(road.g, h.g, f), Mix(road.b, h.b, f), 255);
                    if (SafeWithSteps(road, c, obstacleFloor)) { hues[i] = c; break; }
                }
            }
        }

        private static int PureCount { get { return ThemeData.Count; } }
        private static Color32[] PureHues;
        private static int[] PureFields;

        // Aday tonlar: her alan x parlaklik kaldirmasi (yol L'sinin +0,5 / +5 / +10 ustu; sRGB karisimi ara basamaklari
        // koyulastirdigi icin yol kadar acik kalmali), kurali bozmayan en buyuk kroma (<= MaxChroma), yoldan dE >= MinFromRoad.
        private static readonly float[] LightLift = { 0.5f, 5f, 10f };

        /// <summary>Bant tonu yoldan en az bu kadar (CIE76) farkli olmali.</summary>
        public const float MinFromRoad = 10f;

        /// <summary>Iki ton bu farkin altindaysa ayni renk sayilir (cesitlilik sayimi).</summary>
        public const float SameColor = 8f;

        /// <summary>Ardisik bant farki bu degerin ustunde cesitlilige (farkli renk sayisina) oncelik verilir.</summary>
        public const float AdjacentEnough = 24f;

        /// <summary>
        /// Saf tema bant tonlari, onceden hesaplanmis (ComputePureTable'in ciktisi; RoadTintTests esitligi olcer). Acilista
        /// O(n^4) secim kosmaz (WebGL'de ~100-300 ms olurdu). Sira: tema 0..4, her temada 4 bant; "RRGGBB".
        /// </summary>
        private static readonly string[] PureTableHex =
        {
            "BED9FE", "FFF1DC", "CDC6EA", "BCF2C9", // Sabah
            "FDE1CF", "E4F5EC", "FDE1CF", "E4F5EC", // Nane ogle
            "DFBBF6", "F7E4D1", "F1DBFF", "CCD4B0", // Gun batimi
            "D7CBFE", "FBF0FA", "EDC3FB", "B7DACA", // Alacakaranlik
            "EEF2FF", "AFE1D0", "EEF2FF", "DDCFFD", // Gece
        };

        /// <summary>PureTableHex'in kaynak alanlari (Field indeksi), ayni sirada.</summary>
        private static readonly int[] PureFieldTable = { 0, 7, 6, 9, 2, 5, 2, 5, 0, 7, 0, 9, 6, 7, 8, 9, 7, 9, 7, 10 };

        /// <summary>Acilis tablosu dolu mu (bos ise ilk cagrida hesaplanir).</summary>
        public static bool UsesStaticTable { get { return PureTableHex.Length == PureCount * HueCount && PureFieldTable.Length == PureCount * HueCount; } }

        /// <summary>Bir tema icin yesilimsi olmayan ama adacayina (Palette.Accent) yakin ton da elenir: CIE76 en az bu kadar.</summary>
        public const float MinFromSage = 20f;

        private static void EnsurePure()
        {
            if (PureHues != null) return;
            if (PureTableHex.Length == PureCount * HueCount && PureFieldTable.Length == PureCount * HueCount)
            {
                var t = new Color32[PureTableHex.Length];
                for (int i = 0; i < t.Length; i++)
                {
                    int v = System.Convert.ToInt32(PureTableHex[i], 16);
                    t[i] = new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
                }
                PureHues = t;
                PureFields = PureFieldTable;
                return;
            }
            int[] f;
            PureHues = ComputePureTable(out f);
            PureFields = f;
        }

        /// <summary>Saf tema tonlarinin uretim yontemi (O(n^4) secim; test ve tablo yenileme icin).</summary>
        public static Color32[] ComputePureTable(out int[] outFields)
        {
            var table = new Color32[PureCount * HueCount];
            var fields = new int[PureCount * HueCount];
            var cand = new System.Collections.Generic.List<Color32>(FieldCount * 3);
            var candField = new System.Collections.Generic.List<int>(FieldCount * 3);
            for (int p = 0; p < PureCount; p++)
            {
                ThemeData t = ThemeData.At(p);
                Bases(t);
                Color32 road = t.RoadPink;
                bool roadGreen = Greenish(road);
                cand.Clear();
                candField.Clear();
                for (int f = 0; f < FieldCount; f++)
                    for (int j = 0; j < LightLift.Length; j++)
                    {
                        Color32 c = Solve(road, Field(t, f), LightLift[j]);
                        if (ThemeRules.DeltaE(c, road) < MinFromRoad) continue;
                        if (ThemeRules.DeltaE(c, Palette.Accent) < MinFromSage) continue; // adacayi orani (tasarim turu 2: Sabah nane bandi)
                        bool dup = false;
                        for (int k = 0; k < cand.Count && !dup; k++) dup = cand[k].r == c.r && cand[k].g == c.g && cand[k].b == c.b;
                        if (dup) continue;
                        cand.Add(c);
                        candField.Add(f);
                    }
                int[] pick = Choose(cand, roadGreen ? 0 : 1);
                for (int i = 0; i < HueCount; i++)
                {
                    table[p * HueCount + i] = pick == null ? road : cand[pick[i]];
                    fields[p * HueCount + i] = pick == null ? 7 : candField[pick[i]];
                }
            }
            outFields = fields;
            return table;
        }

        /// <summary>
        /// Dort bantlik dongu secimi (tekrar serbest): once ardisik bant farkinin en kucugu (AdjacentEnough'a kadar), sonra
        /// farkli renk sayisi, sonra yine en kucuk ardisik fark. Yesilimsi ton en cok maxGreen bantta (adacayi orani; yesil
        /// yolda hic yok).
        /// </summary>
        private static int[] Choose(System.Collections.Generic.List<Color32> cand, int maxGreen)
        {
            int n = cand.Count;
            if (n == 0) return null;
            var d = new float[n * n];
            var green = new bool[n];
            for (int i = 0; i < n; i++)
            {
                green[i] = Greenish(cand[i]);
                for (int j = 0; j < n; j++) d[i * n + j] = ThemeRules.DeltaE(cand[i], cand[j]);
            }
            int[] best = null;
            float bestScore = float.NegativeInfinity;
            var q = new int[4];
            for (q[0] = 0; q[0] < n; q[0]++)
                for (q[1] = 0; q[1] < n; q[1]++)
                    for (q[2] = 0; q[2] < n; q[2]++)
                        for (q[3] = 0; q[3] < n; q[3]++)
                        {
                            int g = 0;
                            for (int i = 0; i < 4; i++) if (green[q[i]]) g++;
                            if (g > maxGreen) continue;
                            float adj = float.PositiveInfinity;
                            for (int i = 0; i < 4; i++) adj = Mathf.Min(adj, d[q[i] * n + q[(i + 1) % 4]]);
                            int distinct = 0;
                            for (int i = 0; i < 4; i++)
                            {
                                bool seen = false;
                                for (int j = 0; j < i && !seen; j++) seen = d[q[i] * n + q[j]] < SameColor;
                                if (!seen) distinct++;
                            }
                            float score = Mathf.Min(adj, AdjacentEnough) * 100f + distinct * 10f + adj * 0.01f;
                            if (score > bestScore)
                            {
                                bestScore = score;
                                best = (int[])q.Clone();
                            }
                        }
            return best;
        }

        /// <summary>Lab tonu yesilimsi mi (kroma &gt; 8, ton acisi 95..185 derece): adacayi ailesi.</summary>
        public static bool Greenish(Color32 c)
        {
            Vector3 l = Lab(c);
            float chroma = Mathf.Sqrt(l.y * l.y + l.z * l.z);
            float a = Mathf.Atan2(l.z, l.y) * Mathf.Rad2Deg;
            return chroma > 8f && a > 95f && a < 185f;
        }

        // t, ThemeData.Lerp(At(pair), At(pair + 1), mix) ise true (yol ve kaynak alanlarindan en kucuk kareler, kalan <= 1,5).
        private static bool FindBlend(ThemeData t, out int pair, out float mix)
        {
            for (int p = 0; p < PureCount; p++)
            {
                ThemeData a = ThemeData.At(p), b = ThemeData.At(p + 1);
                float num = 0f, den = 0f;
                Accumulate(a.RoadPink, b.RoadPink, t.RoadPink, ref num, ref den);
                for (int f = 0; f < FieldCount; f++) Accumulate(Field(a, f), Field(b, f), Field(t, f), ref num, ref den);
                float m = den > 0f ? Mathf.Clamp01(num / den) : 0f;
                bool ok = Near(a.RoadPink, b.RoadPink, t.RoadPink, m);
                for (int f = 0; f < FieldCount && ok; f++) ok = Near(Field(a, f), Field(b, f), Field(t, f), m);
                if (ok) { pair = p; mix = m; return true; }
            }
            pair = 0;
            mix = 0f;
            return false;
        }

        private static void Accumulate(Color32 a, Color32 b, Color32 x, ref float num, ref float den)
        {
            num += (x.r - a.r) * (b.r - a.r) + (x.g - a.g) * (b.g - a.g) + (x.b - a.b) * (b.b - a.b);
            den += (b.r - a.r) * (b.r - a.r) + (b.g - a.g) * (b.g - a.g) + (b.b - a.b) * (b.b - a.b);
        }

        private static bool Near(Color32 a, Color32 b, Color32 x, float m)
        {
            return Mathf.Abs(a.r + (b.r - a.r) * m - x.r) <= 1.5f && Mathf.Abs(a.g + (b.g - a.g) * m - x.g) <= 1.5f && Mathf.Abs(a.b + (b.b - a.b) * m - x.b) <= 1.5f;
        }

        // Ton karisiminin uygulandigi yol rengi ailesi (yuzey, kenar ve alt kesit slotlari: zemin, krem, kenar ve -%8 turevleri).
        // Her biri icin ara basamaklar "eskisinden kotu degil" kuralina uymali (ornegin Gun batimi koyu tahtasi ile Pufo farki).
        private static readonly Color32[] BaseBuf = new Color32[6];
        private static readonly float[] BaseLimits = new float[6 * 4]; // taban basina: engel, kontur, coin, Pufo alt siniri

        private static void Bases(ThemeData t)
        {
            BaseBuf[0] = t.RoadPink; BaseBuf[1] = t.RoadCream; BaseBuf[2] = t.RoadEdge;
            BaseBuf[3] = Darken(t.RoadPink); BaseBuf[4] = Darken(t.RoadCream); BaseBuf[5] = Darken(t.RoadEdge);
            float pinkObstacle = Mathf.Max(ThemeRules.MinObstacleContrast, Palette.ContrastRatio(Palette.ObstacleDark, t.RoadPink));
            for (int i = 0; i < BaseBuf.Length; i++)
            {
                Color32 b = BaseBuf[i];
                BaseLimits[i * 4 + 0] = Mathf.Min(Palette.ContrastRatio(Palette.ObstacleDark, b), pinkObstacle) - 1e-3f;
                BaseLimits[i * 4 + 1] = Mathf.Min(Palette.ContrastRatio(Palette.Ink, b), ThemeRules.MinOutlineContrast) - 1e-3f;
                BaseLimits[i * 4 + 2] = Mathf.Min(ThemeRules.DeltaE(Palette.CoinBody, b), ThemeRules.MinCoinDeltaE) - 0.2f;
                BaseLimits[i * 4 + 3] = Mathf.Min(ThemeRules.DeltaE(Palette.PufoBody, b), ThemeRules.MinPufoDeltaE) - 0.2f;
            }
        }

        private static Color32 Darken(Color32 c)
        {
            return new Color32(ToByte(c.r / 255f * 0.92f), ToByte(c.g / 255f * 0.92f), ToByte(c.b / 255f * 0.92f), 255);
        }

        /// <summary>
        /// Kaynak rengin tonu, yol parlakliginin lift ustunde (en az kaynak kadar), kurallari bozmayan en buyuk kromada
        /// (Bases(t) once cagrilmis olmali). Hicbiri gecmezse yol rengi (ton yok).
        /// </summary>
        private static Color32 Solve(Color32 road, Color32 source, float lift)
        {
            Vector3 r = Lab(road), s = Lab(source);
            float chroma = Mathf.Min(Mathf.Sqrt(s.y * s.y + s.z * s.z), MaxChroma);
            if (chroma < 4f) chroma = 0f; // gri kaynak: yalniz parlaklik
            float h = Mathf.Atan2(s.z, s.y);
            float l = Mathf.Max(r.x + lift, s.x);
            float obstacleFloor = Mathf.Max(ThemeRules.MinObstacleContrast, Palette.ContrastRatio(Palette.ObstacleDark, road) - 1e-3f);
            for (int k = 20; k >= 0; k--)
            {
                float c = chroma * k / 20f;
                Color32 rgb;
                if (!LabToRgb(new Vector3(l, c * Mathf.Cos(h), c * Mathf.Sin(h)), out rgb)) continue;
                if (SafeWithSteps(road, rgb, obstacleFloor)) return rgb;
            }
            return road;
        }

        /// <summary>
        /// Ton kurallara uyar ve her yol taban rengiyle (Bases) shader'in basamaklari (1/3, 2/3, 1; gamma uzayinda karisim)
        /// o tabanin eski ayrismasindan (ya da kural esiginden) kotu degil.
        /// </summary>
        public static bool SafeWithSteps(Color32 road, Color32 hue, float obstacleFloor)
        {
            if (!Safe(hue, obstacleFloor)) return false;
            for (int i = 0; i < BaseBuf.Length; i++)
            {
                Color32 b = BaseBuf[i];
                for (int s = 1; s <= (int)Steps; s++)
                {
                    float t = s / Steps;
                    Color32 m = new Color32(Mix(b.r, hue.r, t), Mix(b.g, hue.g, t), Mix(b.b, hue.b, t), 255);
                    if (Palette.ContrastRatio(Palette.ObstacleDark, m) < BaseLimits[i * 4 + 0]) return false;
                    if (Palette.ContrastRatio(Palette.Ink, m) < BaseLimits[i * 4 + 1]) return false;
                    if (ThemeRules.DeltaE(Palette.CoinBody, m) < BaseLimits[i * 4 + 2]) return false;
                    if (ThemeRules.DeltaE(Palette.PufoBody, m) < BaseLimits[i * 4 + 3]) return false;
                }
            }
            return true;
        }

        /// <summary>Okunabilirlik kurallari (tahsissiz): engel, kontur, coin, Pufo.</summary>
        public static bool Safe(Color32 c, float obstacleFloor)
        {
            return Palette.ContrastRatio(Palette.ObstacleDark, c) >= obstacleFloor
                   && Palette.ContrastRatio(Palette.Ink, c) >= ThemeRules.MinOutlineContrast
                   && ThemeRules.DeltaE(Palette.CoinBody, c) >= ThemeRules.MinCoinDeltaE
                   && ThemeRules.DeltaE(Palette.PufoBody, c) >= ThemeRules.MinPufoDeltaE;
        }

        private static readonly Color32[] Scratch = new Color32[HueCount];

        /// <summary>Temanin tonlarini ve sabitleri kuresel shader degiskenlerine yazar (tahsissiz; tema adiminda cagrilir).</summary>
        public static void Apply(ThemeData t)
        {
            Hues(t, Scratch);
            Shader.SetGlobalVector(Hue0, ToVector(Scratch[0]));
            Shader.SetGlobalVector(Hue1, ToVector(Scratch[1]));
            Shader.SetGlobalVector(Hue2, ToVector(Scratch[2]));
            Shader.SetGlobalVector(Hue3, ToVector(Scratch[3]));
            Shader.SetGlobalVector(TintId, new Vector4(FarStart, 1f / FarSpan, 1f / BandLength, 1f));
            Shader.SetGlobalVector(TintWId, new Vector4(SurfaceFar, EdgeNear, EdgeFar, UnderFar));
        }

        /// <summary>Ton kapali (test/karsilastirma: eski gorunum). Apply yeniden acar.</summary>
        public static void Disable()
        {
            Shader.SetGlobalVector(TintId, Vector4.zero);
        }

        /// <summary>Kose rengi gibi (gamma, 0..1; kose renkleri de donusturulmeden gider).</summary>
        public static Vector4 ToVector(Color32 c)
        {
            return new Vector4(c.r / 255f, c.g / 255f, c.b / 255f, 1f);
        }

        /// <summary>Bolge kodu ve goz uzakligina gore ham agirlik (shader ile ayni; basamaklamadan once).</summary>
        public static float Weight(byte code, float eyeDistance)
        {
            float far = Mathf.Clamp01((eyeDistance - FarStart) / FarSpan);
            switch (code)
            {
                case CodeSurface: return far * SurfaceFar;
                case CodeEdge: return Mathf.Lerp(EdgeNear, EdgeFar, far);
                case CodeUnder: return far * UnderFar;
                default: return 0f;
            }
        }

        /// <summary>Bant indeksi (0..3): dunya z'sinden.</summary>
        public static int Band(float worldZ)
        {
            int b = Mathf.FloorToInt(worldZ / BandLength) % HueCount;
            return b < 0 ? b + HueCount : b;
        }

        /// <summary>Basamakli agirlik (bayer 0..1 esigi): floor(w * Steps + bayer) / Steps, [0, w] icine kirpilmis degil, 0..1.</summary>
        public static float Quantize(float w, float bayer)
        {
            return Mathf.Clamp01(Mathf.Floor(w * Steps + bayer) / Steps);
        }

        /// <summary>Shader'in CPU esi: kose rengi + kod + uzaklik + dunya z + bayer esigi -&gt; boyanmis kose rengi (golgelemeden once).</summary>
        public static Color32 Evaluate(Color32 vertex, byte code, float eyeDistance, float worldZ, float bayer, Color32[] hues)
        {
            float w = Quantize(Weight(code, eyeDistance), bayer);
            if (w <= 0f) return new Color32(vertex.r, vertex.g, vertex.b, 255);
            Color32 h = hues[Band(worldZ)];
            return new Color32(Mix(vertex.r, h.r, w), Mix(vertex.g, h.g, w), Mix(vertex.b, h.b, w), 255);
        }

        private static byte Mix(byte a, byte b, float t)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(a + (b - a) * t), 0, 255);
        }

        // ---------------------------------------------------------------- Lab (sRGB, D65; ThemeRules.DeltaE ile ayni)

        public static Vector3 Lab(Color32 c)
        {
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        /// <summary>Lab -&gt; sRGB; gamut disindaysa false.</summary>
        public static bool LabToRgb(Vector3 lab, out Color32 rgb)
        {
            float fy = (lab.x + 16f) / 116f, fx = fy + lab.y / 500f, fz = fy - lab.z / 200f;
            float x = FInv(fx) * 0.95047f, y = FInv(fy), z = FInv(fz) * 1.08883f;
            float r = 3.2406f * x - 1.5372f * y - 0.4986f * z;
            float g = -0.9689f * x + 1.8758f * y + 0.0415f * z;
            float b = 0.0557f * x - 0.2040f * y + 1.0570f * z;
            rgb = new Color32(0, 0, 0, 255);
            float gr = Gam(r), gg = Gam(g), gb = Gam(b);
            if (gr < -0.002f || gr > 1.002f || gg < -0.002f || gg > 1.002f || gb < -0.002f || gb > 1.002f) return false;
            rgb = new Color32(ToByte(gr), ToByte(gg), ToByte(gb), 255);
            return true;
        }

        private static byte ToByte(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }

        private static float Lin(byte v)
        {
            float s = v / 255f;
            return s <= 0.04045f ? s / 12.92f : Mathf.Pow((s + 0.055f) / 1.055f, 2.4f);
        }

        private static float Gam(float v)
        {
            return v <= 0.0031308f ? 12.92f * v : 1.055f * Mathf.Pow(Mathf.Max(v, 0f), 1f / 2.4f) - 0.055f;
        }

        private static float F(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }

        private static float FInv(float t)
        {
            float t3 = t * t * t;
            return t3 > 0.008856f ? t3 : (t - 16f / 116f) / 7.787f;
        }
    }
}
