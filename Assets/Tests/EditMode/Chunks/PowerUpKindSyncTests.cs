using System;
using NUnit.Framework;
using CoreKind = Bendrunner.Core.Chunks.PowerUpKind;
using HudKind = Bendrunner.UI.PowerUpKind;

namespace Bendrunner.Tests.Chunks
{
    /// <summary>
    /// PowerUpKind iki yerde tanimli: Core/Chunks/ChunkDecor.cs (yuva, plan) ve UI/HudView.cs (ikon, HUD). Yeni tur ikisine
    /// birlikte eklenmeli (yeni guc-yukseltme turleri eklenmeden once). Bu test iki listenin ad ve deger olarak es oldugunu sinar.
    /// Kirilma: bir enum'a tur eklenip (ya da sirasi degistirilip) digerine eklenmezse kirmizi.
    /// </summary>
    public class PowerUpKindSyncTests
    {
        [Test]
        public void CoreAndHudPowerUpKinds_SameNamesAndValues()
        {
            string[] coreNames = Enum.GetNames(typeof(CoreKind));
            string[] hudNames = Enum.GetNames(typeof(HudKind));
            CollectionAssert.AreEqual(coreNames, hudNames, "ad listesi (sira dahil)");
            foreach (string name in coreNames)
            {
                int core = (int)Enum.Parse(typeof(CoreKind), name);
                int hud = (int)Enum.Parse(typeof(HudKind), name);
                Assert.AreEqual(core, hud, name);
            }
        }
    }
}
