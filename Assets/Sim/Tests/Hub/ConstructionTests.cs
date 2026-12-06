using System.Linq;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class ConstructionTests
    {
        private const int SideSlot = 0;
        private const int OtherSide = 1;

        private static World NewWorld(int drones)
        {
            var hull = TestShapes.Hull();
            var withDrones = new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes,
                constructionDrones: drones);
            return new World(HubTestKit.Config(start: 0), new ShipTree(withDrones));
        }

        private static int Site(World world, int node, int slot, PartDef part)
        {
            Assert.That(world.Tree.Attach(node, slot, part, out var id, asSite: true), Is.EqualTo(AttachResult.Ok));
            return id;
        }

        private static PartDef Medium() => TestShapes.Block("m", SizeClass.Medium, SizeClass.Small); // 30 work

        private static PartDef Small() => TestShapes.Block("s", SizeClass.Small, SizeClass.Small); // 10 work

        /// <summary>Steps until the first drone works on the site, then counts the seconds until it is built.</summary>
        private static float SecondsOfWork(World world, int site)
        {
            for (var i = 0; i < 3000 && !Enumerable.Range(0, world.Construction.Count)
                     .Any(d => world.Construction.StateOf(d) == DroneState.Working); i++)
            {
                world.Step();
            }

            var steps = 0;
            while (!world.Tree.IsBuilt(site) && steps < 10000)
            {
                world.Step();
                steps++;
            }

            return steps * world.StepSeconds;
        }

        private static void Run(World world, float seconds)
        {
            for (var i = 0; i < seconds / world.StepSeconds; i++)
            {
                world.Step();
            }
        }

        [Test]
        public void OneDrone_BuildsAMediumPart_InThirtySeconds()
        {
            var world = NewWorld(1);
            var site = Site(world, ShipTree.HullNode, SideSlot, Medium());

            var seconds = SecondsOfWork(world, site);

            Assert.That(seconds, Is.EqualTo(30f).Within(0.1f));
        }

        [Test]
        public void ThreeDrones_BuildAMediumPart_InAboutTenSeconds()
        {
            var world = NewWorld(3);
            var site = Site(world, ShipTree.HullNode, SideSlot, Medium());

            var seconds = SecondsOfWork(world, site);

            // The three fly the same distance, so they start within a step or two of each other.
            Assert.That(seconds, Is.EqualTo(10f).Within(0.2f));
        }

        [Test]
        public void AtMostThreeDrones_WorkOnOneSite()
        {
            var world = NewWorld(6);
            var site = Site(world, ShipTree.HullNode, SideSlot, Medium());

            world.Step();

            Assert.That(world.Construction.DronesOn(site), Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 6).Count(d => world.Construction.StateOf(d) == DroneState.Home), Is.EqualTo(3));
        }

        [Test]
        public void Sites_AreBuiltInPlacementOrder()
        {
            var world = NewWorld(1);
            var first = Site(world, ShipTree.HullNode, SideSlot, Small());
            var second = Site(world, ShipTree.HullNode, OtherSide, Small());

            while (!world.Tree.IsBuilt(first))
            {
                world.Step();
            }

            Assert.That(world.Tree.WorkDone(second), Is.Zero);
            Assert.That(world.Construction.SiteOf(0), Is.EqualTo(first));
        }

        [Test]
        public void ChildSite_GetsNoDrones_UntilItsParentIsBuilt()
        {
            var world = NewWorld(6);
            var parent = Site(world, ShipTree.HullNode, SideSlot, Medium());
            var child = Site(world, parent, 0, Small());

            world.Step();
            var onChildEarly = world.Construction.DronesOn(child);
            while (!world.Tree.IsBuilt(parent))
            {
                world.Step();
            }

            world.Step();

            Assert.That(onChildEarly, Is.Zero);
            Assert.That(world.Construction.DronesOn(child), Is.EqualTo(3));
        }

        [Test]
        public void Drones_FlyHome_WhenNoWorkIsLeft()
        {
            var world = NewWorld(2);
            Site(world, ShipTree.HullNode, SideSlot, Small());

            Run(world, 30f);

            Assert.That(Enumerable.Range(0, 2).All(d => world.Construction.StateOf(d) == DroneState.Home), Is.True);
            Assert.That(world.Construction.Position(0), Is.EqualTo(Construction.Home));
        }

        [Test]
        public void RemovedSite_FreesItsDrones_ForTheNextSite()
        {
            var world = NewWorld(1);
            var first = Site(world, ShipTree.HullNode, SideSlot, Medium());
            var second = Site(world, ShipTree.HullNode, OtherSide, Small());
            Run(world, 1f);

            world.Tree.Detach(first);
            world.Step();

            Assert.That(world.Construction.SiteOf(0), Is.EqualTo(second));
            Assert.That(world.Construction.StateOf(0), Is.EqualTo(DroneState.Outbound));
        }

        [Test]
        public void Hatch_IsTimed_FromTheLastDroneThroughIt()
        {
            var world = NewWorld(1);
            var never = world.Construction.SecondsSinceHatch;
            Site(world, ShipTree.HullNode, SideSlot, Small());
            world.Step();
            var leaving = world.Construction.SecondsSinceHatch;

            Run(world, 2f);

            Assert.That(never, Is.EqualTo(float.PositiveInfinity));
            Assert.That(leaving, Is.Zero, "the drone left on the first step");
            Assert.That(world.Construction.SecondsSinceHatch, Is.EqualTo(2f).Within(0.1f));
        }

        [Test]
        public void Drones_NeverFlyThroughTheShip_OnlyUpAndDownTheHatchShaft()
        {
            var world = NewWorld(6);
            var parent = Site(world, ShipTree.HullNode, SideSlot, Medium());
            Site(world, parent, 0, Small());
            Site(world, ShipTree.HullNode, OtherSide, Medium());
            var inside = new System.Collections.Generic.List<string>();
            var highest = 0f;

            for (var step = 0; step < 30 * 90; step++)
            {
                world.Step();
                for (var d = 0; d < world.Construction.Count; d++)
                {
                    var p = world.Construction.Position(d);
                    highest = System.MathF.Max(highest, p.Y);
                    var inShaft = System.MathF.Abs(p.X) < 1e-3f && System.MathF.Abs(p.Z) < 1e-3f && p.Y <= world.Construction.Hatch.Y;
                    if (!inShaft && world.Tree.NodeIds.Any(n => world.Tree.WorldBoxes(n).Any(b => Contains(b, p))))
                    {
                        inside.Add($"drone {d} at {p} on step {step}");
                    }
                }
            }

            Assert.That(world.Tree.SiteCount, Is.Zero, "all sites were built");
            Assert.That(inside, Is.Empty);
            Assert.That(highest, Is.EqualTo(world.Construction.CruiseHeight).Within(1e-3f), "they cross at cruise height");
        }

        [Test]
        public void Hatch_IsOnTopOfTheHull_AndCruiseClearsTheTallestPart()
        {
            var world = NewWorld(1);
            var hullTop = world.Tree.WorldBoxes(ShipTree.HullNode).Max(b => b.Center.Y + b.HalfExtents.Y);
            var before = world.Construction.CruiseHeight;

            const int topSlot = 2; // on top of the test hull, growing up
            Site(world, ShipTree.HullNode, topSlot, TestShapes.Block("tall", SizeClass.Medium, SizeClass.Small));
            var partTop = world.Tree.WorldBoxes(world.Tree.NodeIds.Last()).Max(TopOf);

            Assert.That(world.Construction.Hatch, Is.EqualTo(new System.Numerics.Vector3(0f, hullTop, 0f)));
            Assert.That(before, Is.EqualTo(hullTop + Construction.CruiseClearance));
            Assert.That(partTop, Is.GreaterThan(hullTop));
            Assert.That(world.Construction.CruiseHeight, Is.EqualTo(partTop + Construction.CruiseClearance).Within(1e-3f));
        }

        /// <summary>The highest corner of a box.</summary>
        private static float TopOf(OrientedBox box)
        {
            var top = float.MinValue;
            for (var corner = 0; corner < 8; corner++)
            {
                var local = new System.Numerics.Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f)
                    * box.HalfExtents;
                top = System.MathF.Max(top, (box.Center + System.Numerics.Vector3.Transform(local, box.Rotation)).Y);
            }

            return top;
        }

        /// <summary>Whether a point lies strictly inside a box (touching the surface does not count).</summary>
        private static bool Contains(OrientedBox box, System.Numerics.Vector3 point)
        {
            var local = System.Numerics.Vector3.Transform(point - box.Center, System.Numerics.Quaternion.Inverse(box.Rotation));
            var h = box.HalfExtents - new System.Numerics.Vector3(0.01f);
            return System.MathF.Abs(local.X) < h.X && System.MathF.Abs(local.Y) < h.Y && System.MathF.Abs(local.Z) < h.Z;
        }

        [Test]
        public void HullWithoutDrones_LeavesSitesUnbuilt()
        {
            var world = NewWorld(0);
            var site = Site(world, ShipTree.HullNode, SideSlot, Small());

            Run(world, 60f);

            Assert.That(world.Tree.IsBuilt(site), Is.False);
        }

        [Test]
        public void SameSetup_GivesTheSameDronePositions()
        {
            var a = NewWorld(4);
            var b = NewWorld(4);
            foreach (var world in new[] { a, b })
            {
                var parent = Site(world, ShipTree.HullNode, SideSlot, Medium());
                Site(world, parent, 0, Small());
                Site(world, ShipTree.HullNode, OtherSide, Medium());
            }

            Run(a, 20f);
            Run(b, 20f);

            for (var d = 0; d < 4; d++)
            {
                Assert.That(a.Construction.Position(d), Is.EqualTo(b.Construction.Position(d)));
            }
        }
    }
}
