using UnityEngine;

namespace Bendrunner.World
{
    /// <summary>
    /// Dunya temasi icin kose rengi esleme (saf). Yol ve adalar koseye renkli oldugu icin tema degisimi
    /// malzemeye degil, paylasilan mesh'in kose renklerine yazilir: ozgun renk from[j] ise to[j] olur,
    /// listede olmayan renk (agac-topu vurgusu vb.) aynen kalir.
    /// </summary>
    public static class WorldRecolor
    {
        public static void Map(Color32[] original, Color32[] from, Color32[] to, Color32[] result)
        {
            for (int i = 0; i < original.Length; i++)
            {
                Color32 c = original[i];
                for (int j = 0; j < from.Length; j++)
                {
                    Color32 f = from[j];
                    if (c.r == f.r && c.g == f.g && c.b == f.b)
                    {
                        c = new Color32(to[j].r, to[j].g, to[j].b, c.a);
                        break;
                    }
                }
                result[i] = c;
            }
        }
    }
}
