namespace Bendrunner.Core.Chunks
{
    /// <summary>Engelin nasil asilacagini soyler. Saf veri; Unity'ye bagli degil.
    /// Serilestirilmis degerler: yeni tur SONA eklenir.</summary>
    public enum ObstacleKind
    {
        /// <summary>O seritte gecilemez; serit degistirmek gerekir.</summary>
        Block = 0,

        /// <summary>Alcak engel: ziplayarak gecilir.</summary>
        Low = 1,

        /// <summary>Yuksek (ust) engel: egilerek gecilir.</summary>
        High = 2,

        /// <summary>Yolda bosluk (G = ZEnd - ZStart, 4-5 m): ziplama eylemi; seride yanal giris yok (NoEnter).</summary>
        Gap = 3,

        /// <summary>Dikey firlatan yastik (AirLaunch): hava penceresi tum seritlerde engelsiz.</summary>
        SpringPad = 4,

        /// <summary>Tam genislik rampa (tek kayit, Lane = 1; AirLaunch): yalniz set-piece icinde.</summary>
        Ramp = 5,

        /// <summary>Oyuncu TriggerDistance'a gelince Lane'den ToLane'e kayan Block; iki serit de Block sayilir.</summary>
        MovingBlock = 6,

        /// <summary>Sarkac cubuk: TriggerDistance'ta FinalKind (Low ya da High) konumunda kilitlenir.</summary>
        SwingBar = 7,

        /// <summary>Tavanli gecit [ZStart, ZEnd]: egilme eylemi; seride yanal giris yok (NoEnter).</summary>
        Tunnel = 8,

        /// <summary>Hiz x1,3 durtusu; ardindan tum seritlerde engelsiz coin koridoru.</summary>
        BoostPad = 9,

        /// <summary>Gokten dusen nesne (Telegraphed): uretimde Block olarak sayilir.</summary>
        Drop = 10,

        /// <summary>Vagon (yuksek rota): seritte [ZStart, ZEnd] uzun govde, ustu DeckTopY yuksekliginde guverte.
        /// RampFront bayragi: ilk DeckRampMeters metre on rampa (yerden guverteye tek giris). RampBack: arka rampa.
        /// Bayraksiz uc: rampasiz (oyuncu dusar; inis penceresi tum seritlerde engelsiz). Yan yuz = yandan giris (Stumble).</summary>
        Wagon = 11
    }
}
