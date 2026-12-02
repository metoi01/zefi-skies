using Bendrunner.Core.Input;
using NUnit.Framework;

namespace Bendrunner.Tests.Input
{
    public class PointerArbiterTests
    {
        // Mutasyon: Accept hep true don -> kirilir.
        [Test]
        public void DokunmaVarken_Fare_Reddedilir()
        {
            Assert.IsFalse(PointerArbiter.Accept(false, 1));
            Assert.IsFalse(PointerArbiter.Accept(false, 2));
        }

        // Mutasyon: fare her zaman reddet -> kirilir.
        [Test]
        public void DokunmaYokken_Fare_KabulEdilir()
        {
            Assert.IsTrue(PointerArbiter.Accept(false, 0));
        }

        // Mutasyon: dokunmayi da say ile kisitla (fromTouch'i yok say) -> kirilir.
        [Test]
        public void Dokunma_HerZamanKabulEdilir()
        {
            Assert.IsTrue(PointerArbiter.Accept(true, 1));
            Assert.IsTrue(PointerArbiter.Accept(true, 0));
        }
    }
}
