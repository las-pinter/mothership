using System;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class ShipTreeFacilityTests
    {
        private const int SideSlot = 0;

        /// <summary>A block like TestShapes.Block with a facility whose berth point sits 20 m past its end.</summary>
        internal static PartDef FacilityBlock(FacilityType type, int berths = 2, float service = 4f, int jobRoom = 5, int maintenanceShips = 0)
        {
            var block = TestShapes.Block("fac-" + type, SizeClass.Small, SizeClass.Small);
            var facility = new FacilityDef(type, berths, service, jobRoom, maintenanceShips,
                new Pose(new Vector3(0f, 0f, 120f), Quaternion.Identity));
            return new PartDef(block.Id, block.Name, block.Kind, block.Size, block.Slots, block.Boxes, facility);
        }

        [Test]
        public void Version_ChangesOnAttachAndDetachOnly()
        {
            var tree = new ShipTree(TestShapes.Hull());
            var v0 = tree.Version;
            var block = TestShapes.Block("b", SizeClass.Small, SizeClass.Small);
            tree.Attach(ShipTree.HullNode, SideSlot, block, out var id);
            var v1 = tree.Version;
            tree.Attach(ShipTree.HullNode, SideSlot, block, out _); // refused: slot taken
            Assert.That(tree.Version, Is.EqualTo(v1));
            tree.Detach(id);
            Assert.That(v1, Is.Not.EqualTo(v0));
            Assert.That(tree.Version, Is.Not.EqualTo(v1));
        }

        [Test]
        public void Facilities_AppearOnAttach_WithTheBerthInShipSpace()
        {
            var tree = new ShipTree(TestShapes.Hull());
            Assert.That(tree.Facilities(), Is.Empty);

            tree.Attach(ShipTree.HullNode, SideSlot, FacilityBlock(FacilityType.DropOff), out var id);
            var facility = tree.Facilities().Single();
            Assert.That(facility.Node, Is.EqualTo(id));
            Assert.That(facility.Def.Type, Is.EqualTo(FacilityType.DropOff));
            // Side slot at (500, 0, 0) facing +X; the berth is 120 m out along the part's +Z.
            Assert.That(Vector3.Distance(facility.Berth.Position, new Vector3(620f, 0f, 0f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void Facilities_VanishWithTheirSubtree()
        {
            var tree = new ShipTree(TestShapes.Hull());
            var strut = TestShapes.Block("strut", SizeClass.Small, SizeClass.Small);
            tree.Attach(ShipTree.HullNode, SideSlot, strut, out var strutId);
            tree.Attach(strutId, 0, FacilityBlock(FacilityType.Dock), out _);
            Assert.That(tree.Facilities().Count, Is.EqualTo(1));

            tree.Detach(strutId);
            Assert.That(tree.Facilities(), Is.Empty);
        }

        [Test]
        public void Extent_CoversTheFarthestBoxCornerOnThePlane()
        {
            var tree = new ShipTree(TestShapes.Hull());
            var hullCorner = MathF.Sqrt(500f * 500f + 125f * 125f);
            Assert.That(tree.Extent(), Is.EqualTo(hullCorner).Within(0.01f));

            var block = TestShapes.Block("b", SizeClass.Small, SizeClass.Small);
            tree.Attach(ShipTree.HullNode, SideSlot, block, out _);
            // The block reaches x = 600 with half width 20 in z.
            Assert.That(tree.Extent(), Is.EqualTo(MathF.Sqrt(600f * 600f + 20f * 20f)).Within(0.01f));
        }

        [Test]
        public void FacilityDef_RefusesNonsense()
        {
            var berth = Pose.Identity;
            Assert.Throws<ArgumentException>(() => new FacilityDef(FacilityType.Dock, 0, 5f, 1, 0, berth));
            Assert.Throws<ArgumentException>(() => new FacilityDef(FacilityType.Dock, 1, -1f, 1, 0, berth));
            Assert.Throws<ArgumentException>(() => new FacilityDef(FacilityType.Maintenance, 1, 5f, 0, 0, berth));
        }
    }
}
