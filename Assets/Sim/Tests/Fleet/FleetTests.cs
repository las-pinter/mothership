using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Hub;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    public class FleetTests
    {
        internal static ShipClassDef Fighter(float fuelSeconds = 120f) => new ShipClassDef("fighter", "Fighter", ShipRole.Fighter, SizeClass.Small, 120f, fuelSeconds);
        internal static ShipClassDef Miner() => new ShipClassDef("miner", "Miner", ShipRole.Miner, SizeClass.Medium, 60f, 240f, cargo: 10);
        internal static ShipClassDef Tanker() => new ShipClassDef("tanker", "Tanker", ShipRole.Tanker, SizeClass.Medium, 50f, 300f, fuelCargoTanks: 4, pumpSecondsPerTank: 5f);

        /// <summary>A world with the bay hull, a Launch Bay on top and no civilians.</summary>
        internal static (ShipTree Tree, World World) Setup(int maxPlayers = 100, bool launchBay = true)
        {
            var config = Config(start: 0);
            config.MaxPlayerShips = maxPlayers;
            var (tree, hub) = launchBay ? HubTestKit.Setup(config, (Top, LaunchBay())) : HubTestKit.Setup(config);
            return (tree, hub.World);
        }

        internal static void Run(World world, float seconds)
        {
            for (var i = 0; i < (int)(seconds * 30f); i++)
            {
                world.Step();
            }
        }

        private static int LaunchBayId(World world) => world.Bays.Bays.Single(b => b.Def.Class == BayClass.MilitaryUtility).Id;

        [Test]
        public void Spawn_StartsDocked_AndLaunchesThroughTheLaunchBay()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ship = fleet.Spawn(Fighter());
            Assert.That(ship, Is.EqualTo(0));
            Assert.That(fleet.IsVisible(ship), Is.False);
            Assert.That(world.Bays.BayOf(fleet.RegistryId(ship)), Is.EqualTo(LaunchBayId(world)));

            Run(world, 1.2f); // a Small ship launches in 1 s
            Assert.That(fleet.IsVisible(ship), Is.True);
            Run(world, 5f);
            Assert.That(fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            var bay = world.Bays.Get(LaunchBayId(world)).Launch.Position;
            Assert.That(Vector3.Distance(fleet.Positions[ship], bay), Is.InRange(100f, 200f), "it waits just outside the bay");
        }

        [Test]
        public void Spawn_TakesItsCrew_AndNeedsEnough()
        {
            var config = Config(start: 3);
            var world = HubTestKit.Setup(config, (Top, LaunchBay())).Hub.World;
            var crewed = new ShipClassDef("tanker", "Tanker", ShipRole.Tanker, SizeClass.Medium, 50f, 300f, crew: 2);

            var first = world.Fleet.Spawn(crewed);
            var canSecond = world.Fleet.CanSpawn(crewed);
            var second = world.Fleet.Spawn(crewed);

            Assert.That(first, Is.EqualTo(0));
            Assert.That(world.Hub.Population, Is.EqualTo(1));
            Assert.That(canSecond, Is.False);
            Assert.That(second, Is.EqualTo(-1));
        }

        [Test]
        public void Spawn_NeedsALaunchBay_AndStopsAtTheCap()
        {
            var noBay = Setup(launchBay: false).World;
            Assert.That(noBay.Fleet.CanSpawn(Fighter()), Is.False, "civilian bays do not count");
            Assert.That(noBay.Fleet.Spawn(Fighter()), Is.EqualTo(-1));

            var (_, world) = Setup(maxPlayers: 3);
            Assert.That(Enumerable.Range(0, 4).Select(_ => world.Fleet.Spawn(Tanker())), Is.EqualTo(new[] { 0, 1, 2, -1 }));
            Assert.That(world.Fleet.Count, Is.EqualTo(3), "docked ships count against the cap");
        }

        [Test]
        public void Orders_ApplyAtTheNextStep()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Run(world, 5f);
            var before = world.Fleet.Positions[ship];
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(2000f, 0f, 0f));
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "nothing happens until the next step");
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(before));
            world.Step();
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Moving));
        }

        [Test]
        public void Move_ArrivesAndHolds()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Run(world, 5f);
            var goal = new Vector3(1500f, 0f, 1500f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            Run(world, 40f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(goal));
            Assert.That(world.Fleet.FuelOf(ship), Is.LessThan(1f), "moving burns fuel");
        }

        [Test]
        public void MoveOrder_ToADockedShip_LaunchesItFirst()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            var goal = new Vector3(-1500f, 0f, 800f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            Run(world, 40f);
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(goal));
        }

        [Test]
        public void EmptyTank_StopsTheShip_AndOrdersWait()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 10f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(5000f, 0f, 0f));
            Run(world, 20f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Stranded));
            Assert.That(world.Fleet.FuelOf(ship), Is.EqualTo(0f));
            var stopped = world.Fleet.Positions[ship];

            world.Fleet.Order(OrderKind.Move, new[] { ship }, Vector3.Zero);
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            Run(world, 5f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Stranded));
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(stopped));
        }

        [Test]
        public void Dock_LandsInALaunchBay_Refuels_AndWaitsForLaunch()
        {
            var (_, world) = Setup();
            var fleet = world.Fleet;
            var ship = fleet.Spawn(Tanker());
            fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(2500f, 0f, 0f));
            Run(world, 60f);
            Assert.That(fleet.FuelOf(ship), Is.LessThan(1f));

            fleet.Order(OrderKind.Dock, new[] { ship });
            var usedBay = -1;
            for (var i = 0; i < 30 * 120 && fleet.StateOf(ship) != PlayerShipState.Docked; i++)
            {
                world.Step();
                if (fleet.StateOf(ship) == PlayerShipState.Landing)
                {
                    usedBay = world.Bays.BayOf(fleet.RegistryId(ship));
                }
            }

            Assert.That(fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Docked));
            Assert.That(usedBay, Is.EqualTo(LaunchBayId(world)), "military/utility bays only");
            Assert.That(fleet.FuelOf(ship), Is.EqualTo(1f));
            Run(world, 10f);
            Assert.That(fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Docked), "stays inside until launched");

            fleet.Order(OrderKind.Launch, new[] { ship });
            Run(world, 5f);
            Assert.That(fleet.IsVisible(ship), Is.True);
        }

        [Test]
        public void WithoutALaunchBay_DockingShipsHold_UntilOneIsBuilt()
        {
            var (tree, world) = Setup();
            var fleet = world.Fleet;
            var ship = fleet.Spawn(Fighter());
            fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(2000f, 0f, 0f));
            Run(world, 25f);
            var node = world.Bays.Get(LaunchBayId(world)).Node;
            tree.Detach(node);
            fleet.Order(OrderKind.Dock, new[] { ship });
            Run(world, 10f);
            Assert.That(fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            var held = fleet.Positions[ship];
            Run(world, 5f);
            Assert.That(fleet.Positions[ship], Is.EqualTo(held), "it holds in place");

            Assert.That(tree.Attach(ShipTree.HullNode, Top, LaunchBay(), out _), Is.EqualTo(AttachResult.Ok));
            Run(world, 60f);
            Assert.That(fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Docked));
        }

        [Test]
        public void RemovingTheLaunchBay_KeepsWaitingShipsInside()
        {
            var (tree, world) = Setup();
            var fleet = world.Fleet;
            var ships = Enumerable.Range(0, 6).Select(_ => fleet.Spawn(Tanker())).ToArray();
            world.Step();
            tree.Detach(world.Bays.Get(LaunchBayId(world)).Node);
            Run(world, 10f);
            Assert.That(ships.Select(fleet.StateOf), Has.All.EqualTo(PlayerShipState.Docked));
        }

        [Test]
        public void PlayerShips_AndCivilians_ShareTheLaunchBay()
        {
            var config = Config(start: 200);
            var (_, hub) = HubTestKit.Setup(config, (Top, LaunchBay()));
            var world = hub.World;
            for (var i = 0; i < 20; i++)
            {
                world.Fleet.Spawn(Fighter());
            }

            Run(world, 120f);
            Assert.That(Enumerable.Range(0, 20).Count(s => world.Fleet.IsVisible(s)), Is.EqualTo(20));
            for (var ship = 0; ship < hub.Count; ship++)
            {
                Assert.That(hub.Bays.BayOf(ship) < 0 || hub.Bays.Exists(hub.Bays.BayOf(ship)));
            }
        }
    }
}
