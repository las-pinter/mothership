using System.Linq;
using Mothership.Sim.Tests.Hub;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Parts
{
    public class ConstructionSiteTests
    {
        private const int SideSlot = 0;

        private static ShipTree NewTree() => new ShipTree(TestShapes.Hull());

        private static int AttachSite(ShipTree tree, int node, int slot, PartDef part)
        {
            Assert.That(tree.Attach(node, slot, part, out var id, asSite: true), Is.EqualTo(AttachResult.Ok));
            return id;
        }

        [TestCase(SizeClass.Small, 10f)]
        [TestCase(SizeClass.Medium, 30f)]
        [TestCase(SizeClass.Large, 60f)]
        public void WorkAmount_DefaultsBySize(SizeClass size, float expected)
        {
            var part = new PartDef("p", "P", PartKind.Part, size, null, null);

            Assert.That(part.WorkAmount, Is.EqualTo(expected));
        }

        [Test]
        public void WorkAmount_FromDataWins()
        {
            var part = new PartDef("p", "P", PartKind.Part, SizeClass.Small, null, null, workAmount: 42f);

            Assert.That(part.WorkAmount, Is.EqualTo(42f));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void WorkAmount_Invalid_IsRejected(float amount)
        {
            Assert.Throws<System.ArgumentException>(() =>
                new PartDef("p", "P", PartKind.Part, SizeClass.Small, null, null, workAmount: amount));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        public void AddWork_Invalid_IsRejected(float amount)
        {
            var tree = NewTree();
            var site = AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));

            Assert.Throws<System.ArgumentException>(() => tree.AddWork(site, amount));
        }

        [Test]
        public void AttachAsSite_IsNotBuilt_AndListedInPlacementOrder()
        {
            var tree = NewTree();
            var block = TestShapes.Block("b", SizeClass.Medium, SizeClass.Small);

            var first = AttachSite(tree, ShipTree.HullNode, SideSlot, block);
            var second = AttachSite(tree, first, 0, TestShapes.Block("c", SizeClass.Small, SizeClass.Small));

            Assert.That(tree.IsBuilt(first), Is.False);
            Assert.That(tree.Progress(first), Is.Zero);
            Assert.That(tree.Sites, Is.EqualTo(new[] { first, second }));
            Assert.That(tree.IsBuilt(ShipTree.HullNode), Is.True);
        }

        [Test]
        public void Site_FacilityAndBay_AreHiddenUntilBuilt()
        {
            var tree = NewTree();
            var facility = AttachSite(tree, ShipTree.HullNode, SideSlot, ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock));
            var bay = AttachSite(tree, ShipTree.HullNode, 1, ShipTreeBayTests.LaunchBayBlock());

            Assert.That(tree.Facilities(), Is.Empty);
            Assert.That(tree.Bays().Where(b => b.Node != ShipTree.HullNode), Is.Empty);

            tree.AddWork(facility, 10f);
            tree.AddWork(bay, 10f);

            Assert.That(tree.Facilities().Single().Node, Is.EqualTo(facility));
            Assert.That(tree.Bays().Single(b => b.Node != ShipTree.HullNode).Node, Is.EqualTo(bay));
        }

        [Test]
        public void AddWork_CompletesAtTheWorkAmount_AndBumpsTheVersion()
        {
            var tree = NewTree();
            var site = AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));
            var version = tree.Version;

            var early = tree.AddWork(site, 29f);
            var versionBefore = tree.Version;
            var done = tree.AddWork(site, 5f);

            Assert.That(early, Is.False);
            Assert.That(versionBefore, Is.EqualTo(version), "work in progress does not resync the registries");
            Assert.That(done, Is.True);
            Assert.That(tree.IsBuilt(site), Is.True);
            Assert.That(tree.Sites, Is.Empty);
            Assert.That(tree.Version, Is.Not.EqualTo(version));
            Assert.That(tree.WorkDone(site), Is.EqualTo(30f));
        }

        [Test]
        public void SiteOnASite_WaitsForItsParent()
        {
            var tree = NewTree();
            var parent = AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));
            var child = AttachSite(tree, parent, 0, TestShapes.Block("c", SizeClass.Small, SizeClass.Small));

            Assert.That(tree.CanWork(parent), Is.True);
            Assert.That(tree.CanWork(child), Is.False);
            Assert.Throws<System.InvalidOperationException>(() => tree.AddWork(child, 1f));

            tree.AddWork(parent, 30f);

            Assert.That(tree.CanWork(child), Is.True);
        }

        [Test]
        public void BuiltPart_OnASite_IsRefused()
        {
            var tree = NewTree();
            var site = AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));

            var result = tree.Attach(site, 0, TestShapes.Block("c", SizeClass.Small, SizeClass.Small), out var id);

            Assert.That(result, Is.EqualTo(AttachResult.ParentNotBuilt));
            Assert.That(id, Is.EqualTo(-1));
        }

        [Test]
        public void Detach_RemovesSitesAtOnce_WithTheirSubtree()
        {
            var tree = NewTree();
            var parent = AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));
            AttachSite(tree, parent, 0, TestShapes.Block("c", SizeClass.Small, SizeClass.Small));

            var removed = tree.Detach(parent);

            Assert.That(removed, Is.EqualTo(2));
            Assert.That(tree.Sites, Is.Empty);
        }

        [Test]
        public void Footprint_IncludesSites()
        {
            var tree = NewTree();
            var bare = Footprint.Of(tree, 0f).Max(p => p.X);
            AttachSite(tree, ShipTree.HullNode, SideSlot, TestShapes.Block("b", SizeClass.Medium, SizeClass.Small));

            var withSite = Footprint.Of(tree, 0f).Max(p => p.X);

            Assert.That(withSite, Is.GreaterThan(bare + 1f));
        }

        [Test]
        public void World_RegistersASiteFacility_OnlyWhenBuilt()
        {
            var tree = new ShipTree(ShipTreeBayTests.HullWithBays());
            var site = AttachSite(tree, ShipTree.HullNode, SideSlot, HubTestKit.Depot());
            var world = new World(HubTestKit.Config(start: 0), tree);
            world.Step();
            var before = world.Facilities.Exists(site);

            tree.AddWork(site, 10f);
            world.Step();

            Assert.That(before, Is.False);
            Assert.That(world.Facilities.Exists(site), Is.True);
        }
    }
}
