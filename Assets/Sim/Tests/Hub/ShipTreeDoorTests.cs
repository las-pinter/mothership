using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Civilian doors (M6b): pass-through openings on hulls and parts, listed for built parts only.</summary>
    public class ShipTreeDoorTests
    {
        private static readonly Vector3 HullDoor = new Vector3(0f, 0f, 125f);

        internal static HullDef HullWithDoor()
        {
            var hull = TestShapes.Hull();
            return new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes,
                doors: new[] { new DoorDef(new Pose(HullDoor, TestShapes.Facing(Vector3.UnitZ))) });
        }

        /// <summary>A block with two doors on its far end.</summary>
        internal static PartDef BlockWithDoors()
        {
            var block = TestShapes.Block("door-block", SizeClass.Small, SizeClass.Small);
            return new PartDef(block.Id, block.Name, block.Kind, block.Size, block.Slots, block.Boxes, doors: new[]
            {
                new DoorDef(new Pose(new Vector3(0f, 0f, 100f), Quaternion.Identity)),
                new DoorDef(new Pose(new Vector3(0f, 10f, 100f), Quaternion.Identity)),
            });
        }

        [Test]
        public void HullDoors_AreListedWithTheirWorldPose()
        {
            var tree = new ShipTree(HullWithDoor());
            var door = tree.Doors().Single();
            Assert.That(door.Node, Is.EqualTo(ShipTree.HullNode));
            Assert.That(Vector3.Distance(door.Pose.Position, HullDoor), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(door.Outward, Vector3.UnitZ), Is.LessThan(1e-4f));
        }

        [Test]
        public void PartDoors_CountOnlyOnceBuilt_AndVanishWithThePart()
        {
            var tree = new ShipTree(HullWithDoor());
            tree.Attach(ShipTree.HullNode, 0, BlockWithDoors(), out var site, asSite: true);
            Assert.That(tree.Doors().Count, Is.EqualTo(1), "a construction site has no doors yet");

            tree.AddWork(site, 1e6f);
            var doors = tree.Doors();
            Assert.That(doors.Count, Is.EqualTo(3));
            Assert.That(doors.Count(d => d.Node == site), Is.EqualTo(2));
            Assert.That(doors.Select(d => d.Id).Distinct().Count(), Is.EqualTo(3), "every door has its own id");

            tree.Detach(site);
            Assert.That(tree.Doors().Single().Node, Is.EqualTo(ShipTree.HullNode));
        }

        [Test]
        public void TheWorld_ListsTheDoorsOfTheCurrentTree()
        {
            var (tree, hub) = HubTestKit.SetupOn(HullWithDoor(), HubTestKit.Config(start: 0));
            Assert.That(hub.World.Doors.Count, Is.EqualTo(1));
            tree.Attach(ShipTree.HullNode, 0, BlockWithDoors(), out _);
            hub.World.Step();
            Assert.That(hub.World.Doors.Count, Is.EqualTo(3));
        }
    }
}
