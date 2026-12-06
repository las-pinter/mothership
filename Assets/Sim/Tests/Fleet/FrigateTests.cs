using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Hub;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    public class FrigateTests
    {
        private static ShipClassDef Frigate(float fuelSeconds = 600f) =>
            new ShipClassDef("frigate", "Frigate", ShipRole.Frigate, SizeClass.Large, 50f, fuelSeconds, crew: 10, buildSeconds: 5f);

        /// <summary>A Frigate Factory like the content one: builds frigates, one open platform berth at its exit.</summary>
        private static PartDef FrigateFactory()
        {
            var block = TestShapes.Block("frigate-factory", SizeClass.Small, SizeClass.Small);
            var exit = new Pose(new Vector3(0f, 0f, 150f), Quaternion.Identity);
            return new PartDef(block.Id, block.Name, block.Kind, block.Size, block.Slots, block.Boxes,
                new FacilityDef(FacilityType.Platform, 1, 5f, 0, 0, exit),
                factory: new FactoryDef(new[] { ShipRole.Frigate }, exit));
        }

        private static (World World, int Factory) Setup(int civilians = 20, bool platform = true, bool dockArm = false)
        {
            var parts = new System.Collections.Generic.List<(int, PartDef)> { (Top, LaunchBay()) };
            if (dockArm)
            {
                parts.Add((Port, Dock(12)));
            }

            var (tree, hub) = HubTestKit.Setup(Config(start: civilians), parts.ToArray());
            var factory = -1;
            if (platform)
            {
                Assert.That(tree.Attach(ShipTree.HullNode, Starboard, FrigateFactory(), out factory), Is.EqualTo(AttachResult.Ok));
            }

            hub.World.Step();
            return (hub.World, factory);
        }

        private static bool StepUntil(World world, System.Func<bool> done, float seconds)
        {
            for (var i = 0; i < seconds * 30f; i++)
            {
                if (done())
                {
                    return true;
                }

                world.Step();
            }

            return done();
        }

        [Test]
        public void BuiltFrigate_AppearsOutside_AtTheFactoryExit()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Frigate());

            StepUntil(world, () => world.Fleet.Count == 1, 10f);

            var exit = world.Tree.Factories().Single().Exit.Position;
            Assert.That(world.Fleet.IsVisible(0), Is.True);
            Assert.That(Vector3.Distance(world.Fleet.Positions[0], exit), Is.LessThan(1f));
            Assert.That(world.Fleet.InParade(0), Is.True, "without an order it leaves for the parade");

            Assert.That(StepUntil(world, () => world.Fleet.HoldsParade(0), 60f), Is.True, "it reached its slot");
            var flank = new ParadeLayout(world.Footprint, new HubConfig()).Slot(ShipRole.Frigate, 0);
            Assert.That(Vector3.Distance(world.Fleet.Positions[0], flank), Is.LessThan(1f), "the first frigate's flank slot");
            Assert.That(world.Hub.Population, Is.EqualTo(10));
        }

        [Test]
        public void Frigate_DocksAtThePlatform_AndRefuels_NeverAtABay()
        {
            var (world, _) = Setup();
            var frigate = world.Fleet.Spawn(Frigate(fuelSeconds: 200f));
            world.Fleet.Order(OrderKind.Move, new[] { frigate }, new Vector3(3000f, 0f, 2000f));
            StepUntil(world, () => world.Fleet.StateOf(frigate) == PlayerShipState.Idle && world.Fleet.FuelOf(frigate) < 0.9f, 200f);
            var fuelBefore = world.Fleet.FuelOf(frigate);
            var platform = world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.Platform).Node;
            var usedBay = false;
            var berthedThere = false;

            world.Fleet.Order(OrderKind.Dock, new[] { frigate });
            StepUntil(world, () =>
            {
                usedBay |= world.Bays.BayOf(world.Fleet.RegistryId(frigate)) >= 0;
                berthedThere |= world.Facilities.FacilityOf(world.Fleet.RegistryId(frigate)) == platform
                    && world.Fleet.StateOf(frigate) == PlayerShipState.Berthed;
                return world.Fleet.FuelOf(frigate) >= 1f;
            }, 300f);

            Assert.That(fuelBefore, Is.LessThan(0.9f));
            Assert.That(berthedThere, Is.True);
            Assert.That(world.Fleet.FuelOf(frigate), Is.EqualTo(1f));
            Assert.That(usedBay, Is.False);
        }

        [Test]
        public void WithoutAPlatform_TheFrigateDocksAtADockArm()
        {
            var (world, _) = Setup(civilians: 20, platform: false, dockArm: true);
            var frigate = world.Fleet.Spawn(Frigate());
            var dock = world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.Dock).Node;
            var berthed = false;

            world.Fleet.Order(OrderKind.Dock, new[] { frigate });
            StepUntil(world, () => berthed = world.Fleet.StateOf(frigate) == PlayerShipState.Berthed
                && world.Facilities.FacilityOf(world.Fleet.RegistryId(frigate)) == dock, 300f);

            Assert.That(berthed, Is.True);
        }

        [Test]
        public void WithADockArmAndAPlatform_TheFrigateTakesTheNearer()
        {
            var (world, _) = Setup(dockArm: true);
            var dock = world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.Dock).Node;
            var frigate = world.Fleet.Spawn(Frigate());
            var nearDock = world.FacilityLineSpot(dock, 0) + new Vector3(-300f, 0f, 0f);
            world.Fleet.Order(OrderKind.Move, new[] { frigate }, nearDock);
            StepUntil(world, () => world.Fleet.StateOf(frigate) == PlayerShipState.Idle
                && Vector3.Distance(world.Fleet.Positions[frigate], nearDock) < 100f, 300f);

            world.Fleet.Order(OrderKind.Dock, new[] { frigate });
            world.Step();

            Assert.That(world.Facilities.FacilityOf(world.Fleet.RegistryId(frigate)), Is.EqualTo(dock));
        }

        [Test]
        public void WithNoBerth_TheFrigateHolds_AndNeverTakesALaunchBay()
        {
            var (world, _) = Setup(platform: false);
            var frigate = world.Fleet.Spawn(Frigate());

            world.Fleet.Order(OrderKind.Dock, new[] { frigate });
            FleetTests.Run(world, 10f);

            Assert.That(world.Fleet.StateOf(frigate), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(world.Bays.BayOf(world.Fleet.RegistryId(frigate)), Is.LessThan(0));
        }

        [Test]
        public void Civilians_NeverUseThePlatform()
        {
            var (world, _) = Setup(civilians: 100, dockArm: true);
            var platform = world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.Platform).Node;
            var used = false;

            for (var i = 0; i < 30 * 300; i++)
            {
                world.Step();
                for (var ship = 0; ship < world.Hub.Count && !used; ship++)
                {
                    used = world.Facilities.FacilityOf(ship) == platform;
                }
            }

            Assert.That(used, Is.False);
        }

        [Test]
        public void AddedFrigate_NeedsNoBay_AndStartsAtTheFactoryExit()
        {
            var (world, _) = Setup();
            var noBayWorld = HubTestKit.Setup(Config(start: 20)).Hub.World;

            var frigate = world.Fleet.Spawn(Frigate());
            var lone = noBayWorld.Fleet.Spawn(Frigate());

            Assert.That(Vector3.Distance(world.Fleet.Positions[frigate], world.Tree.Factories().Single().Exit.Position), Is.LessThan(1f));
            Assert.That(lone, Is.EqualTo(0), "no factory and no bay: it appears just outside the hull");
            Assert.That(noBayWorld.Fleet.Positions[lone].X, Is.EqualTo(noBayWorld.Clearance).Within(1f));
        }

        [Test]
        public void Frigate_TakesMoveAndGuardOrders()
        {
            var (world, _) = Setup();
            var frigate = world.Fleet.Spawn(Frigate());
            var target = new Vector3(2500f, 0f, -1500f);

            world.Fleet.Order(OrderKind.Move, new[] { frigate }, target);
            var arrived = StepUntil(world, () => world.Fleet.StateOf(frigate) == PlayerShipState.Idle
                && Vector3.Distance(world.Fleet.Positions[frigate], target) < 100f, 200f);
            world.Fleet.Order(OrderKind.Guard, new[] { frigate });
            world.Step();

            Assert.That(arrived, Is.True);
            Assert.That(world.Fleet.MissionOf(frigate), Is.EqualTo(ShipMission.Guard));
        }

        [Test]
        public void Frigate_EscortsAnotherShip()
        {
            var (world, _) = Setup();
            var frigate = world.Fleet.Spawn(Frigate());
            var lead = world.Fleet.Spawn(Frigate());
            world.Fleet.Order(OrderKind.Move, new[] { lead }, new Vector3(2500f, 0f, 2500f));

            world.Fleet.OrderOnShip(new[] { frigate }, lead);
            FleetTests.Run(world, 120f);

            Assert.That(world.Fleet.MissionOf(frigate), Is.EqualTo(ShipMission.Escort));
            Assert.That(Vector3.Distance(world.Fleet.Positions[frigate], world.Fleet.Positions[lead]), Is.LessThan(400f));
        }
    }
}
