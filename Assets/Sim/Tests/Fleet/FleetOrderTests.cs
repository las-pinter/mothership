using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    /// <summary>Orders that arrive in the middle of launching, landing or stranding.</summary>
    public class FleetOrderTests
    {
        private static void StepUntil(World world, System.Func<bool> done, float seconds = 120f)
        {
            for (var i = 0; i < (int)(seconds * 30f) && !done(); i++)
            {
                world.Step();
            }

            Assert.That(done(), Is.True, "condition reached");
        }

        [Test]
        public void DockWhileWaitingToLaunch_StaysInside()
        {
            var (_, world) = Setup();
            var ships = Enumerable.Range(0, 4).Select(_ => world.Fleet.Spawn(Tanker())).ToArray();
            world.Step();
            var waiting = ships.First(s => world.Fleet.StateOf(s) == PlayerShipState.WaitingLaunch);
            world.Fleet.Order(OrderKind.Dock, new[] { waiting });
            Run(world, 10f);
            Assert.That(world.Fleet.StateOf(waiting), Is.EqualTo(PlayerShipState.Docked));
            Assert.That(world.Bays.BayOf(world.Fleet.RegistryId(waiting)), Is.EqualTo(-1));
        }

        [Test]
        public void MoveWhileLaunching_FliesToThePointAfterLaunch()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Tanker());
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Launching);
            var goal = new Vector3(1200f, 0f, -900f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            Run(world, 120f); // out radially on the far side of the bay, then around the ship
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(goal));
        }

        [Test]
        public void MoveWhileLanding_FinishesLanding_ThenLaunchesToThePoint()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Tanker());
            Run(world, 6f);
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Landing);
            var goal = new Vector3(-1000f, 0f, 1000f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            var docked = false;
            StepUntil(world, () =>
            {
                docked |= world.Fleet.StateOf(ship) == PlayerShipState.Docked
                    || world.Fleet.StateOf(ship) == PlayerShipState.WaitingLaunch;
                return world.Fleet.Positions[ship] == goal;
            });
            Assert.That(docked, Is.True, "it landed first");
        }

        [Test]
        public void StrandedOnTheWayIn_LeavesTheBayLine()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 30f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(2500f, 0f, 0f));
            Run(world, 25f);
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded);
            Assert.That(world.Bays.BayOf(world.Fleet.RegistryId(ship)), Is.EqualTo(-1));
        }

        [Test]
        public void AHundredShips_LaunchMoveAndDock()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 100).Select(i => fleet.Spawn(i % 3 == 0 ? Fighter() : i % 3 == 1 ? Miner() : Tanker())).ToArray();
            Assert.That(ships, Has.None.EqualTo(-1));
            fleet.Order(OrderKind.Move, ships, new Vector3(1500f, 0f, 0f));
            Run(world, 400f);
            Assert.That(ships.Select(fleet.StateOf), Has.All.EqualTo(PlayerShipState.Idle), "all arrived at their slots");
            var centre = ships.Aggregate(Vector3.Zero, (sum, s) => sum + fleet.Positions[s]) / ships.Length;
            Assert.That(Vector3.Distance(centre, new Vector3(1500f, 0f, 0f)), Is.LessThan(100f));
            fleet.Order(OrderKind.Dock, ships);
            Run(world, 600f);
            Assert.That(fleet.CountState(PlayerShipState.Docked), Is.EqualTo(100));
        }

        [Test]
        public void ADockingShip_ReachesTheBayDoor_BeforeItDisappears()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 6).Select(i => fleet.Spawn(i < 4 ? Fighter(fuelSeconds: 1000f) : Tanker())).ToArray();
            Assert.That(ships, Has.None.EqualTo(-1));
            fleet.Order(OrderKind.Move, ships, new Vector3(1200f, 0f, 0f));
            Run(world, 120f);
            fleet.Order(OrderKind.Dock, ships);

            var last = new Vector3[ships.Length];
            var worst = 0f;
            for (var step = 0; step < 30 * 240 && fleet.CountState(PlayerShipState.Docked) < ships.Length; step++)
            {
                for (var i = 0; i < ships.Length; i++)
                {
                    if (fleet.IsVisible(ships[i]))
                    {
                        last[i] = fleet.Positions[ships[i]];
                    }
                }

                world.Step();
                for (var i = 0; i < ships.Length; i++)
                {
                    if (!fleet.IsVisible(ships[i]) && last[i] != Vector3.Zero)
                    {
                        worst = System.Math.Max(worst, world.Bays.Bays.Min(b => Vector3.Distance(b.Launch.Position, last[i])));
                        last[i] = Vector3.Zero;
                    }
                }
            }

            Assert.That(fleet.CountState(PlayerShipState.Docked), Is.EqualTo(ships.Length));
            Assert.That(worst, Is.LessThan(1f), "metres from a bay door in the last step it was seen");
        }

        [Test]
        public void AMove_FliesStraight_WhenTheLineMissesTheShip()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 1000f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(1500f, 0f, 0f));
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));

            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(1500f, 0f, 1500f));
            for (var i = 0; i < 30 * 20; i++)
            {
                world.Step();
                Assert.That(world.Fleet.Positions[ship].X, Is.EqualTo(1500f).Within(0.5f), "no detour around the ship");
            }

            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(new Vector3(1500f, 0f, 1500f)));
        }

        [Test]
        public void AMoveAcrossTheShip_SkirtsTheHull_InsideTheCivilianOrbit()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 1000f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(0f, 0f, -1500f));
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));

            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(0f, 0f, 1500f));
            var closest = float.PositiveInfinity;
            var last = new Vector2(0f, -1500f);
            var hull = Footprint.Of(world.Tree, 0f); // the boxes themselves; a step may cut a corner of the margin
            for (var i = 0; i < 30 * 60; i++)
            {
                world.Step();
                var p = world.Fleet.Positions[ship];
                var plane = new Vector2(p.X, p.Z);
                Assert.That(Footprint.LengthInside(hull, last, plane), Is.LessThan(0.01f), "no step through the hull");
                closest = System.Math.Min(closest, plane.Length());
                last = plane;
            }

            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(new Vector3(0f, 0f, 1500f)));
            Assert.That(closest, Is.LessThan(world.Clearance - 50f), "passes closer than the civilian orbit");
        }

        [Test]
        public void SameOrders_GiveTheSameFleet()
        {
            Vector3[] Once()
            {
                var (_, hub) = Setup(Config(start: 200), (Starboard, DropOff(20)), (Top, LaunchBay()));
                var world = hub.World;
                var ships = Enumerable.Range(0, 10).Select(_ => world.Fleet.Spawn(Fighter())).ToArray();
                Run(world, 20f);
                world.Fleet.Order(OrderKind.Move, ships.Take(5).ToArray(), new Vector3(900f, 0f, 900f));
                world.Fleet.Order(OrderKind.Dock, ships.Skip(5).ToArray());
                Run(world, 60f);
                return world.Fleet.Positions.Take(world.Fleet.Count).ToArray();
            }

            Assert.That(Once(), Is.EqualTo(Once()));
        }
    }
}
