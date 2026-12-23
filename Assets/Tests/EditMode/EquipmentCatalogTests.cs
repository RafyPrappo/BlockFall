using System.Collections.Generic;
using BlockFall.Equipment;
using NUnit.Framework;

namespace BlockFall.Tests
{
    /// <summary>Equipment catalog invariants: unique stable ids, price
    /// bands from the balance target (~50 Gears/run), every slot stocked,
    /// and the base playfield staying 11 columns x 0.95 = 10.45 wide.
    /// Pure data only — no PlayerPrefs touched.</summary>
    public class EquipmentCatalogTests
    {
        [Test]
        public void ItemIdsAreUniqueAndResolvable()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (EquipmentItem item in EquipmentCatalog.All)
            {
                Assert.IsFalse(string.IsNullOrEmpty(item.id));
                Assert.IsTrue(seen.Add(item.id), "duplicate id " + item.id);
                Assert.AreSame(item, EquipmentCatalog.Get(item.id));
                Assert.IsFalse(string.IsNullOrEmpty(item.displayName));
                Assert.IsFalse(string.IsNullOrEmpty(item.description));
                Assert.IsFalse(string.IsNullOrEmpty(item.stageHint));
            }
            Assert.IsNull(EquipmentCatalog.Get("no_such_item"));
            Assert.IsNull(EquipmentCatalog.Get(""));
        }

        [Test]
        public void PricesSitInBalanceBands()
        {
            foreach (EquipmentItem item in EquipmentCatalog.All)
            {
                if (item.IsConsumable)
                    Assert.That(item.priceGears, Is.InRange(25, 60), item.id);
                else
                    Assert.That(item.priceGears, Is.InRange(120, 450), item.id);
            }
        }

        [Test]
        public void EverySlotIsStocked()
        {
            Assert.GreaterOrEqual(EquipmentCatalog.ForSlot(EquipmentSlot.Hat).Count, 2);
            Assert.GreaterOrEqual(EquipmentCatalog.ForSlot(EquipmentSlot.Gloves).Count, 2);
            Assert.GreaterOrEqual(EquipmentCatalog.ForSlot(EquipmentSlot.Boots).Count, 3);
            Assert.GreaterOrEqual(EquipmentCatalog.ForSlot(EquipmentSlot.Suit).Count, 2);
            Assert.AreEqual(2, EquipmentCatalog.ForSlot(EquipmentSlot.Consumable).Count);
        }

        [Test]
        public void NamedItemsExistInExpectedSlots()
        {
            Assert.AreEqual(EquipmentSlot.Suit,
                EquipmentCatalog.Get(EquipmentCatalog.ThermalSuitId).slot);
            Assert.AreEqual(EquipmentSlot.Suit,
                EquipmentCatalog.Get(EquipmentCatalog.RadiationSuitId).slot);
            Assert.AreEqual(EquipmentSlot.Boots,
                EquipmentCatalog.Get(EquipmentCatalog.IceCleatsId).slot);
            Assert.AreEqual(EquipmentSlot.Hat,
                EquipmentCatalog.Get(EquipmentCatalog.HeadlampId).slot);
            Assert.AreEqual(EquipmentSlot.Boots,
                EquipmentCatalog.Get(EquipmentCatalog.MagnetProofBootsId).slot);
            Assert.AreEqual(EquipmentSlot.Gloves,
                EquipmentCatalog.Get(EquipmentCatalog.InsulatedGlovesId).slot);
            Assert.AreEqual(EquipmentSlot.Hat,
                EquipmentCatalog.Get(EquipmentCatalog.HardHatId).slot);
            Assert.AreEqual(EquipmentSlot.Gloves,
                EquipmentCatalog.Get(EquipmentCatalog.MagnetGlovesId).slot);
            Assert.AreEqual(EquipmentSlot.Boots,
                EquipmentCatalog.Get(EquipmentCatalog.DashBootsId).slot);
            Assert.AreEqual(EquipmentSlot.Boots,
                EquipmentCatalog.Get(EquipmentCatalog.DoubleJumpJetsId).slot);
            Assert.IsTrue(EquipmentCatalog.Get(EquipmentCatalog.EmpGrenadeId).IsConsumable);
            Assert.IsTrue(EquipmentCatalog.Get(EquipmentCatalog.RepairKitId).IsConsumable);
        }

        [Test]
        public void PlayfieldBaseStaysTenPointFourFive()
        {
            try
            {
                PlayfieldWidthConfig.ResetToBase();
                Assert.AreEqual(11, PlayfieldWidthConfig.Columns);
                Assert.AreEqual(10.45f, PlayfieldWidthConfig.Width, 0.001f);
                Assert.AreEqual(7.825f, PlayfieldWidthConfig.PlayerClampX, 0.001f);
                Assert.AreEqual(18.0f, PlayfieldWidthConfig.DesignWidth, 0.001f);
                Assert.AreEqual(10.125f, PlayfieldWidthConfig.DesignHeight, 0.001f);
                Assert.AreEqual(4.8125f, PlayfieldWidthConfig.FocusY, 0.001f);
                // Arena fills the width: only ~1.18 units of dead
                // margin past the player clamp on each side.
                Assert.AreEqual(1.175f, PlayfieldWidthConfig.DesignWidth * 0.5f
                    - PlayfieldWidthConfig.PlayerClampX, 0.001f);
                Assert.AreEqual(-4.75f, PlayfieldWidthConfig.ColumnX(0), 0.001f);
                Assert.AreEqual(4.75f, PlayfieldWidthConfig.ColumnX(10), 0.001f);

                PlayfieldWidthConfig.SetWidth(13);
                Assert.AreEqual(12.35f, PlayfieldWidthConfig.Width, 0.001f);
                Assert.AreEqual(19.9f, PlayfieldWidthConfig.DesignWidth, 0.001f);

                PlayfieldWidthConfig.SetWidth(99);
                Assert.AreEqual(PlayfieldWidthConfig.MaxColumns,
                    PlayfieldWidthConfig.Columns);
                PlayfieldWidthConfig.SetWidth(1);
                Assert.AreEqual(PlayfieldWidthConfig.MinColumns,
                    PlayfieldWidthConfig.Columns);
            }
            finally
            {
                PlayfieldWidthConfig.ResetToBase();
            }
        }
    }
}
