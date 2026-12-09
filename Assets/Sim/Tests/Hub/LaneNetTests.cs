using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>The civilian lane net (M6b): rings 40 m off the hull at its top, middle and bottom, one lane each way
    /// per edge on the right of its direction, built from finished parts only.</summary>
    public class LaneNetTests
    {
        private const float Distance = 40f;
        private const float Spacing = 20f;

        private static LaneNet Build(ShipTree tree) => LaneNet.Build(tree, Distance, Spacing);

        private static float DistanceToBox(OrientedBox box, Vector3 p)
        {
            var local = Vector3.Transform(p - box.Center, Quaternion.Conjugate(box.Rotation));
            var outside = Vector3.Max(Vector3.Abs(local) - box.HalfExtents, Vector3.Zero);
            return outside.Length();
        }

        private static float ClosestToHull(ShipTree tree, IEnumerable<Vector3> points)
        {
            var boxes = tree.NodeIds.Where(tree.IsBuilt).SelectMany(tree.WorldBoxes).ToArray();
            return points.Min(p => boxes.Min(b => DistanceToBox(b, p)));
        }

        private static IEnumerable<Vector3> Samples(LaneNet net)
        {
            foreach (var lane in net.Lanes)
            {
                for (var i = 0; i <= 20; i++)
                {
                    yield return Vector3.Lerp(lane.From, lane.To, i / 20f);
                }
            }
        }

        private static ShipTree WithBlockOnTheBow()
        {
            var tree = new ShipTree(TestShapes.Hull());
            tree.Attach(ShipTree.HullNode, 0, TestShapes.Block("bow-block", SizeClass.Medium, SizeClass.Small), out _);
            return tree;
        }

        [Test]
        public void TheRings_LieAtTheHullsTop_Middle_AndBottom()
        {
            var net = Build(new ShipTree(TestShapes.Hull()));
            Assert.That(net.Heights, Is.EqualTo(new[] { 75f, 0f, -75f }));
            Assert.That(net.Corners, Is.EqualTo(4), "a box hull gives a four-cornered ring");
        }

        [Test]
        public void NoLane_ComesCloserThan40m_ToAnyHullBox()
        {
            foreach (var tree in new[] { new ShipTree(TestShapes.Hull()), WithBlockOnTheBow() })
            {
                Assert.That(ClosestToHull(tree, Samples(Build(tree))), Is.GreaterThanOrEqualTo(Distance - 0.01f));
            }
        }

        [Test]
        public void EveryEdge_HasOneLaneEachWay_OnTheRightOfItsDirection()
        {
            var net = Build(WithBlockOnTheBow());
            var rings = net.Lanes.Where(l => !l.Vertical).ToArray();
            Assert.That(rings.Length, Is.EqualTo(2 * 3 * net.Corners));
            Assert.That(net.Lanes.Count(l => l.Vertical), Is.EqualTo(2 * 2 * net.Corners), "up and down at every corner, two gaps");
            foreach (var lane in net.Lanes)
            {
                var twin = net.Lanes.Single(o => o.Vertical == lane.Vertical && o.Edge == lane.Edge && o.Ring == lane.Ring
                    && o.Forward != lane.Forward);
                var direction = Vector3.Normalize(lane.To - lane.From);
                var mid = 0.5f * (lane.From + lane.To);
                var twinMid = 0.5f * (twin.From + twin.To);
                var right = lane.Vertical ? net.Right(lane) : Vector3.Cross(Vector3.UnitY, direction);
                Assert.That(Vector3.Dot(mid - twinMid, right), Is.EqualTo(Spacing).Within(0.05f),
                    $"lane {lane.Key}: on the right, {Spacing} m from the other way");
                Assert.That(Vector3.Dot(Vector3.Normalize(twin.To - twin.From), direction), Is.LessThan(-0.99f), "the twin runs the other way");
            }
        }

        [Test]
        public void AFinishedPart_RebuildsTheNet_ButASiteDoesNot()
        {
            var tree = new ShipTree(TestShapes.Hull());
            var before = Build(tree);
            tree.Attach(ShipTree.HullNode, 0, TestShapes.Block("bow-block", SizeClass.Medium, SizeClass.Small), out var site, asSite: true);
            Assert.That(Build(tree).SameAs(before), Is.True, "a construction site does not count");

            tree.AddWork(site, 1e6f);
            var after = Build(tree);
            Assert.That(after.SameAs(before), Is.False);
            Assert.That(ClosestToHull(tree, Samples(after)), Is.GreaterThanOrEqualTo(Distance - 0.01f), "no lane through the new part");
        }

        [Test]
        public void TheWorld_KeepsItsNet_UntilTheBuiltPartsChange()
        {
            var (tree, hub) = HubTestKit.SetupOn(TestShapes.Hull(), HubTestKit.Config(start: 0));
            var world = hub.World;
            var version = world.LanesVersion;
            tree.Attach(ShipTree.HullNode, 0, TestShapes.Block("bow-block", SizeClass.Medium, SizeClass.Small), out var site, asSite: true);
            world.Step();
            Assert.That(world.LanesVersion, Is.EqualTo(version), "a site leaves the net alone");
            tree.AddWork(site, 1e6f);
            world.Step();
            Assert.That(world.LanesVersion, Is.EqualTo(version + 1));
            Assert.That(world.Lanes.SameAs(Build(tree)), Is.True);
        }

        [Test]
        public void APath_StartsAndEndsAtItsPoints_AndRunsOnLanesBetween()
        {
            var net = Build(WithBlockOnTheBow());
            var path = new List<LaneWaypoint>();
            var from = new Vector3(560f, 0f, 70f);
            var to = new Vector3(-560f, 10f, -70f);
            net.Plan(from, to, new SimRandom(7), path);
            Assert.That(path[0].Position, Is.EqualTo(from));
            Assert.That(path[path.Count - 1].Position, Is.EqualTo(to));
            Assert.That(path.Count(w => w.Lane >= 0), Is.GreaterThan(2), "most of the way is on lanes");
            for (var i = 2; i < path.Count - 1; i++)
            {
                var leg = path[i].Position - path[i - 1].Position;
                if (path[i].Lane < 0)
                {
                    Assert.That(leg.Length(), Is.LessThan(3f * Spacing), $"leg {i}: off a lane only to change lanes at a corner");
                    continue;
                }

                var lane = net.Lane(path[i].Lane);
                if (leg.Length() > 0.01f)
                {
                    Assert.That(Vector3.Dot(Vector3.Normalize(leg), Vector3.Normalize(lane.To - lane.From)), Is.GreaterThan(0.999f),
                        $"leg {i} flies its lane's way");
                }
            }
        }

        [Test]
        public void Paths_AreTheSameForTheSameSeed_AndVaryAcrossSeeds()
        {
            var net = Build(WithBlockOnTheBow());
            List<LaneWaypoint> Plan(ulong seed)
            {
                var path = new List<LaneWaypoint>();
                var random = new SimRandom(seed);
                for (var i = 0; i < 5; i++)
                {
                    net.Plan(new Vector3(560f, 0f, 70f), new Vector3(-560f, 0f, -70f), random, path);
                }

                return path;
            }

            Assert.That(Plan(3).Select(w => w.Position), Is.EqualTo(Plan(3).Select(w => w.Position)));
            var heights = new HashSet<float>();
            var random2 = new SimRandom(11);
            for (var i = 0; i < 30; i++)
            {
                var path = new List<LaneWaypoint>();
                net.Plan(new Vector3(560f, 0f, 70f), new Vector3(-560f, 0f, -70f), random2, path);
                foreach (var w in path.Where(w => w.Lane >= 0 && !net.Lane(w.Lane).Vertical))
                {
                    heights.Add(w.Position.Y);
                }
            }

            Assert.That(heights.Count, Is.EqualTo(3), "trips use all three rings");
        }

        [Test]
        public void APath_AlongOneEdge_ChangesToTheEndsRing_BeforeLeaving_AndKeepsItsDistance()
        {
            var tree = new ShipTree(TestShapes.Hull());
            var net = Build(tree);
            var path = new List<LaneWaypoint>();
            var from = new Vector3(-200f, 70f, 140f); // both beside the +Z face, the start at the top, the end low
            var to = new Vector3(200f, -70f, 140f);
            net.Plan(from, to, new SimRandom(5), path);
            Assert.That(path[path.Count - 2].Position.Y, Is.EqualTo(-75f), "on the bottom ring when it leaves");
            Assert.That(ClosestToHull(tree, path.Skip(1).Take(path.Count - 2).Select(w => w.Position)),
                Is.GreaterThanOrEqualTo(Distance - 0.01f));
        }

        [Test]
        public void ANet_NeedsAnOutlineWithThreeCorners()
        {
            var flat = new HullDef("flat", "Flat", "test", "mothership", System.Array.Empty<SlotDef>(), System.Array.Empty<BoxDef>());
            Assert.Throws<ArgumentException>(() => Build(new ShipTree(flat)));
        }

        [Test]
        public void APath_GoesTheShorterWayRound()
        {
            var net = Build(new ShipTree(TestShapes.Hull()));
            var path = new List<LaneWaypoint>();
            net.Plan(new Vector3(560f, 0f, 100f), new Vector3(300f, 0f, 200f), new SimRandom(1), path);
            Assert.That(path.Max(w => w.Position.X), Is.LessThan(620f));
            Assert.That(path.Min(w => w.Position.X), Is.GreaterThan(250f), "it did not go round the stern");
        }
    }
}
