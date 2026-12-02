"""PixelifySans.ttf: Z ve E glifleri duzeltilir (menu basligi 'Zefi Skies' ve 'Exit' okunurlugu).

Neden: orijinal Z, 5x7 kafeste cizgisiz ('2' ile 2 piksel fark); orijinal E, kose kancalari yuzunden 'e'/'epsilon'
gibi okunuyor. Yeni kafesler (# = dolu piksel, ust satir ustte):
  Z: #####/....#/...#./..#../.#.../#..../#####
  E: #####/#..../#..../####./#..../#..../#####
Yalniz bu iki glifin dis cizgisi degisir (Z, E; aksanli bilesikler E/Z'yi kullandigi icin onlar da). Degisken yazi tipi
(wght) korunur; Z ve E'nin agirlik deltalari silinir (agirlik 700'de de ayni sekil). Orijinal: CREDITS.md'deki kaynak.

Kullanim: python scripts/patch-pixelify-glyphs.py <orijinal.ttf> <cikti.ttf>
Gerekli: fontTools (yerel kurulu; internetten paket indirilmez).
"""
import sys
from fontTools.ttLib import TTFont
from fontTools.pens.ttGlyphPen import TTGlyphPen

X0, PX = 60, 93                      # sol kenar, piksel genisligi (5 piksel = 465 -> sag kenar 525)
YS = [-12, 80, 172, 264, 355, 447, 539, 631]   # 7 piksel satiri alt-ust siniri (taban -12, tepe 631)

def rect(pen, c0, c1, r0, r1):
    """Piksel sutun c0..c1, satir r0..r1 (satir 0 = alt). TrueType dis cizgi: saat yonu."""
    x0, x1, y0, y1 = X0 + PX * c0, X0 + PX * c1, YS[r0], YS[r1 + 1]
    pen.moveTo((x0, y0)); pen.lineTo((x0, y1)); pen.lineTo((x1, y1)); pen.lineTo((x1, y0)); pen.closePath()

def glyph_from(rects):
    pen = TTGlyphPen(None)
    for r in rects:
        rect(pen, *r)
    return pen.glyph()

# (c0, c1, r0, r1): c1 dahil degil (sutun siniri), r1 dahil (satir)
Z = [(0, 5, 6, 6), (4, 5, 5, 5), (3, 4, 4, 4), (2, 3, 3, 3), (1, 2, 2, 2), (0, 1, 1, 1), (0, 5, 0, 0)]
E = [(0, 1, 0, 6), (1, 5, 6, 6), (1, 4, 3, 3), (1, 5, 0, 0)]

def main(src, dst):
    f = TTFont(src)
    glyf, gvar = f['glyf'], f['gvar']
    for name, rects in (('Z', Z), ('E', E)):
        g = glyph_from(rects)
        g.recalcBounds(glyf)
        glyf[name] = g
        gvar.variations[name] = []
        adv, _ = f['hmtx'][name]
        f['hmtx'][name] = (adv, g.xMin)
    f.save(dst)

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
