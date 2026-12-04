using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Fleet
{
    public class FormationTests
    {
        private static float MinDistance(Vector3[] slots) =>
            slots.SelectMany((a, i) => slots.Skip(i + 1).Select(b => Vector3.Distance(a, b))).DefaultIfEmpty(float.MaxValue).Min();

        [TestCase(FormationKind.Cluster)]
        [TestCase(FormationKind.Line)]
        [TestCase(FormationKind.Wedge)]
        [TestCase(FormationKind.Wall)]
        public void Slots_AreDistinct_AndAtLeastTheSpacingApart(FormationKind kind)
        {
            foreach (var count in new[] { 2, 5, 12, 100 })
            {
                var slots = Formation.Slots(kind, count, new Vector3(100f, 0f, 50f), Vector3.UnitX, 36f, 2000f);
                Assert.That(slots.Length, Is.EqualTo(count));
                Assert.That(MinDistance(slots), Is.GreaterThanOrEqualTo(36f * 0.999f), $"{kind} x{count}");
            }
        }

        [Test]
        public void OneShip_StandsOnTheGoal_InEveryFormation()
        {
            foreach (FormationKind kind in System.Enum.GetValues(typeof(FormationKind)))
            {
                Assert.That(Formation.Slots(kind, 1, new Vector3(5f, 0f, 7f), Vector3.UnitZ, 36f, 500f)[0], Is.EqualTo(new Vector3(5f, 0f, 7f)));
            }
        }

        [Test]
        public void Line_StandsAcrossTheDirectionOfTravel()
        {
            var slots = Formation.Slots(FormationKind.Line, 3, Vector3.Zero, Vector3.UnitX, 30f, 500f);
            Assert.That(slots.Select(s => s.X), Has.All.EqualTo(0f).Within(1e-4f), "abreast");
            Assert.That(slots.Select(s => s.Z).OrderBy(z => z), Is.EqualTo(new[] { -30f, 0f, 30f }).Within(1e-4f));
        }

        [Test]
        public void Wedge_PutsTheLeaderInFront()
        {
            var slots = Formation.Slots(FormationKind.Wedge, 5, Vector3.Zero, Vector3.UnitX, 30f, 500f);
            Assert.That(slots[0], Is.EqualTo(Vector3.Zero));
            Assert.That(slots.Skip(1).Select(s => s.X), Has.All.LessThan(0f), "the others trail behind");
        }

        [Test]
        public void Wall_StaysInsideTheHeightBand()
        {
            var slots = Formation.Slots(FormationKind.Wall, 100, Vector3.Zero, Vector3.UnitX, 36f, 200f);
            Assert.That(slots.Select(s => System.MathF.Abs(s.Y)), Has.All.LessThanOrEqualTo(100f + 1e-3f));
            Assert.That(slots.Select(s => s.X), Has.All.EqualTo(0f).Within(1e-4f), "a wall faces forward");
        }

        [Test]
        public void Next_CyclesThroughAllFour()
        {
            var seen = new[] { FormationKind.Cluster }.ToList();
            for (var i = 0; i < 4; i++) seen.Add(Formation.Next(seen.Last()));
            Assert.That(seen, Is.EqualTo(new[] { FormationKind.Cluster, FormationKind.Line, FormationKind.Wedge, FormationKind.Wall, FormationKind.Cluster }));
        }
    }

    public class FleetGroupTests
    {
        private static float MinGap(Mothership.Sim.Fleet fleet, int[] ships) =>
            ships.SelectMany((a, i) => ships.Skip(i + 1).Select(b => Vector3.Distance(fleet.Positions[a], fleet.Positions[b]))).Min();

        [Test]
        public void GroupMove_SendsEachShipToItsOwnSlot()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 10).Select(_ => fleet.Spawn(Fighter())).ToArray();
            fleet.SetFormation(ships, FormationKind.Line);
            fleet.Order(OrderKind.Move, ships, new Vector3(2000f, 0f, 0f));
            Run(world, 60f);
            Assert.That(ships.Select(fleet.StateOf), Has.All.EqualTo(PlayerShipState.Idle));
            Assert.That(ships.Select(fleet.FormationOf), Has.All.EqualTo(FormationKind.Line));
            Assert.That(MinGap(fleet, ships), Is.GreaterThanOrEqualTo(2f * 12f), "spread out, nobody stacked");
            var centre = ships.Aggregate(Vector3.Zero, (sum, s) => sum + fleet.Positions[s]) / ships.Length;
            Assert.That(Vector3.Distance(centre, new Vector3(2000f, 0f, 0f)), Is.LessThan(30f));
        }

        [Test]
        public void ShipsOnTheSameSpot_PushApart_WithoutJumping()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 6).Select(_ => fleet.Spawn(Fighter())).ToArray();
            Run(world, 10f);
            foreach (var ship in ships)
            {
                fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(1000f, 0f, 1000f)); // one by one: all to the same point
            }

            var worstStep = 0f;
            for (var i = 0; i < 30 * 60; i++)
            {
                world.Step();
                foreach (var ship in ships)
                {
                    worstStep = System.Math.Max(worstStep, Vector3.Distance(fleet.PreviousPositions[ship], fleet.Positions[ship]));
                }
            }

            Assert.That(MinGap(fleet, ships), Is.GreaterThanOrEqualTo(2f * 12f * 0.95f));
            Assert.That(worstStep, Is.LessThanOrEqualTo(1.8f * 120f / 30f), "the push never teleports a ship");
        }

        [Test]
        public void ShipsInTheLandingLine_AreNotPushed()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 8).Select(_ => fleet.Spawn(Tanker())).ToArray();
            fleet.Order(OrderKind.Move, ships, new Vector3(1200f, 0f, 0f));
            Run(world, 80f);
            fleet.Order(OrderKind.Dock, ships);
            var checkedLine = false;
            for (var i = 0; i < 30 * 120; i++)
            {
                world.Step();
                foreach (var ship in ships)
                {
                    var id = fleet.RegistryId(ship);
                    var index = world.Bays.LineIndex(id);
                    if (fleet.StateOf(ship) == PlayerShipState.LandingLine && fleet.Positions[ship] == world.BayLineSpot(world.Bays.BayOf(id), index))
                    {
                        checkedLine = true; // it reached its exact line spot: nothing pushed it off
                    }
                }
            }

            Assert.That(checkedLine, Is.True);
            Assert.That(fleet.CountState(PlayerShipState.Docked), Is.EqualTo(8));
        }

        [Test]
        public void DockingAPushedShip_DoesNotJump()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var a = fleet.Spawn(Fighter());
            var b = fleet.Spawn(Fighter());
            fleet.Order(OrderKind.Move, new[] { a }, new Vector3(1500f, 0f, 800f));
            fleet.Order(OrderKind.Move, new[] { b }, new Vector3(1500f, 0f, -800f));
            Run(world, 30f);
            fleet.Order(OrderKind.Move, new[] { a }, new Vector3(1500f, 0f, 0f)); // both head for the same point
            fleet.Order(OrderKind.Move, new[] { b }, new Vector3(1500f, 0f, 0f));
            for (var i = 0; i < 30 * 30 && Vector3.Distance(fleet.Positions[a], fleet.Positions[b]) > 20f; i++)
            {
                world.Step();
            }

            Assert.That(fleet.StateOf(a), Is.EqualTo(PlayerShipState.Moving), "still flying while pushed");
            fleet.Order(OrderKind.Dock, new[] { a, b });
            var worstStep = 0f;
            for (var i = 0; i < 30 * 90; i++)
            {
                world.Step();
                foreach (var ship in new[] { a, b }.Where(s => fleet.StateOf(s) == PlayerShipState.Inbound))
                {
                    worstStep = System.Math.Max(worstStep, Vector3.Distance(fleet.PreviousPositions[ship], fleet.Positions[ship]));
                }
            }

            // On the way in nothing pushes a ship, so it never moves faster than its own speed.
            Assert.That(worstStep, Is.LessThanOrEqualTo(1.01f * 120f / 30f));
            Assert.That(fleet.CountState(PlayerShipState.Docked), Is.EqualTo(2));
        }

        [Test]
        public void APushedHoldingShip_StaysWhereItWasPushed()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var holder = fleet.Spawn(Fighter());
            var passer = fleet.Spawn(Fighter());
            fleet.Order(OrderKind.Move, new[] { holder }, new Vector3(1000f, 0f, 0f));
            fleet.Order(OrderKind.Move, new[] { passer }, new Vector3(1000f, 0f, 0f));
            Run(world, 40f);
            Assert.That(Vector3.Distance(fleet.Positions[holder], fleet.Positions[passer]), Is.GreaterThanOrEqualTo(2f * 12f * 0.95f));
            fleet.Order(OrderKind.Move, new[] { passer }, new Vector3(-1500f, 0f, 0f));
            Run(world, 5f);
            var pushedTo = fleet.Positions[holder];
            Run(world, 20f);
            Assert.That(fleet.Positions[holder], Is.EqualTo(pushedTo), "it yields and does not drift back");
        }
    }
}
