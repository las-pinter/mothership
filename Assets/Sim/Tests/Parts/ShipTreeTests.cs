using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Parts
{
    public class ShipTreeTests
    {
        private const int SideSlot = 0;
        private const int TopLeft = 2;
        private const int TopRight = 3;
        private const int UtilitySlot = 4;

        private static ShipTree NewTree() => new ShipTree(TestShapes.Hull());

        private static int AttachOk(ShipTree tree, int node, int slot, PartDef part)
        {
            Assert.That(tree.Attach(node, slot, part, out var id), Is.EqualTo(AttachResult.Ok));
            return id;
        }

        [Test]
        public void NewTree_HoldsOnlyTheHull_WithAllSlotsFree()
        {
            var tree = NewTree();
            Assert.That(tree.NodeIds, Is.EqualTo(new[] { ShipTree.HullNode }));
            Assert.That(tree.FreeSlots().Count, Is.EqualTo(5));
            Assert.That(tree.PartOf(ShipTree.HullNode), Is.Null);
        }

        [Test]
        public void Attach_FillsTheSlot()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Medium, SizeClass.Small);
            var id = AttachOk(tree, ShipTree.HullNode, SideSlot, block);

            Assert.That(tree.OccupantOf(ShipTree.HullNode, SideSlot), Is.EqualTo(id));
            Assert.That(tree.ParentOf(id), Is.EqualTo(ShipTree.HullNode));
            Assert.That(tree.PartOf(id), Is.SameAs(block));
            Assert.That(tree.FreeSlots().Count, Is.EqualTo(5), "one hull slot taken, one block slot added");
        }

        [Test]
        public void Attach_RefusalReasons()
        {
            var tree = NewTree();
            var medium = TestShapes.Block("m", SizeClass.Medium, SizeClass.Small);
            AttachOk(tree, ShipTree.HullNode, SideSlot, medium);

            Assert.That(tree.Attach(99, 0, medium, out _), Is.EqualTo(AttachResult.NoSuchNode));
            Assert.That(tree.Attach(ShipTree.HullNode, 9, medium, out _), Is.EqualTo(AttachResult.NoSuchSlot));
            Assert.That(tree.Attach(ShipTree.HullNode, SideSlot, medium, out _), Is.EqualTo(AttachResult.SlotTaken));
            Assert.That(tree.Attach(ShipTree.HullNode, UtilitySlot, medium, out _), Is.EqualTo(AttachResult.Incompatible));
        }

        [Test]
        public void Attach_OverlappingASibling_IsRefusedAndChangesNothing()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Medium, SizeClass.Small);
            AttachOk(tree, ShipTree.HullNode, TopLeft, block);

            // The top slots are 20 m apart and the block is 40 m wide.
            Assert.That(tree.Attach(ShipTree.HullNode, TopRight, block, out var id), Is.EqualTo(AttachResult.Overlap));
            Assert.That(id, Is.EqualTo(-1));
            Assert.That(tree.NodeIds.Count, Is.EqualTo(2));
            Assert.That(tree.OccupantOf(ShipTree.HullNode, TopRight), Is.EqualTo(-1));
        }

        [Test]
        public void Attach_IsNotTestedAgainstItsOwnParent()
        {
            var tree = NewTree();
            // Starts 10 m inside the hull, so it intersects its parent but nothing else.
            var sunk = TestShapes.Block("sunk", SizeClass.Medium, SizeClass.Small, startZ: -10f);
            Assert.That(tree.Attach(ShipTree.HullNode, SideSlot, sunk, out _), Is.EqualTo(AttachResult.Ok));
        }

        [Test]
        public void ThreeLevels_ComposeWorldPoses()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Small, SizeClass.Small);
            var first = AttachOk(tree, ShipTree.HullNode, SideSlot, block);
            var second = AttachOk(tree, first, 0, block);
            var third = AttachOk(tree, second, 0, block);

            AssertNear(tree.WorldPose(first).Position, new Vector3(500f, 0f, 0f));
            AssertNear(tree.WorldPose(second).Position, new Vector3(600f, 0f, 0f));
            AssertNear(tree.WorldPose(third).Position, new Vector3(700f, 0f, 0f));
            AssertNear(Vector3.Transform(Vector3.UnitZ, tree.WorldPose(third).Rotation), Vector3.UnitX);
            AssertNear(tree.SlotWorldPose(third, 0).Position, new Vector3(800f, 0f, 0f));
        }

        [Test]
        public void Detach_RemovesTheSubtreeAndFreesTheSlot()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Small, SizeClass.Small);
            var first = AttachOk(tree, ShipTree.HullNode, SideSlot, block);
            var second = AttachOk(tree, first, 0, block);
            var other = AttachOk(tree, ShipTree.HullNode, 1, block);

            Assert.That(tree.Detach(first), Is.EqualTo(2));
            Assert.That(tree.Contains(first), Is.False);
            Assert.That(tree.Contains(second), Is.False);
            Assert.That(tree.Contains(other), Is.True);
            Assert.That(tree.OccupantOf(ShipTree.HullNode, SideSlot), Is.EqualTo(-1));
            Assert.That(tree.Attach(ShipTree.HullNode, SideSlot, block, out _), Is.EqualTo(AttachResult.Ok));
        }

        [Test]
        public void Detach_TheHullOrAnUnknownNode_RemovesNothing()
        {
            var tree = NewTree();
            Assert.That(tree.Detach(ShipTree.HullNode), Is.EqualTo(0));
            Assert.That(tree.Detach(42), Is.EqualTo(0));
            Assert.That(tree.NodeIds.Count, Is.EqualTo(1));
        }

        [Test]
        public void NodeIds_IncreaseAndAreNeverReused()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Small, SizeClass.Small);
            var first = AttachOk(tree, ShipTree.HullNode, SideSlot, block);
            tree.Detach(first);
            var second = AttachOk(tree, ShipTree.HullNode, SideSlot, block);

            Assert.That(first, Is.EqualTo(1));
            Assert.That(second, Is.EqualTo(2));
        }

        [Test]
        public void SameCalls_GiveTheSameTree()
        {
            ShipTree Build()
            {
                var tree = NewTree();
                var block = TestShapes.Block("block", SizeClass.Small, SizeClass.Small);
                var a = AttachOk(tree, ShipTree.HullNode, SideSlot, block);
                AttachOk(tree, a, 0, block);
                AttachOk(tree, ShipTree.HullNode, 1, block);
                tree.Detach(a);
                AttachOk(tree, ShipTree.HullNode, TopLeft, block);
                return tree;
            }

            var first = Build();
            var second = Build();
            Assert.That(second.NodeIds, Is.EqualTo(first.NodeIds));
            foreach (var id in first.NodeIds)
            {
                Assert.That(second.WorldPose(id).Position, Is.EqualTo(first.WorldPose(id).Position));
                Assert.That(second.WorldPose(id).Rotation, Is.EqualTo(first.WorldPose(id).Rotation));
            }
        }

        [Test]
        public void FreeSlots_IsASnapshot_SoTheTreeCanChangeWhileLooping()
        {
            var tree = NewTree();
            var block = TestShapes.Block("block", SizeClass.Small, SizeClass.Small);
            foreach (var (node, slot) in tree.FreeSlots())
            {
                tree.Attach(node, slot, block, out _);
            }

            Assert.That(tree.NodeIds.Count, Is.GreaterThan(1));
        }

        [Test]
        public void WeaponOnHybridSlot_FitsOnlyWhenLarge()
        {
            var tree = NewTree();
            Assert.That(tree.CanAttach(ShipTree.HullNode, TopLeft, TestShapes.Weapon(SizeClass.Small)), Is.EqualTo(AttachResult.Incompatible));
            Assert.That(tree.CanAttach(ShipTree.HullNode, TopLeft, TestShapes.Weapon(SizeClass.Large)), Is.EqualTo(AttachResult.Ok));
        }

        private static void AssertNear(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-3f), $"{actual} vs {expected}");
        }
    }
}
