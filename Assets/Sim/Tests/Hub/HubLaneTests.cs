using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Civilian flights on the lane net (M6b): every flight runs on the lanes and keeps flying when the
    /// net changes.</summary>
    public class HubLaneTests
    {
        private static float DistanceToHull(ShipTree tree, Vector3 p)
        {
            var best = float.MaxValue;
            foreach (var node in tree.NodeIds.Where(tree.IsBuilt))
            {
                foreach (var box in tree.WorldBoxes(node))
                {
                    var local = Vector3.Transform(p - box.Center, Quaternion.Conjugate(box.Rotation));
                    best = System.Math.Min(best, Vector3.Max(Vector3.Abs(local) - box.HalfExtents, Vector3.Zero).Length());
                }
            }

            return best;
        }

        [Test]
        public void Visits_FlyOnTheLanes_AtTheLaneDistance()
        {
            var (tree, hub) = Setup(Config(start: 60));
            var onLanes = 0;
            var closest = float.MaxValue;
            Run(hub, 90f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.StateOf(ship) == CivilianState.Flying && h.FlightOf(ship).Lane >= 0)
                    {
                        onLanes++;
                        closest = System.Math.Min(closest, DistanceToHull(tree, h.Positions[ship]));
                    }
                }
            });

            Assert.That(onLanes, Is.GreaterThan(1000), "ship-steps on lanes");
            Assert.That(closest, Is.GreaterThanOrEqualTo(new HubConfig().LaneDistance - 0.5f));
        }

        [Test]
        public void Shuttles_FlyToTheirDock_OnTheLanes()
        {
            var (_, hub) = Setup(Config(start: 60), (Starboard, Dock()));
            var seen = false;
            var served = 0;
            Run(hub, 90f, h =>
            {
                foreach (var ship in Ships(h, s => h.RoleOf(s) == CivilianRole.Shuttle && h.StateOf(s) == CivilianState.Flying))
                {
                    seen |= h.FlightOf(ship).Path.Any(w => w.Lane >= 0);
                }

                served = System.Math.Max(served, h.CountState(CivilianState.Berthed));
            });

            Assert.That(seen, Is.True);
            Assert.That(served, Is.GreaterThan(0), "they reach the dock");
        }

        [Test]
        public void AFinishedPart_ReplansEveryFlight_AndNoCivilianEndsInsideTheHull()
        {
            var (tree, hub) = Setup(Config(start: 120));
            Run(hub, 30f);
            tree.Attach(ShipTree.HullNode, Top, TestShapes.Block("top-block", SizeClass.Large, SizeClass.Small), out var site, asSite: true);
            Run(hub, 5f);
            var flying = Ships(hub, s => hub.StateOf(s) == CivilianState.Flying && !hub.FlightOf(s).Done);
            var goals = flying.ToDictionary(s => s, s => hub.FlightOf(s).Destination);
            Assert.That(flying.Length, Is.GreaterThan(5));

            tree.AddWork(site, 1e6f);
            hub.World.Step();
            foreach (var ship in flying.Where(s => hub.StateOf(s) == CivilianState.Flying))
            {
                Assert.That(hub.FlightOf(ship).Destination, Is.EqualTo(goals[ship]), "same goal");
                Assert.That(Vector3.Distance(hub.FlightOf(ship).Path[0].Position, hub.PreviousPositions[ship]), Is.LessThan(30f),
                    "planned again from where it was");
            }

            var inside = 0;
            Run(hub, 60f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.StateOf(ship) == CivilianState.Flying && DistanceToHull(tree, h.Positions[ship]) <= 0f)
                    {
                        inside++;
                    }
                }
            });

            Assert.That(inside, Is.Zero, "no flying civilian inside a box");
        }

        [Test]
        public void LaneTraffic_IsTheSameForTheSameSeed()
        {
            Vector3[] Play()
            {
                var (_, hub) = Setup(Config(start: 80), (Starboard, Dock()));
                Run(hub, 60f);
                return hub.Positions.Take(hub.Count).ToArray();
            }

            Assert.That(Play(), Is.EqualTo(Play()));
        }
    }
}
