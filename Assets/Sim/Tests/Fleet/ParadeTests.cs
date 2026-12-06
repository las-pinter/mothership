using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    /// <summary>The parade: where ships without orders go, how blocks fill and close up, and what takes a ship out.</summary>
    public class ParadeTests
    {
        private static void StepUntil(World world, System.Func<bool> done, float seconds = 120f)
        {
            for (var i = 0; i < (int)(seconds * 30f) && !done(); i++)
            {
                world.Step();
            }

            Assert.That(done(), Is.True, "condition reached; " + Describe(world));
        }

        private static string Describe(World world) => string.Join("; ", Enumerable.Range(0, world.Fleet.Count).Select(s =>
        {
            world.Fleet.TryGetParadeSlot(s, out var slot);
            return $"#{s} {world.Fleet.ClassOf(s).Role} {world.Fleet.StateOf(s)} at {world.Fleet.Positions[s]} index {world.Fleet.ParadeIndexOf(s)} slot {slot}";
        }));

        private static Vector3 Slot(World world, ShipRole role, int index, int miners = 0) =>
            new ParadeLayout(world.Footprint, new HubConfig()).Slot(role, index, miners);

        private static bool Holds(World world, int ship) =>
            world.Fleet.HoldsParade(ship) && world.Fleet.TryGetParadeSlot(ship, out var slot)
            && Vector3.Distance(world.Fleet.Positions[ship], slot) < 1f;

        [Test]
        public void ALaunchedFighterWithoutAnOrder_FliesToFighterSlot0()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => Holds(world, ship));
            Assert.That(world.Fleet.ParadeIndexOf(ship), Is.Zero);
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(Slot(world, ShipRole.Fighter, 0)));
        }

        [Test]
        public void ThreeFighters_TakeSlots0To2_InLaunchOrder()
        {
            var (_, world) = Setup();
            var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter())).ToArray();
            StepUntil(world, () => ships.All(s => Holds(world, s)));
            Assert.That(ships.Select(world.Fleet.ParadeIndexOf).OrderBy(i => i), Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void WhenTheFirstLeaves_TheOthersMoveUp()
        {
            var (_, world) = Setup();
            var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter())).ToArray();
            StepUntil(world, () => ships.All(s => Holds(world, s)));
            var first = ships.Single(s => world.Fleet.ParadeIndexOf(s) == 0);
            var rest = ships.Where(s => s != first).OrderBy(world.Fleet.ParadeIndexOf).ToArray();

            world.Fleet.Order(OrderKind.Move, new[] { first }, new Vector3(0f, 0f, -1500f));
            world.Step();
            Assert.That(world.Fleet.InParade(first), Is.False, "a move order takes it out");
            Assert.That(rest.Select(world.Fleet.ParadeIndexOf), Is.EqualTo(new[] { 0, 1 }));
            StepUntil(world, () => rest.All(s => Holds(world, s)));
            Assert.That(world.Fleet.Positions[rest[0]], Is.EqualTo(Slot(world, ShipRole.Fighter, 0)));
            Assert.That(world.Fleet.Positions[rest[1]], Is.EqualTo(Slot(world, ShipRole.Fighter, 1)));
        }

        [Test]
        public void AfterAMoveOrder_AShipHoldsAtThePoint()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => Holds(world, ship));
            var point = new Vector3(0f, 0f, -1500f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, point);
            StepUntil(world, () => world.Fleet.Positions[ship] == point);
            Run(world, 10f);
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(point), "it does not go back to the parade");
            Assert.That(world.Fleet.InParade(ship), Is.False);
        }

        [Test]
        public void AParadeOrder_OnADockedTanker_LaunchesItToAUtilitySlot()
        {
            var (_, world) = Setup();
            var tanker = world.Fleet.Spawn(Tanker());
            world.Fleet.Order(OrderKind.Dock, new[] { tanker });
            StepUntil(world, () => world.Fleet.StateOf(tanker) == PlayerShipState.Docked);

            world.Fleet.Order(OrderKind.Parade, new[] { tanker });
            StepUntil(world, () => Holds(world, tanker));
            Assert.That(world.Fleet.Positions[tanker], Is.EqualTo(Slot(world, ShipRole.Tanker, 0)));
        }

        [Test]
        public void AParadeOrder_BringsAMovedShipBack()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(0f, 0f, -1500f));
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Idle);
            Assert.That(world.Fleet.InParade(ship), Is.False);

            world.Fleet.Order(OrderKind.Parade, new[] { ship });
            StepUntil(world, () => Holds(world, ship));
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(Slot(world, ShipRole.Fighter, 0)));
        }

        [Test]
        public void MinersAndTankers_ShareTheSternBlock_TankersBehindTheMiners()
        {
            var (_, world) = Setup();
            var miner = world.Fleet.Spawn(Miner());
            var tanker = world.Fleet.Spawn(Tanker());
            StepUntil(world, () => Holds(world, miner) && Holds(world, tanker));
            Assert.That(world.Fleet.Positions[miner], Is.EqualTo(Slot(world, ShipRole.Miner, 0)));
            Assert.That(world.Fleet.Positions[tanker], Is.EqualTo(Slot(world, ShipRole.Tanker, 0, miners: 1)));

            world.Fleet.Order(OrderKind.Move, new[] { miner }, new Vector3(0f, 0f, 1500f));
            StepUntil(world, () => Holds(world, tanker) && world.Fleet.Positions[tanker] == Slot(world, ShipRole.Tanker, 0));
        }

        [Test]
        public void AParadeOrder_WhileLanding_FinishesLanding_ThenLaunchesToItsSlot()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => Holds(world, ship));
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Landing);

            world.Fleet.Order(OrderKind.Parade, new[] { ship });
            var landed = false;
            StepUntil(world, () =>
            {
                landed |= !world.Fleet.IsVisible(ship);
                return Holds(world, ship);
            });
            Assert.That(landed, Is.True, "it finished landing first");
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(Slot(world, ShipRole.Fighter, 0)));
        }

        [Test]
        public void AStrandedShip_LeavesTheParade()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 8f));
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded, 60f);
            Assert.That(world.Fleet.InParade(ship), Is.False);
        }

        [Test]
        public void WhenTheOutlineGrows_ParadeShipsMoveToTheNewSlots()
        {
            var (tree, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => Holds(world, ship));
            var before = world.Fleet.Positions[ship];

            var block = Mothership.Sim.Tests.Parts.TestShapes.Block("bow-block", SizeClass.Medium, SizeClass.Small);
            Assert.That(tree.Attach(ShipTree.HullNode, Starboard, block, out _), Is.EqualTo(AttachResult.Ok), "a part sticks out of the bow (+X)");
            StepUntil(world, () => Holds(world, ship) && world.Fleet.Positions[ship] != before);
            Assert.That(world.Fleet.Positions[ship].X, Is.GreaterThan(before.X), "the fighter block moved forward");
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(Slot(world, ShipRole.Fighter, 0)));
        }

        [Test]
        public void TheSameInputs_GiveTheSameParade()
        {
            Vector3[] Play()
            {
                var (_, world) = Setup();
                for (var i = 0; i < 6; i++)
                {
                    world.Fleet.Spawn(i % 2 == 0 ? Fighter() : Miner());
                }

                Run(world, 40f);
                world.Fleet.Order(OrderKind.Move, new[] { 0 }, new Vector3(500f, 0f, -1500f));
                Run(world, 40f);
                return world.Fleet.Positions.Take(world.Fleet.Count).ToArray();
            }

            Assert.That(Play(), Is.EqualTo(Play()));
        }
    }
}
