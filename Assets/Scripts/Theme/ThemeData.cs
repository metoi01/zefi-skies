using System.Collections.Generic;
using Bendrunner.Core.Visual;
using UnityEngine;

namespace Bendrunner.Theme
{
    /// <summary>
    /// Bir dunya temasinin renkleri (saf veri). Alan adlari Palette karsiliklariyla ayni. Engel, coin,
    /// guclendirici, Pufo ve HUD renkleri temada YOK: onlar her temada sabit (okunabilirlik capasi).
    /// Kurallar <see cref="ThemeRules"/>'ta ve her tema icin testli.
    /// </summary>
    public struct ThemeData
    {
        public string Name;
        public Color32 SkyTop, SkyMid, Horizon;
        public Color32 CloudLight, CloudBase, CloudMid, CloudShade;
        public Color32 RoadPink, RoadCream, RoadEdge;
        public Color32 IslandGrass, IslandSoil;

        /// <summary>0 "Sabah": mevcut palet (referans, degismez).</summary>
        public static readonly ThemeData Morning = new ThemeData
        {
            Name = "Sabah",
            SkyTop = Palette.SkyTop, SkyMid = Palette.SkyMid, Horizon = Palette.Horizon,
            CloudLight = Palette.CloudLight, CloudBase = Palette.CloudBase, CloudMid = Palette.CloudMid, CloudShade = Palette.CloudShade,
            RoadPink = Palette.RoadPink, RoadCream = Palette.RoadCream, RoadEdge = Palette.RoadEdge,
            IslandGrass = Palette.IslandGrass, IslandSoil = Palette.IslandSoil
        };

        // Sira: gok ust, orta, ufuk | bulut isik, taban, orta, golge | yol zemin, serit, kenar | ada cim, toprak.
        private static readonly ThemeData[] Themes =
        {
            Morning,
            Hex("Nane öğle",
                "#A8E3D2", "#CDEFE3", "#FFE0CC",
                "#FFFFF6", "#F0F8F0", "#DCEDE4", "#B8D8CC",
                "#C6EBD8", "#FFF4E4", "#8FCDB4",
                "#B9E6A6", "#E3C3A2"),
            Hex("Gün batımı",
                "#C9A6E0", "#F7A8B8", "#FFC49A",
                "#FFF6EE", "#FFE4E0", "#F6CCD6", "#D6A8C8",
                "#F6B4D2", "#FFE2C6", "#E8889E",
                "#C9D69E", "#DBA48E"),
            Hex("Alacakaranlık",
                "#5F63AE", "#9C93D3", "#E3B5D6",
                "#F2E6F6", "#DCCDEB", "#C2B2DE", "#9C8FC8",
                "#EBC6DE", "#FBF0FA", "#C29AD0",
                "#9ECDB8", "#B59CBC"),
            Hex("Gece",
                "#2E3A6B", "#4B4F8F", "#9C93CE",
                "#8A97C2", "#66749F", "#57648F", "#485480",
                "#C4D6F2", "#EEF2FF", "#8EA5D6",
                "#7FAF9F", "#8A7EA8")
        };

        /// <summary>Tum temalar, oyun sirasinda. Ilk tur Sabah ile baslar, sondan sonra basa doner.</summary>
        public static IReadOnlyList<ThemeData> All { get { return Themes; } }

        public static int Count { get { return Themes.Length; } }

        /// <summary>Dongusel indeks: negatif ve tasan degerler de gecerli.</summary>
        public static ThemeData At(int index)
        {
            int n = Themes.Length;
            return Themes[((index % n) + n) % n];
        }

        public static ThemeData Hex(string name,
            string skyTop, string skyMid, string horizon,
            string cloudLight, string cloudBase, string cloudMid, string cloudShade,
            string roadPink, string roadCream, string roadEdge,
            string islandGrass, string islandSoil)
        {
            return new ThemeData
            {
                Name = name,
                SkyTop = Palette.FromHex(skyTop), SkyMid = Palette.FromHex(skyMid), Horizon = Palette.FromHex(horizon),
                CloudLight = Palette.FromHex(cloudLight), CloudBase = Palette.FromHex(cloudBase),
                CloudMid = Palette.FromHex(cloudMid), CloudShade = Palette.FromHex(cloudShade),
                RoadPink = Palette.FromHex(roadPink), RoadCream = Palette.FromHex(roadCream), RoadEdge = Palette.FromHex(roadEdge),
                IslandGrass = Palette.FromHex(islandGrass), IslandSoil = Palette.FromHex(islandSoil)
            };
        }

        /// <summary>Iki tema arasi kanal kanal karisim (t 0..1). Ad: t &lt; 0,5 ise a, degilse b.</summary>
        public static ThemeData Lerp(ThemeData a, ThemeData b, float t)
        {
            t = Mathf.Clamp01(t);
            return new ThemeData
            {
                Name = t < 0.5f ? a.Name : b.Name,
                SkyTop = Mix(a.SkyTop, b.SkyTop, t), SkyMid = Mix(a.SkyMid, b.SkyMid, t), Horizon = Mix(a.Horizon, b.Horizon, t),
                CloudLight = Mix(a.CloudLight, b.CloudLight, t), CloudBase = Mix(a.CloudBase, b.CloudBase, t),
                CloudMid = Mix(a.CloudMid, b.CloudMid, t), CloudShade = Mix(a.CloudShade, b.CloudShade, t),
                RoadPink = Mix(a.RoadPink, b.RoadPink, t), RoadCream = Mix(a.RoadCream, b.RoadCream, t), RoadEdge = Mix(a.RoadEdge, b.RoadEdge, t),
                IslandGrass = Mix(a.IslandGrass, b.IslandGrass, t), IslandSoil = Mix(a.IslandSoil, b.IslandSoil, t)
            };
        }

        private static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, t)),
                255);
        }
    }
}
