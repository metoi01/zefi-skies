using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Sky
{
    /// <summary>
    /// 256x256 bulut atlasini KODLA uretir (sanat yonu 5.1). 8 sekil, 2 sutun x 4 satir, hucre 128x64.
    /// Siluet yuvarlak loblarin birlesimi, altta duz taban; 4 tonlu kademe (isik / taban / orta / golge),
    /// tonlar arasi 4x4 Bayer dither, KONTUR YOK. Ayni tohum ayni atlas.
    /// Saf kisim (ton haritasi) Unity nesnesi gerektirmez; dokuya cevirme ayri.
    /// </summary>
    /// <summary>Bulutun 4 tonu (tema katmani). Varsayilan = sabah paleti.</summary>
    public struct CloudTones
    {
        public Color32 Light, Base, Mid, Shade;

        public CloudTones(Color32 light, Color32 baseTone, Color32 mid, Color32 shade)
        {
            Light = light; Base = baseTone; Mid = mid; Shade = shade;
        }

        public static CloudTones Default
        {
            get { return new CloudTones(Palette.CloudLight, Palette.CloudBase, Palette.CloudMid, Palette.CloudShade); }
        }

        public bool SameAs(CloudTones o)
        {
            return Eq(Light, o.Light) && Eq(Base, o.Base) && Eq(Mid, o.Mid) && Eq(Shade, o.Shade);
        }

        private static bool Eq(Color32 a, Color32 b) { return a.r == b.r && a.g == b.g && a.b == b.b; }
    }

    public static class CloudAtlas
    {
        public const int Size = 256;
        public const int CellW = 128;
        public const int CellH = 64;
        public const int Cols = Size / CellW;
        public const int Rows = Size / CellH;
        public const int ShapeCount = Cols * Rows; // 8
        public const int DefaultSeed = 1129;

        public const byte ToneNone = 0;
        public const byte ToneLight = 1;
        public const byte ToneBase = 2;
        public const byte ToneMid = 3;
        public const byte ToneShade = 4;

        /// <summary>Sekil indeksleri: 0-2 yuvarlak kume, 3-4 uzun yatay, 5-6 cok loblu, 7 minik.</summary>
        public const int ShapeLongA = 3;
        public const int ShapeLongB = 4;
        public const int ShapeTiny = 7;

        // Hucrede alt boslugu: siluet bu satirin altinda kesilir (duz taban).
        private const int FloorY = 4;

        // Bayer 4x4 (0..15).
        private static readonly byte[] Bayer =
        {
            0, 8, 2, 10,
            12, 4, 14, 6,
            3, 11, 1, 9,
            15, 7, 13, 5
        };

        // Her lob: cx, cy, rx, ry (hucre pikseli, y yukari). Daireler rx==ry.
        private static readonly float[][][] Lobes =
        {
            // 0: yuvarlak kume A
            new[] { L(64, 28, 22), L(38, 20, 15), L(90, 22, 17), L(54, 41, 12), E(62, 11, 45, 7) },
            // 1: yuvarlak kume B (iki ana lob, kabarik tepe)
            new[] { L(50, 26, 20), L(80, 24, 17), L(66, 40, 15), L(28, 17, 12), L(102, 16, 11), E(64, 11, 46, 7) },
            // 2: yuvarlak kume C (genis, uc lob)
            new[] { L(30, 20, 16), L(60, 27, 21), L(94, 22, 18), L(113, 15, 9), E(66, 11, 50, 7) },
            // 3: uzun yatay A
            new[] { E(26, 13, 14, 9), E(50, 15, 18, 12), E(78, 14, 20, 11), E(104, 12, 14, 8) },
            // 4: uzun yatay B
            new[] { E(36, 12, 26, 8), E(74, 14, 32, 11), E(104, 10, 18, 6) },
            // 5: cok loblu A
            new[] { L(20, 17, 12), L(42, 27, 15), L(66, 36, 15), L(90, 28, 16), L(110, 17, 12), L(66, 21, 17), E(66, 11, 52, 7) },
            // 6: cok loblu B
            new[] { L(28, 21, 13), L(50, 32, 15), L(76, 30, 17), L(100, 22, 13), L(64, 17, 15), L(40, 46, 9), L(112, 13, 8), E(66, 11, 50, 7) },
            // 7: minik tek lob
            new[] { E(64, 13, 15, 9) }
        };

        private static float[] L(float cx, float cy, float r)
        {
            return new[] { cx, cy, r, r };
        }

        private static float[] E(float cx, float cy, float rx, float ry)
        {
            return new[] { cx, cy, rx, ry };
        }

        /// <summary>Uzak katman sis bulutlari: yalniz taban + orta ton (dusuk kontrast). Sekil 3, 4, 7.</summary>
        public static bool IsFogShape(int shape)
        {
            return shape == ShapeLongA || shape == ShapeLongB || shape == ShapeTiny;
        }

        /// <summary>Sekil hucresinin piksel dikdortgeni (y asagidan yukari).</summary>
        public static RectInt ShapeRect(int shape)
        {
            if (shape < 0 || shape >= ShapeCount)
                throw new System.ArgumentOutOfRangeException(nameof(shape));
            return new RectInt((shape % Cols) * CellW, (shape / Cols) * CellH, CellW, CellH);
        }

        private static Vector4[] _extents;

        /// <summary>
        /// Sekil siluetinin sikica sinir kutusu, hucrenin kesri olarak (x0, x1, y0, y1; y asagidan yukari). Yerlesim
        /// (CloudSim) bulutun gercek ayak izini buradan alir: hucrenin bos kenar payi bulutu "buyuk" saymasin.
        /// Ton haritasindan bir kez hesaplanir (DefaultSeed); Unity nesnesi gerektirmez.
        /// </summary>
        public static Vector4 ShapeExtent(int shape)
        {
            if (shape < 0 || shape >= ShapeCount)
                throw new System.ArgumentOutOfRangeException(nameof(shape));
            if (_extents == null)
            {
                byte[] map = BuildToneMap(DefaultSeed);
                var ex = new Vector4[ShapeCount];
                for (int s = 0; s < ShapeCount; s++)
                {
                    RectInt r = ShapeRect(s);
                    int x0 = CellW, x1 = -1, y0 = CellH, y1 = -1;
                    for (int y = 0; y < CellH; y++)
                        for (int x = 0; x < CellW; x++)
                        {
                            if (map[(r.y + y) * Size + r.x + x] == ToneNone) continue;
                            if (x < x0) x0 = x;
                            if (x > x1) x1 = x;
                            if (y < y0) y0 = y;
                            if (y > y1) y1 = y;
                        }
                    ex[s] = new Vector4(x0 / (float)CellW, (x1 + 1) / (float)CellW, y0 / (float)CellH, (y1 + 1) / (float)CellH);
                }
                _extents = ex;
            }
            return _extents[shape];
        }

        /// <summary>Sekil hucresinin UV dikdortgeni (0..1).</summary>
        public static Rect ShapeUv(int shape)
        {
            RectInt r = ShapeRect(shape);
            return new Rect(r.x / (float)Size, r.y / (float)Size, r.width / (float)Size, r.height / (float)Size);
        }

        /// <summary>256*256 ton haritasi (satir-oncelikli, y=0 alt). 0 = bos, 1..4 = ton.</summary>
        public static byte[] BuildToneMap(int seed)
        {
            var map = new byte[Size * Size];
            for (int shape = 0; shape < ShapeCount; shape++)
                BuildShape(map, shape, seed);
            return map;
        }

        private static void BuildShape(byte[] map, int shape, int seed)
        {
            RectInt cell = ShapeRect(shape);
            var rng = new SkyRng(seed * 31 + shape * 7919 + 17);

            float[][] src = Lobes[shape];
            var lobes = new float[src.Length][];
            for (int i = 0; i < src.Length; i++)
            {
                // +-1,5 piksel kayma, +-%6 yaricap: tohuma bagli ama biçimi bozmayan sapma.
                float s = 1f + rng.Range(-0.06f, 0.06f);
                lobes[i] = new[]
                {
                    src[i][0] + rng.Range(-1.5f, 1.5f),
                    src[i][1] + rng.Range(-1.5f, 1.5f),
                    src[i][2] * s,
                    src[i][3] * s
                };
            }

            var solid = new bool[CellW * CellH];

            for (int y = FloorY; y < CellH; y++)
            {
                for (int x = 0; x < CellW; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    for (int i = 0; i < lobes.Length; i++)
                    {
                        float dx = (px - lobes[i][0]) / lobes[i][2];
                        float dy = (py - lobes[i][1]) / lobes[i][3];
                        if (dx * dx + dy * dy > 1f) continue;
                        solid[y * CellW + x] = true;
                        break;
                    }
                }
            }

            // Dikey kapama: sutunda 8 pikselden dar bosluklar kapatilir (lob vadilerinde yuzen parca ve
            // ince dikey yarik kalmasin).
            for (int x = 0; x < CellW; x++)
            {
                int lastSolid = -1;
                for (int y = 0; y < CellH; y++)
                {
                    if (!solid[y * CellW + x]) continue;
                    if (lastSolid >= 0 && y - lastSolid > 1 && y - lastSolid <= 9)
                        for (int g = lastSolid + 1; g < y; g++) solid[g * CellW + x] = true;
                    lastSolid = y;
                }
            }

            bool fog = IsFogShape(shape);

            // Ton bantlari sekil boyunca ayni yukseklikte (sutun boyundan bagimsiz): vadi sutunlarinda
            // dikey cizgi artefakti olmasin. Bant kalinliklari en uzun sutunun kesri.
            int maxRun = 1;
            for (int x = 0; x < CellW; x++)
            {
                int run = 0;
                for (int y = 0; y < CellH; y++)
                {
                    run = solid[y * CellW + x] ? run + 1 : 0;
                    if (run > maxRun) maxRun = run;
                }
            }
            float shadeEnd = 0.13f * maxRun;
            float midEnd = 0.32f * maxRun;

            for (int x = 0; x < CellW; x++)
            {
                int y = 0;
                while (y < CellH)
                {
                    if (!solid[y * CellW + x]) { y++; continue; }
                    int runStart = y;
                    while (y < CellH && solid[y * CellW + x]) y++;
                    int runEnd = y - 1; // dahil

                    for (int yy = runStart; yy <= runEnd; yy++)
                    {
                        int up = runEnd - yy;
                        int down = yy - runStart;
                        float b = (Bayer[(yy & 3) * 4 + (x & 3)] + 0.5f) / 16f;

                        byte tone;
                        if (up == 0 || (up == 1 && b < 0.5f))
                        {
                            tone = ToneLight;
                        }
                        else
                        {
                            // 4x4 Bayer: bant sinirlarinda +-1,5 piksel dither.
                            float d = down + 0.5f + (b - 0.5f) * 3f;
                            tone = d >= midEnd ? ToneBase : (d >= shadeEnd ? ToneMid : ToneShade);
                        }

                        if (fog)
                        {
                            if (tone == ToneLight) tone = ToneBase;
                            else if (tone == ToneShade) tone = ToneMid;
                        }

                        map[(cell.y + yy) * Size + cell.x + x] = tone;
                    }
                }
            }
        }

        /// <summary>Tonun rengi. fever01 0 = normal palet, 1 = sicak palet (taban = Palette.FeverCloud, digerleri ayni oranla).</summary>
        public static Color32 ToneColor(byte tone, float fever01)
        {
            return ToneColor(tone, fever01, CloudTones.Default);
        }

        /// <summary>Tema tonlariyla ton rengi: tema once, Fever (sicak palet) onun uzerine karisir.</summary>
        public static Color32 ToneColor(byte tone, float fever01, CloudTones tones)
        {
            Color32 normal = NormalTone(tone, tones);
            if (tone == ToneNone) return normal;
            if (fever01 <= 0f) return normal;

            Color32 hot = HotTone(tone, normal, tones);
            float k = Mathf.Clamp01(fever01);
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(normal.r, hot.r, k)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(normal.g, hot.g, k)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(normal.b, hot.b, k)),
                255);
        }

        /// <summary>
        /// Sicak palet: taban = FeverCloud; isik krem-beyaza, orta tabana oranla, golge ise tabana oranlanip
        /// FeverSkyTop'a dogru ilimlastirilir (gri-mor yerine sicak gul-seftali golge).
        /// </summary>
        private static Color32 HotTone(byte tone, Color32 normal, CloudTones tones)
        {
            Color32 baseN = tones.Base;
            Color32 baseF = Palette.FeverCloud;
            var scaled = new Color32(
                Scale(baseF.r, normal.r, baseN.r),
                Scale(baseF.g, normal.g, baseN.g),
                Scale(baseF.b, normal.b, baseN.b),
                255);
            switch (tone)
            {
                case ToneLight: return Mix(baseF, Palette.CloudLight, 0.7f); // sicak isik temadan bagimsiz (gece temasinda mavi kenar olmasin)
                case ToneShade:
                    Color32 warm = new Color32(
                        (byte)(Palette.FeverSkyTop.r * 0.88f),
                        (byte)(Palette.FeverSkyTop.g * 0.88f),
                        (byte)(Palette.FeverSkyTop.b * 0.88f), 255);
                    return Mix(scaled, warm, 0.5f);
                default: return scaled;
            }
        }

        private static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, t)),
                255);
        }

        private static byte Scale(byte feverBase, byte tone, byte normalBase)
        {
            return (byte)Mathf.Min(255, Mathf.RoundToInt(feverBase * (tone / (float)Mathf.Max(1, (int)normalBase))));
        }

        private static Color32 NormalTone(byte tone, CloudTones tones)
        {
            switch (tone)
            {
                case ToneLight: return tones.Light;
                case ToneBase: return tones.Base;
                case ToneMid: return tones.Mid;
                case ToneShade: return tones.Shade;
                default: return new Color32(0, 0, 0, 0);
            }
        }

        /// <summary>Ton haritasini renk dizisine cevirir (5 girisli arama tablosu; yeniden kullanilir tampon).</summary>
        public static Color32[] ToColors(byte[] map, float fever01, Color32[] buffer = null)
        {
            return ToColors(map, fever01, CloudTones.Default, buffer);
        }

        public static Color32[] ToColors(byte[] map, float fever01, CloudTones tones, Color32[] buffer = null)
        {
            if (buffer == null || buffer.Length != map.Length) buffer = new Color32[map.Length];
            var lut = new Color32[5];
            for (byte t = 0; t < 5; t++) lut[t] = ToneColor(t, fever01, tones);
            for (int i = 0; i < map.Length; i++) buffer[i] = lut[map[i]];
            return buffer;
        }

        /// <summary>Atlas dokusu: RGBA32, mip yok, Point filtre, Clamp.</summary>
        public static Texture2D CreateTexture(byte[] map, float fever01)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "CloudAtlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(ToColors(map, fever01));
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Var olan dokuyu yeni Fever karisimiyla yeniden boyar (yeni nesne olusturmaz).</summary>
        public static void Refresh(Texture2D tex, byte[] map, float fever01, ref Color32[] buffer)
        {
            Refresh(tex, map, fever01, CloudTones.Default, ref buffer);
        }

        /// <summary>Tema tonlariyla yeniden boyar (yeni nesne olusturmaz).</summary>
        public static void Refresh(Texture2D tex, byte[] map, float fever01, CloudTones tones, ref Color32[] buffer)
        {
            buffer = ToColors(map, fever01, tones, buffer);
            tex.SetPixels32(buffer);
            tex.Apply(false, false);
        }
    }
}
