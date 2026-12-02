using System;

namespace Bendrunner.Core.Chunks
{
    /// <summary>Carpisma sonucu (bolum 3B).</summary>
    public enum StrikeResult
    {
        /// <summary>Game over.</summary>
        Crash = 0,

        /// <summary>Sersemleme (ikinci sans).</summary>
        Stumble = 1,

        /// <summary>Shield yuttu (ShieldBlocked); sayilmaz.</summary>
        Absorbed = 2
    }

    /// <summary>Carpisma ani olculeri (dunya koordinati, metre). Unity'ye bagli degil.</summary>
    public struct StrikeInput
    {
        /// <summary>Oyuncunun onceki karedeki z'si (prevPos.z).</summary>
        public float PrevZ;

        /// <summary>Oyuncunun simdiki x'i ve y'si.</summary>
        public float PlayerX;
        public float PlayerY;

        /// <summary>Oyuncu yaricapi r.</summary>
        public float Radius;

        /// <summary>Engel kutusu: on yuz z'si (box.zMin), merkez x'i (ox), yarim genisligi (halfW).</summary>
        public float BoxZMin;
        public float BoxCenterX;
        public float BoxHalfWidth;

        public ObstacleKind Kind;
        public byte Flags;

        public bool ShieldActive;

        /// <summary>Oyuncunun onceki karedeki AYAK yuksekligi (dunya y; sahne tabanina gore, BoxYMax ile ayni eksen).</summary>
        public float PrevY;

        /// <summary>Engel kutusunun ust yuzu (box.yMax, dunya y). 0 ya da alti: bilinmiyor, ustten giris sinifi uygulanmaz.</summary>
        public float BoxYMax;
    }

    /// <summary>
    /// Saf carpisma siniflandirici (bolum 3B tablosu, sirasiyla):
    ///  1. Shield acik: her tur -&gt; Absorbed.
    ///  2. Gap dususu (y &lt; -0,3) -&gt; Stumble.
    ///  3. Drop (gokten; tur Drop ya da Telegraphed) -&gt; Stumble (her zaman).
    ///  3b. Ustten giris (BoxYMax &gt; 0 ve PrevY &gt;= BoxYMax - 0,1): dusen oyuncu engelin (Block, vagon) ustune indi -&gt; Stumble
    ///     (guvenlik agi; composer bunu zaten engeller). Vagon yan yuzune yerden giris 4. satirdir (Stumble).
    ///     ISTISNA: Wagon'a ustten temas guverte yuzeyidir; cagiran <see cref="IsDeckSurfaceContact"/> ile Classify'dan
    ///     once ayiklar (temas yok sayilir).
    ///  4. Yandan giris (prevZ + r &gt; zMin + 0,05) -&gt; Stumble; MovingBlock oyuncuya kayarken yandan temas da budur
    ///     (onden temas 5. satira duser).
    ///  5. Onden giris: yanal ortusme ov = (halfW + r) - |px - ox| &gt;= 0,6 -&gt; Crash; degilse kose siyirma -&gt; Stumble.
    /// Ikinci sersemleme (Caught) karari cagirana aittir (toparlanma durumu).
    /// </summary>
    public static class StrikeClassifier
    {
        public static StrikeResult Classify(StrikeInput s)
        {
            if (s.ShieldActive) return StrikeResult.Absorbed;
            if (IsGapFall(s.PlayerY)) return StrikeResult.Stumble;
            if (s.Kind == ObstacleKind.Drop || (s.Flags & ObstacleFlags.Telegraphed) != 0) return StrikeResult.Stumble;
            if (EnteredFromTop(s.PrevY, s.BoxYMax)) return StrikeResult.Stumble;
            // Yandan giris -> Stumble. Tasarimdaki "MovingBlock oyuncuya kayarsa (yanal hiz > 0 ve yandan temas)" satiri
            // da budur; kayan bloga onden carpma tabloya gore (Crash ya da kose siyirma) siniflanir.
            if (!EnteredFromFront(s.PrevZ, s.Radius, s.BoxZMin)) return StrikeResult.Stumble;
            return LateralOverlap(s.PlayerX, s.Radius, s.BoxCenterX, s.BoxHalfWidth) >= PassabilityTuning.CrashOverlapMeters
                ? StrikeResult.Crash
                : StrikeResult.Stumble;
        }

        /// <summary>Gap dususu: y &lt; GapFallY (-0,3).</summary>
        public static bool IsGapFall(float playerY)
        {
            return playerY < PassabilityTuning.GapFallY;
        }

        /// <summary>Onden girdi: prevZ + r &lt;= zMin + FrontEntryTolerance (0,05).</summary>
        public static bool EnteredFromFront(float prevZ, float radius, float boxZMin)
        {
            return prevZ + radius <= boxZMin + PassabilityTuning.FrontEntryTolerance;
        }

        /// <summary>Ustten girdi: boxYMax &gt; 0 ve prevY &gt;= boxYMax - TopEntryTolerance (0,1).</summary>
        public static bool EnteredFromTop(float prevY, float boxYMax)
        {
            return boxYMax > 0f && prevY >= boxYMax - PassabilityTuning.TopEntryTolerance;
        }

        /// <summary>
        /// Vagon guvertesine ustten temas: tur Wagon ve ustten giris (<see cref="EnteredFromTop"/>) ise temas
        /// YUZEYDIR, carpma degil: cagiran (CollisionDetection) bu temasi siniflamadan yok sayar (Stumble yok, kalkan yutmaz).
        /// Diger turlerde ustten giris <see cref="Classify"/>'da Stumble kalir.
        /// </summary>
        public static bool IsDeckSurfaceContact(StrikeInput s)
        {
            return s.Kind == ObstacleKind.Wagon && EnteredFromTop(s.PrevY, s.BoxYMax);
        }

        /// <summary>Yanal ortusme ov = (halfW + r) - |px - ox|.</summary>
        public static float LateralOverlap(float playerX, float radius, float boxCenterX, float boxHalfWidth)
        {
            return boxHalfWidth + radius - Math.Abs(playerX - boxCenterX);
        }
    }
}
