using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    /// <summary>Maintenance ships rescue stranded player ships as they rescue civilians, nearest first.</summary>
    public class FleetRescueTests
    {
        private static World WorldWith(params (int Slot, PartDef Part)[] parts) =>
            Setup(Config(start: 0), new[] { (Top, LaunchBay()) }.Concat(parts).ToArray()).Hub.World;

        private static bool StepUntil(World world, Func<bool> done, float seconds)
        {
            for (var i = 0; i < (int)(seconds * 30f); i++)
            {
                world.Step();
                if (done())
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A fighter with a short tank sent toward the point; it runs dry on the way.</summary>
        private static int Strand(World world, Vector3 toward, float fuelSeconds = 15f)
        {
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, toward);
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded, 120f), Is.True, "ran dry");
            return ship;
        }

        [Test]
        public void AStrandedPlayerShip_IsRefuelledByAMaintenanceShip()
        {
            var world = WorldWith((Port, Maintenance()));
            var ship = Strand(world, new Vector3(1500f, 0f, 4000f));
            var where = world.Fleet.Positions[ship];
            Assert.That(StepUntil(world, () => world.Fleet.RescuerOf(ship) >= 0, 2f), Is.True, "a rescuer is sent");
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) != PlayerShipState.Stranded, 300f), Is.True, "rescued");

            Assert.That(world.Fleet.FuelOf(ship), Is.EqualTo(1f));
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(where), "refuelled on the spot");
            Assert.That(world.Fleet.RescuerOf(ship), Is.EqualTo(-1));
        }

        [Test]
        public void TheNearestStrandedShip_GetsTheFirstRescuer()
        {
            var world = WorldWith(); // the maintenance dock comes once both are stranded
            var far = world.Fleet.Spawn(Fighter(fuelSeconds: 40f));
            var near = world.Fleet.Spawn(Fighter(fuelSeconds: 10f));
            world.Fleet.Order(OrderKind.Move, new[] { far, near }, new Vector3(1500f, 0f, 6000f));
            Assert.That(StepUntil(world, () => world.Fleet.CountState(PlayerShipState.Stranded) == 2, 120f), Is.True);
            world.Tree.Attach(ShipTree.HullNode, Port, Maintenance(), out _);
            Assert.That(StepUntil(world, () => world.Fleet.RescuerOf(near) >= 0, 2f), Is.True);
            Assert.That(world.Fleet.RescuerOf(near), Is.EqualTo(0), "the first maintenance ship dispatched goes to the nearer one");
            Assert.That(world.Fleet.RescuerOf(far), Is.Not.EqualTo(0));
        }

        [Test]
        public void AShipATankerServes_IsLeftToTheTanker()
        {
            var world = WorldWith((Port, Maintenance()));
            var tanker = world.Fleet.Spawn(Tanker());
            world.Fleet.Order(OrderKind.Move, new[] { tanker }, new Vector3(-1500f, 0f, 0f));
            Run(world, 60f);
            var ship = Strand(world, new Vector3(1500f, 0f, 4000f));
            world.Fleet.OrderOnShip(new[] { tanker }, ship); // applies before the next dispatch
            var rescuer = false;
            for (var i = 0; i < 30 * 300 && world.Fleet.StateOf(ship) == PlayerShipState.Stranded; i++)
            {
                world.Step();
                rescuer |= world.Fleet.RescuerOf(ship) >= 0;
            }

            Assert.That(rescuer, Is.False);
            Assert.That(world.Fleet.FuelCargoOf(tanker), Is.LessThan(4f), "the tanker did it");
        }

        [Test]
        public void RemovingTheMaintenanceDock_LeavesTheShipWaitingForAnotherRescuer()
        {
            var world = WorldWith((Port, Maintenance()));
            var ship = Strand(world, new Vector3(1500f, 0f, 4000f));
            Assert.That(StepUntil(world, () => world.Fleet.RescuerOf(ship) >= 0, 2f), Is.True);

            world.Tree.Detach(world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.Maintenance).Node);
            world.Step();
            Assert.That(world.Fleet.RescuerOf(ship), Is.EqualTo(-1));
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Stranded));

            world.Tree.Attach(ShipTree.HullNode, Port, Maintenance(), out _);
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Idle, 300f), Is.True, "the new dock's ships rescue it");
        }

        [Test]
        public void StrandedCivilians_AndPlayerShips_AreBothRescued()
        {
            var (_, hub) = Setup(Config(start: 100, fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            var world = hub.World;
            var ship = Strand(world, new Vector3(1500f, 0f, 4000f));
            var civilianRescued = false;
            for (var i = 0; i < 30 * 600 && !(civilianRescued && world.Fleet.StateOf(ship) == PlayerShipState.Idle); i++)
            {
                world.Step();
                civilianRescued |= Enumerable.Range(0, hub.Count).Any(s => hub.RescuerOf(s) >= 0);
            }

            Assert.That(civilianRescued, Is.True);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
        }

        [Test]
        public void ARescueOvertakenByATanker_DoesNotRefuelTheShipFromAfar()
        {
            // Slow maintenance ships, so the first one is still on its way when the ship runs dry again elsewhere.
            var config = Config(start: 0);
            config.MaintenanceSpeed = 20f;
            var world = Setup(config, (Top, LaunchBay())).Hub.World; // the dock comes once the tanker is almost there
            var ship = Strand(world, new Vector3(1500f, 0f, 4000f));
            var tanker = world.Fleet.Spawn(Tanker());
            world.Fleet.Order(OrderKind.Move, new[] { tanker }, world.Fleet.Positions[ship] + new Vector3(60f, 0f, 0f));
            Assert.That(StepUntil(world, () => world.Fleet.IsVisible(tanker)
                && Vector3.Distance(world.Fleet.Positions[tanker], world.Fleet.Positions[ship]) < 400f, 300f), Is.True);
            world.Tree.Attach(ShipTree.HullNode, Port, Maintenance(), out _);
            Assert.That(StepUntil(world, () => world.Fleet.RescuerOf(ship) >= 0, 2f), Is.True, "a maintenance ship is on its way");

            Assert.That(StepUntil(world, () => world.Fleet.StateOf(tanker) == PlayerShipState.Idle, 30f), Is.True);
            world.Fleet.OrderOnShip(new[] { tanker }, ship);
            Assert.That(StepUntil(world, () => world.Fleet.MissionOf(tanker) == ShipMission.None, 30f), Is.True, "the tanker filled it");
            Assert.That(world.Fleet.RescuerOf(ship), Is.EqualTo(-1), "the rescue is off");

            // It flies away and runs dry again before the maintenance ship reaches its old spot.
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(-4000f, 0f, 4000f));
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded, 60f), Is.True);
            var hub = world.Hub;
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) != PlayerShipState.Stranded, 600f), Is.True, "rescued again");
            Assert.That(world.Fleet.FuelOf(ship), Is.EqualTo(1f));
            var nearest = Enumerable.Range(0, hub.MaintenanceCount)
                .Min(i => Vector3.Distance(hub.MaintenancePosition(i), world.Fleet.Positions[ship]));
            Assert.That(nearest, Is.LessThan(50f), "by a maintenance ship at its side");
        }
    }
}
