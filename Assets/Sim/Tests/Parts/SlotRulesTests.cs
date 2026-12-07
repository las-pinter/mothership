using NUnit.Framework;

namespace Mothership.Sim.Tests.Parts
{
    public class SlotRulesTests
    {
        [TestCase(PartKind.Part, SizeClass.Small, SlotKind.Part, SizeClass.Small, true)]
        [TestCase(PartKind.Part, SizeClass.Small, SlotKind.Part, SizeClass.Large, true)]
        [TestCase(PartKind.Part, SizeClass.Medium, SlotKind.Part, SizeClass.Medium, true)]
        [TestCase(PartKind.Part, SizeClass.Large, SlotKind.Part, SizeClass.Medium, false)]
        [TestCase(PartKind.Part, SizeClass.Medium, SlotKind.Part, SizeClass.Small, false)]
        [TestCase(PartKind.Weapon, SizeClass.Small, SlotKind.Hardpoint, SizeClass.Medium, true)]
        [TestCase(PartKind.Weapon, SizeClass.Large, SlotKind.Hardpoint, SizeClass.Small, false)]
        [TestCase(PartKind.Utility, SizeClass.Small, SlotKind.Utility, SizeClass.Small, true)]
        [TestCase(PartKind.Weapon, SizeClass.Small, SlotKind.Part, SizeClass.Large, false)]
        [TestCase(PartKind.Part, SizeClass.Small, SlotKind.Hardpoint, SizeClass.Large, false)]
        [TestCase(PartKind.Utility, SizeClass.Small, SlotKind.Part, SizeClass.Large, false)]
        [TestCase(PartKind.Part, SizeClass.Medium, SlotKind.Utility, SizeClass.Large, false)]
        [TestCase(PartKind.Part, SizeClass.Small, SlotKind.Hybrid, SizeClass.Large, true)]
        [TestCase(PartKind.Part, SizeClass.Medium, SlotKind.Hybrid, SizeClass.Large, true)]
        [TestCase(PartKind.Part, SizeClass.Large, SlotKind.Hybrid, SizeClass.Large, true)]
        [TestCase(PartKind.Part, SizeClass.Large, SlotKind.Hybrid, SizeClass.Medium, false)]
        [TestCase(PartKind.Weapon, SizeClass.Large, SlotKind.Hybrid, SizeClass.Large, true)]
        [TestCase(PartKind.Weapon, SizeClass.Medium, SlotKind.Hybrid, SizeClass.Large, false)]
        [TestCase(PartKind.Weapon, SizeClass.Small, SlotKind.Hybrid, SizeClass.Large, false)]
        [TestCase(PartKind.Utility, SizeClass.Small, SlotKind.Hybrid, SizeClass.Large, false)]
        public void Fits(PartKind partKind, SizeClass partSize, SlotKind slotKind, SizeClass slotSize, bool expected)
        {
            Assert.That(SlotRules.Fits(partKind, partSize, slotKind, slotSize), Is.EqualTo(expected));
        }
    }
}
