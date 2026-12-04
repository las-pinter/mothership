using System;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class ShipTreeBayTests
    {
        internal static BayDef Bay(BayClass bayClass, Vector3 position, params SizeClass[] slots)
        {
            return new BayDef(bayClass, slots, new Pose(position, Quaternion.Identity));
        }

        /// <summary>The test hull with a civilian bay at the bow (+X end) and one at the stern.</summary>
        internal static HullDef HullWithBays()
        {
            var hull = TestShapes.Hull();
            return new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, new[]
            {
                new BayDef(BayClass.Civilian, new[] { SizeClass.Small, SizeClass.Small, SizeClass.Large },
                    new Pose(new Vector3(500f, 0f, 60f), TestShapes.Facing(Vector3.UnitX))),
                new BayDef(BayClass.Civilian, new[] { SizeClass.Small, SizeClass.Small, SizeClass.Large },
                    new Pose(new Vector3(-500f, 0f, -60f), TestShapes.Facing(-Vector3.UnitX))),
            });
        }

        /// <summary>A block with one military/utility bay of two Medium slots at its far end.</summary>
        internal static PartDef LaunchBayBlock()
        {
            var block = TestShapes.Block("launch-bay", SizeClass.Small, SizeClass.Small);
            return new PartDef(block.Id, block.Name, block.Kind, block.Size, block.Slots, block.Boxes, null, new[]
            {
                Bay(BayClass.MilitaryUtility, new Vector3(0f, 0f, 100f), SizeClass.Medium, SizeClass.Medium),
            });
        }

        [Test]
        public void HullBays_AreListedWithTheirWorldPose()
        {
            var tree = new ShipTree(HullWithBays());
            var bays = tree.Bays();
            Assert.That(bays.Count, Is.EqualTo(2));
            Assert.That(bays.Select(b => b.Node), Has.All.EqualTo(ShipTree.HullNode));
            Assert.That(bays[0].Id, Is.Not.EqualTo(bays[1].Id));
            Assert.That(Vector3.Distance(bays[0].Launch.Position, new Vector3(500f, 0f, 60f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void PartBays_AppearAndVanishWithTheirSubtree()
        {
            var tree = new ShipTree(HullWithBays());
            var strut = TestShapes.Block("strut", SizeClass.Small, SizeClass.Small);
            tree.Attach(ShipTree.HullNode, 0, strut, out var strutId);
            tree.Attach(strutId, 0, LaunchBayBlock(), out _);

            var launch = tree.Bays().Single(b => b.Def.Class == BayClass.MilitaryUtility);
            // Side slot (500,0,0) facing +X, strut 100 long, bay 100 m out along the block: x = 700.
            Assert.That(Vector3.Distance(launch.Launch.Position, new Vector3(700f, 0f, 0f)), Is.LessThan(1e-3f));

            tree.Detach(strutId);
            Assert.That(tree.Bays().Count, Is.EqualTo(2));
        }

        [Test]
        public void BayDef_NeedsSlots()
        {
            Assert.Throws<ArgumentException>(() => new BayDef(BayClass.Civilian, new SizeClass[0], Pose.Identity));
        }

        [Test]
        public void MoreThanEightBays_AreRefused_SoBayIdsCannotCollide()
        {
            var nine = Enumerable.Repeat(Bay(BayClass.Civilian, Vector3.Zero, SizeClass.Small), 9).ToArray();
            var hull = TestShapes.Hull();
            Assert.Throws<ArgumentException>(() => new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, nine));
            Assert.Throws<ArgumentException>(() => new PartDef("p", "p", PartKind.Part, SizeClass.Small, null, null, null, nine));
            Assert.DoesNotThrow(() => new PartDef("p", "p", PartKind.Part, SizeClass.Small, null, null, null, nine.Take(8).ToArray()));
        }

        [Test]
        public void BayDef_CopiesItsSlots()
        {
            var slots = new[] { SizeClass.Small };
            var bay = new BayDef(BayClass.Civilian, slots, Pose.Identity);
            slots[0] = SizeClass.Large;
            Assert.That(bay.Slots[0], Is.EqualTo(SizeClass.Small));
        }

        [TestCase(BayClass.Civilian, false, true)]
        [TestCase(BayClass.Civilian, true, false)]
        [TestCase(BayClass.MilitaryUtility, false, true)]
        [TestCase(BayClass.MilitaryUtility, true, true)]
        public void BayClassRules(BayClass bayClass, bool utilityShip, bool allowed)
        {
            Assert.That(BayDef.Allows(bayClass, utilityShip), Is.EqualTo(allowed));
        }
    }
}
