using Bendrunner.Core.Chunks;
using Bendrunner.Core.Score;
using NUnit.Framework;

namespace Bendrunner.Tests.Score
{
    // PowerUpInventory.Select (shop card tap). In-memory store only: the real PlayerPrefs are never touched.
    public class PowerUpInventorySelectTests
    {
        InMemorySaveStore _store;
        PowerUpInventory _inv;
        int _changed;

        [SetUp]
        public void SetUp()
        {
            _store = new InMemorySaveStore();
            _store.SetInt(SaveData.KeyTotalCoins, 2000);
            _inv = new PowerUpInventory(_store);
            _inv.Changed += () => _changed++;
        }

        [Test]
        public void Select_KindWithNoStock_ReturnsFalse_NothingChanges()
        {
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.Magnet));
            _changed = 0;

            Assert.IsFalse(_inv.Select(PowerUpKind.Invincible));
            Assert.IsFalse(_inv.Select(PowerUpKind.HighJump));
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected);
            Assert.AreEqual(0, _changed, "no event when nothing changed");
        }

        [Test]
        public void Select_EmptyInventory_StaysNull()
        {
            Assert.IsFalse(_inv.Select(PowerUpKind.Magnet));
            Assert.IsNull(_inv.Selected);
            Assert.AreEqual(0, _changed);
        }

        [Test]
        public void Select_OwnedKind_SelectsIt_RaisesChangedOnce()
        {
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.Magnet));
            Assert.IsTrue(_inv.TryBuy(PowerUpKind.HighJump));
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected, "first purchase is selected");
            _changed = 0;

            Assert.IsTrue(_inv.Select(PowerUpKind.HighJump));
            Assert.AreEqual(PowerUpKind.HighJump, _inv.Selected);
            Assert.AreEqual(1, _changed);

            // Already selected: true, no extra event.
            Assert.IsTrue(_inv.Select(PowerUpKind.HighJump));
            Assert.AreEqual(1, _changed);
        }

        [Test]
        public void Select_ThenConsume_UsesSelectedKind()
        {
            _inv.TryBuy(PowerUpKind.Magnet);
            _inv.TryBuy(PowerUpKind.Invincible);
            Assert.IsTrue(_inv.Select(PowerUpKind.Invincible));

            Assert.AreEqual(PowerUpKind.Invincible, _inv.TryConsume());
            Assert.AreEqual(0, _inv.Count(PowerUpKind.Invincible));
            Assert.AreEqual(PowerUpKind.Magnet, _inv.Selected, "empty kind falls through to the next owned one");
        }
    }
}
