using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.UI
{
    /// <summary>
    /// Pixelify Sans yamasi (scripts/patch-pixelify-glyphs.py): menu basligi "Zefi Skies" ve "Exit" okunurlugu.
    /// Orijinal Z, 5x7 kafeste 2 rakamindan yalniz 2 piksel ayriliyordu (capraz yok); orijinal E kose kancalariyla
    /// epsilon gibi okunuyordu. Test, gonderilen TTF'nin glyf tablosunu okur (kucuk TrueType okuyucu), glifi 5x7 piksel
    /// kafesine ornekler (hucre merkezi, sifir-olmayan sarma) ve kafesleri karsilastirir. Yalniz dogru-cizgi (on-curve) glifler.
    /// </summary>
    public class FontGlyphTests
    {
        private const string FontPath = "Fonts/Resources/PixelifySans.ttf";
        // Izgara: sol kenar 60, piksel 93 (5 piksel -> 525); taban -12, tepe 631 (7 satir).
        private const float X0 = 60f, PxW = 93f, Y0 = -12f, PxH = 643f / 7f;

        private static byte[] _data;
        private static readonly Dictionary<string, int> Tables = new Dictionary<string, int>();

        [OneTimeSetUp]
        public void Load()
        {
            _data = File.ReadAllBytes(Path.Combine(Application.dataPath, FontPath));
            Tables.Clear();
            int n = U16(4);
            for (int i = 0; i < n; i++)
            {
                int rec = 12 + 16 * i;
                Tables[System.Text.Encoding.ASCII.GetString(_data, rec, 4)] = (int)U32(rec + 8);
            }
        }

        private static int U16(int o) { return (_data[o] << 8) | _data[o + 1]; }
        private static short S16(int o) { return (short)U16(o); }
        private static uint U32(int o) { return ((uint)_data[o] << 24) | ((uint)_data[o + 1] << 16) | ((uint)_data[o + 2] << 8) | _data[o + 3]; }

        private static int GlyphId(char c)
        {
            int cm = Tables["cmap"];
            int n = U16(cm + 2);
            for (int i = 0; i < n; i++)
            {
                int plat = U16(cm + 4 + 8 * i), enc = U16(cm + 6 + 8 * i);
                if (!(plat == 3 && enc == 1) && plat != 0) continue;
                int sub = cm + (int)U32(cm + 8 + 8 * i);
                if (U16(sub) != 4) continue;
                int segX2 = U16(sub + 6);
                int endO = sub + 14, startO = endO + segX2 + 2, deltaO = startO + segX2, rangeO = deltaO + segX2;
                for (int s = 0; s < segX2 / 2; s++)
                {
                    int end = U16(endO + 2 * s), start = U16(startO + 2 * s);
                    if (c < start || c > end) continue;
                    int delta = S16(deltaO + 2 * s), range = U16(rangeO + 2 * s);
                    if (range == 0) return (c + delta) & 0xFFFF;
                    int g = U16(rangeO + 2 * s + range + 2 * (c - start));
                    return g == 0 ? 0 : (g + delta) & 0xFFFF;
                }
            }
            return 0;
        }

        /// <summary>Glifin kapali cizgileri (yalniz dogru cizgi: tum noktalar on-curve olmali).</summary>
        private static List<List<Vector2>> Contours(char c)
        {
            int gid = GlyphId(c);
            Assert.Greater(gid, 0, "glif yok: " + c);
            int locFormat = S16(Tables["head"] + 50);
            int loca = Tables["loca"];
            int o0 = locFormat == 0 ? U16(loca + 2 * gid) * 2 : (int)U32(loca + 4 * gid);
            int g = Tables["glyf"] + o0;
            int nc = S16(g);
            Assert.Greater(nc, 0, "basit glif bekleniyordu: " + c);
            int p = g + 10;
            var ends = new int[nc];
            for (int i = 0; i < nc; i++) { ends[i] = U16(p); p += 2; }
            int npts = ends[nc - 1] + 1;
            p += 2 + U16(p);
            var flags = new byte[npts];
            for (int i = 0; i < npts;)
            {
                byte f = _data[p++];
                flags[i++] = f;
                if ((f & 8) != 0) { int rep = _data[p++]; while (rep-- > 0) flags[i++] = f; }
            }
            var xs = new int[npts]; var ys = new int[npts];
            int v = 0;
            for (int i = 0; i < npts; i++)
            {
                byte f = flags[i];
                if ((f & 2) != 0) { int d = _data[p++]; v += (f & 16) != 0 ? d : -d; }
                else if ((f & 16) == 0) { v += S16(p); p += 2; }
                xs[i] = v;
            }
            v = 0;
            for (int i = 0; i < npts; i++)
            {
                byte f = flags[i];
                if ((f & 4) != 0) { int d = _data[p++]; v += (f & 32) != 0 ? d : -d; }
                else if ((f & 32) == 0) { v += S16(p); p += 2; }
                ys[i] = v;
            }
            var res = new List<List<Vector2>>();
            int start = 0;
            for (int ci = 0; ci < nc; ci++)
            {
                var poly = new List<Vector2>();
                for (int i = start; i <= ends[ci]; i++)
                {
                    Assert.IsTrue((flags[i] & 1) != 0, c + ": egri (off-curve) nokta var, kafes ornekleme dogru cizgi ister");
                    poly.Add(new Vector2(xs[i], ys[i]));
                }
                res.Add(poly);
                start = ends[ci] + 1;
            }
            return res;
        }

        private static bool Inside(List<List<Vector2>> contours, Vector2 pt)
        {
            int winding = 0;
            foreach (var poly in contours)
            {
                for (int i = 0; i < poly.Count; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                    if ((a.y <= pt.y) == (b.y <= pt.y)) continue;
                    float t = (pt.y - a.y) / (b.y - a.y);
                    if (a.x + t * (b.x - a.x) > pt.x) winding += b.y > a.y ? 1 : -1;
                }
            }
            return winding != 0;
        }

        /// <summary>5x7 kafes, satirlar ustten alta ('#' dolu).</summary>
        private static string[] Grid(char c)
        {
            var cs = Contours(c);
            var rows = new string[7];
            for (int r = 0; r < 7; r++)
            {
                var sb = new System.Text.StringBuilder();
                for (int col = 0; col < 5; col++)
                {
                    var pt = new Vector2(X0 + PxW * (col + 0.5f), Y0 + PxH * (6 - r + 0.5f));
                    sb.Append(Inside(cs, pt) ? '#' : '.');
                }
                rows[r] = sb.ToString();
            }
            return rows;
        }

        private static int Diff(string[] a, string[] b)
        {
            int d = 0;
            for (int r = 0; r < 7; r++) for (int c = 0; c < 5; c++) if (a[r][c] != b[r][c]) d++;
            return d;
        }

        private static string Show(string[] g) { return "\n" + string.Join("\n", g); }

        private static readonly string[] CageZ = { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" };
        private static readonly string[] CageE = { "#####", "#....", "#....", "####.", "#....", "#....", "#####" };

        [Test]
        public void Z_Glifi_CaprazliKafes()
        {
            string[] z = Grid('Z');
            Assert.AreEqual(0, Diff(z, CageZ), "Z kafesi beklenenden farkli:" + Show(z));
        }

        [Test]
        public void Z_ile_Iki_EnAz6PikselFarkli()
        {
            string[] z = Grid('Z'), two = Grid('2');
            TestContext.WriteLine("Z/2 piksel farki: " + Diff(z, two) + Show(z) + Show(two));
            Assert.GreaterOrEqual(Diff(z, two), 6, "Z, 2 rakamina cok benziyor");
        }

        [Test]
        public void E_Glifi_KesintisizSolSutunVeUcDuzCubuk_KancaliDegil()
        {
            string[] e = Grid('E');
            Assert.AreEqual(0, Diff(e, CageE), "E kafesi beklenenden farkli:" + Show(e));
            // Kancali (epsilon benzeri) biçimden ayrim: ust ve alt cubuk 5 piksel, sol sutun 7 piksel.
            Assert.AreEqual("#####", e[0]);
            Assert.AreEqual("#####", e[6]);
            for (int r = 0; r < 7; r++) Assert.AreEqual('#', e[r][0], "sol sutun kesintisiz olmali (satir " + r + ")");
        }

        [Test]
        public void BaslikHarfleri_BirbirindenAyirtEdilir()
        {
            Assert.GreaterOrEqual(Diff(Grid('E'), Grid('F')), 5, "E ile F karisiyor");
            Assert.GreaterOrEqual(Diff(Grid('Z'), Grid('S')), 6, "Z ile S karisiyor");
            Assert.GreaterOrEqual(Diff(Grid('E'), Grid('3')), 5, "E ile 3 (ters epsilon) karisiyor");
        }
    }
}
