using System.Collections.Generic;
using Bendrunner.Core.Input;
using NUnit.Framework;
using UnityEngine;

namespace Bendrunner.Tests.Input
{
    public class KeyboardMapperTests
    {
        static List<InputCommand> Map(params KeyCode[] keys)
        {
            var output = new List<InputCommand>();
            KeyboardMapper.Map(keys, output);
            return output;
        }

        // Mutasyon: bir tusun eslemesini sil/degistir -> ilgili satir kirilir.
        [TestCase(KeyCode.LeftArrow, InputCommand.LaneLeft)]
        [TestCase(KeyCode.A, InputCommand.LaneLeft)]
        [TestCase(KeyCode.RightArrow, InputCommand.LaneRight)]
        [TestCase(KeyCode.D, InputCommand.LaneRight)]
        [TestCase(KeyCode.UpArrow, InputCommand.Jump)]
        [TestCase(KeyCode.W, InputCommand.Jump)]
        [TestCase(KeyCode.Space, InputCommand.Jump)]
        [TestCase(KeyCode.DownArrow, InputCommand.Slide)]
        [TestCase(KeyCode.S, InputCommand.Slide)]
        [TestCase(KeyCode.E, InputCommand.UsePowerUp)] // cift dokunmanin klavye karsiligi; baska komutla cakismaz
        public void TekTus_BeklenenKomut(KeyCode key, InputCommand beklenen)
        {
            CollectionAssert.AreEqual(new[] { beklenen }, Map(key));
        }

        // Mutasyon: WASD eslemesinden birini farkli komuta bagla -> kirilir.
        [TestCase(KeyCode.LeftArrow, KeyCode.A)]
        [TestCase(KeyCode.RightArrow, KeyCode.D)]
        [TestCase(KeyCode.UpArrow, KeyCode.W)]
        [TestCase(KeyCode.DownArrow, KeyCode.S)]
        public void OkVeWasd_AyniKomutu_Uretir(KeyCode ok, KeyCode wasd)
        {
            CollectionAssert.AreEqual(Map(ok), Map(wasd));
            Assert.AreNotEqual(InputCommand.None, Map(ok)[0]);
        }

        // Mutasyon: listeyi sirala/ters cevir (ornegin HashSet kullan) -> kirilir.
        [Test]
        public void CokluTus_SiraKorunur()
        {
            var sonuc = Map(KeyCode.D, KeyCode.Space, KeyCode.A, KeyCode.S);
            CollectionAssert.AreEqual(
                new[] { InputCommand.LaneRight, InputCommand.Jump, InputCommand.LaneLeft, InputCommand.Slide },
                sonuc);
        }

        // Mutasyon: eslesmeyen tusa None ekle -> kirilir.
        [Test]
        public void EslesmeyenTus_Atlanir()
        {
            CollectionAssert.AreEqual(
                new[] { InputCommand.Jump },
                Map(KeyCode.Q, KeyCode.W, KeyCode.Escape));
        }

        // Mutasyon: output.Clear()'i sil -> onceki kare kalintisi, kirilir.
        [Test]
        public void Cikti_HerCagrida_Temizlenir()
        {
            var output = new List<InputCommand> { InputCommand.Slide };
            KeyboardMapper.Map(new[] { KeyCode.A }, output);
            CollectionAssert.AreEqual(new[] { InputCommand.LaneLeft }, output);
        }
    }
}
