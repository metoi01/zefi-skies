using Bendrunner.Core.Chunks;
using NUnit.Framework;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// Bolum 3B carpisma siniflandirma tablosu, satir satir. Kutu: zMin 10, merkez x 0, yarim genislik 1,7
    /// (Block 3,4 m); oyuncu yaricapi 0,5.
    /// Kirilma: siniflandirici hep Crash donerse Stumble/Absorbed testleri; hep Stumble donerse Crash testi kirmizi.
    /// </summary>
    public class StrikeClassifierTests
    {
        private const float R = 0.5f;
        private const float ZMin = 10f;
        private const float HalfW = 1.7f;

        private static StrikeInput Hit(float prevZ, float px, ObstacleKind kind = ObstacleKind.Block)
        {
            StrikeInput s = new StrikeInput();
            s.PrevZ = prevZ;
            s.PlayerX = px;
            s.PlayerY = 0f;
            s.Radius = R;
            s.BoxZMin = ZMin;
            s.BoxCenterX = 0f;
            s.BoxHalfWidth = HalfW;
            s.Kind = kind;
            return s;
        }

        // Onden giris: prevZ + r <= zMin + 0,05.
        private static float FrontPrevZ { get { return ZMin - R - 0.2f; } }

        // Yandan giris: prevZ + r > zMin + 0,05.
        private static float SidePrevZ { get { return ZMin + 0.8f; } }

        [Test]
        public void FrontHit_FullOverlap_Crash()
        {
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(Hit(FrontPrevZ, 0f)));
            foreach (ObstacleKind k in new[] { ObstacleKind.Block, ObstacleKind.Low, ObstacleKind.High, ObstacleKind.SwingBar })
                Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(Hit(FrontPrevZ, 0f, k)), k.ToString());
        }

        // ov = (halfW + r) - |px - ox| = 2,2 - |px|: ov >= 0,6 Crash, ov < 0,6 Stumble.
        [Test]
        public void FrontHit_CornerGraze_Stumble_AtOverlapBelow06()
        {
            float pxCrash = HalfW + R - PassabilityTuning.CrashOverlapMeters;          // ov tam 0,6
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(Hit(FrontPrevZ, pxCrash - 0.001f)));
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(FrontPrevZ, pxCrash + 0.01f)));
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(FrontPrevZ, -(pxCrash + 0.01f))));
            Assert.AreEqual(0.6f, StrikeClassifier.LateralOverlap(pxCrash, R, 0f, HalfW), 1e-5f);
        }

        [Test]
        public void SideScrape_Stumble_EvenWithFullOverlap()
        {
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(SidePrevZ, 0f)));
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(SidePrevZ, 1.5f)));
        }

        // Sinir: prevZ + r = zMin + 0,05 onden sayilir; biraz otesi yandan.
        [Test]
        public void FrontEntryTolerance_Boundary()
        {
            Assert.IsTrue(StrikeClassifier.EnteredFromFront(ZMin + 0.049f - R, R, ZMin));
            Assert.IsFalse(StrikeClassifier.EnteredFromFront(ZMin + 0.051f - R, R, ZMin));
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(Hit(ZMin + 0.04f - R, 0f)));
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(ZMin + 0.06f - R, 0f)));
        }

        [Test]
        public void GapFall_BelowMinus03_Stumble()
        {
            StrikeInput s = Hit(FrontPrevZ, 0f, ObstacleKind.Gap);
            s.PlayerY = -0.31f;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(s));
            Assert.IsTrue(StrikeClassifier.IsGapFall(-0.31f));
            Assert.IsFalse(StrikeClassifier.IsGapFall(-0.3f));
            Assert.IsFalse(StrikeClassifier.IsGapFall(0f));
        }

        [Test]
        public void Drop_AlwaysStumble_EvenFrontalFullOverlap()
        {
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(Hit(FrontPrevZ, 0f, ObstacleKind.Drop)));
            StrikeInput t = Hit(FrontPrevZ, 0f, ObstacleKind.Block);
            t.Flags = ObstacleFlags.Telegraphed;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(t));
        }

        [Test]
        // Kural: kayan MovingBlock (yanal hiz > 0) VE yandan temas -> Stumble; kayan bloga onden tam carpma -> Crash,
        // onden kose -> Stumble.
        // (Yanal hiz girdisi kaldirildi: sonuc yalniz temas yonune baglidir.)
        // Kirilma (MUTASYON): yan giris kurali kaldirilinca "kayarken yandan" assert'i kirmizi.
        public void MovingBlock_SlidingSideIsStumble_FrontFollowsTable()
        {
            StrikeInput s = Hit(SidePrevZ, 0f, ObstacleKind.MovingBlock);
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(s), "kayarken yandan");
            s.PrevZ = FrontPrevZ;
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(s), "kayarken onden tam carpma");
            s.PlayerX = HalfW + R - PassabilityTuning.CrashOverlapMeters + 0.01f;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(s), "kayarken onden kose");
            s.PlayerX = 0f;
            Assert.AreEqual(StrikeResult.Crash, StrikeClassifier.Classify(s), "duran blok onden");
            s.PrevZ = SidePrevZ;
            Assert.AreEqual(StrikeResult.Stumble, StrikeClassifier.Classify(s), "duran blok yandan");
        }

        [Test]
        public void Shield_AbsorbsEveryKindAndCase()
        {
            for (int k = 0; k <= (int)ObstacleKind.Drop; k++)
            {
                StrikeInput front = Hit(FrontPrevZ, 0f, (ObstacleKind)k);
                front.ShieldActive = true;
                Assert.AreEqual(StrikeResult.Absorbed, StrikeClassifier.Classify(front), ((ObstacleKind)k).ToString());
                StrikeInput side = Hit(SidePrevZ, 0f, (ObstacleKind)k);
                side.ShieldActive = true;
                Assert.AreEqual(StrikeResult.Absorbed, StrikeClassifier.Classify(side));
            }
            StrikeInput fall = Hit(FrontPrevZ, 0f, ObstacleKind.Gap);
            fall.PlayerY = -1f;
            fall.ShieldActive = true;
            Assert.AreEqual(StrikeResult.Absorbed, StrikeClassifier.Classify(fall));
        }
    }
}
