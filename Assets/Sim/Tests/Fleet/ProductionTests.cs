using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Hub;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    public class ProductionTests
    {
        private static ShipClassDef Fighter() =>
            new ShipClassDef("fighter", "Fighter", ShipRole.Fighter, SizeClass.Small, 120f, 120f, crew: 1, buildSeconds: 10f);

        private static ShipClassDef Tanker() =>
            new ShipClassDef("tanker", "Tanker", ShipRole.Tanker, SizeClass.Medium, 50f, 300f, fuelCargoTanks: 4, pumpSecondsPerTank: 5f,
                crew: 2, buildSeconds: 20f);

        internal static PartDef FactoryPart(params ShipRole[] builds)
        {
            var block = TestShapes.Block("factory", SizeClass.Small, SizeClass.Small);
            return new PartDef(block.Id, block.Name, block.Kind, block.Size, block.Slots, block.Boxes,
                factory: new FactoryDef(builds, new Pose(new Vector3(0f, 0f, 120f), Quaternion.Identity)));
        }

        private static (World World, int Factory) Setup(int civilians = 20, bool launchBay = true, bool asSite = false)
        {
            var parts = launchBay ? new[] { (Top, LaunchBay()) } : new (int, PartDef)[0];
            var (tree, hub) = HubTestKit.Setup(Config(start: civilians), parts);
            Assert.That(tree.Attach(ShipTree.HullNode, Starboard, FactoryPart(ShipRole.Fighter, ShipRole.Tanker), out var node, asSite),
                Is.EqualTo(AttachResult.Ok));
            return (hub.World, node);
        }

        private static float SecondsUntil(World world, System.Func<bool> done, float limit = 300f)
        {
            var steps = 0;
            while (!done() && steps < limit * 30f)
            {
                world.Step();
                steps++;
            }

            return steps * world.StepSeconds;
        }

        [Test]
        public void Queue_BuildsOneAtATime_InOrder_WithTheClassBuildTimes()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Fighter());
            world.Production.Enqueue(factory, Tanker());

            var first = SecondsUntil(world, () => world.Fleet.Count == 1);
            var firstRole = world.Fleet.ClassOf(0).Role;
            var second = SecondsUntil(world, () => world.Fleet.Count == 2);

            Assert.That(first, Is.EqualTo(10f).Within(0.1f));
            Assert.That(firstRole, Is.EqualTo(ShipRole.Fighter));
            Assert.That(second, Is.EqualTo(20f).Within(0.1f));
            Assert.That(world.Hub.Population, Is.EqualTo(17), "crew 1 + 2");
        }

        [Test]
        public void Release_IsTimed_FromTheLastFinishedShip()
        {
            var (world, factory) = Setup();
            var never = world.Production.SecondsSinceRelease(factory);
            world.Production.Enqueue(factory, Fighter());
            SecondsUntil(world, () => world.Fleet.Count == 1);

            FleetTests.Run(world, 2f);

            Assert.That(never, Is.EqualTo(float.PositiveInfinity));
            Assert.That(world.Production.SecondsSinceRelease(factory), Is.EqualTo(2f).Within(0.1f));
        }

        [Test]
        public void Crew_IsTakenWhenTheBuildStarts()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Tanker());
            world.Production.Enqueue(factory, Tanker());

            world.Step();

            Assert.That(world.Hub.Population, Is.EqualTo(18), "only the first build has started");
            Assert.That(world.Production.StatusOf(factory), Is.EqualTo(ProductionStatus.Building));
        }

        [Test]
        public void Enqueue_RefusesAClassTheFactoryCannotBuild()
        {
            var (world, factory) = Setup();
            var miner = new ShipClassDef("miner", "Miner", ShipRole.Miner, SizeClass.Medium, 60f, 240f, cargo: 10, crew: 1);

            var added = world.Production.Enqueue(factory, miner);

            Assert.That(added, Is.False);
            Assert.That(world.Production.QueueOf(factory), Is.Empty);
        }

        [Test]
        public void NoCrew_Waits_ThenResumesWhenCiviliansArrive()
        {
            var (world, factory) = Setup(civilians: 1);
            world.Production.Enqueue(factory, Tanker());
            world.Step();
            var waiting = world.Production.StatusOf(factory);

            world.Hub.AddCivilians(1);
            world.Step();

            Assert.That(waiting, Is.EqualTo(ProductionStatus.NoCrew));
            Assert.That(world.Production.StatusOf(factory), Is.EqualTo(ProductionStatus.Building));
            Assert.That(world.Hub.Population, Is.Zero);
        }

        [Test]
        public void Cancel_RemovesAnEntry_AndStopsTheCurrentBuild()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Fighter(), 3);
            FleetTests.Run(world, 5f);

            world.Production.Cancel(factory, 2);
            world.Production.Cancel(factory, 0);
            FleetTests.Run(world, 8f); // a restarted build needs 10 s; a kept one would finish after 5

            Assert.That(world.Production.QueueOf(factory).Count, Is.EqualTo(1));
            Assert.That(world.Fleet.Count, Is.Zero, "the cancelled build never finished; the next one started over");
        }

        [Test]
        public void CancellingTheCurrentBuild_ReturnsItsCrew_ButAQueuedEntryTookNone()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Tanker(), 2);
            world.Step();
            var building = world.Hub.Population;

            world.Production.Cancel(factory, 1);
            world.Step();
            var afterQueued = world.Hub.Population;
            world.Production.Cancel(factory, 0);
            world.Step();

            Assert.That((building, afterQueued, world.Hub.Population), Is.EqualTo((18, 18, 20)));
        }

        [Test]
        public void CancellingAFinishedShipThatWaitsForABay_ReturnsItsCrew()
        {
            var (world, factory) = Setup(launchBay: false);
            world.Production.Enqueue(factory, Tanker());
            FleetTests.Run(world, 22f);
            Assume.That(world.Production.StatusOf(factory), Is.EqualTo(ProductionStatus.Blocked));

            world.Production.Cancel(factory, 0);
            world.Step();

            Assert.That(world.Hub.Population, Is.EqualTo(20));
        }

        [Test]
        public void ReadingProduction_AfterAFactoryIsRemoved_LeavesTheHubAlone_UntilTheNextStep()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Tanker());
            FleetTests.Run(world, 5f);
            world.Tree.Detach(factory);
            var before = (world.Hub.Population, world.Hub.Count);

            var isFactory = world.Production.IsFactory(factory); // a read syncs the removal
            var afterRead = (world.Hub.Population, world.Hub.Count);
            world.Step();

            Assert.That(isFactory, Is.False);
            Assert.That(afterRead, Is.EqualTo(before), "a read must not change sim state (or draw from the sim's RNG)");
            Assert.That(world.Hub.Population, Is.EqualTo(20), "the crew comes back in the step");
        }

        [Test]
        public void FactorySite_BuildsNothing_UntilComplete()
        {
            var (world, factory) = Setup(asSite: true);
            world.Step();

            Assert.That(world.Production.IsFactory(factory), Is.False);
            Assert.That(world.Production.Factories, Is.Empty);
        }

        [Test]
        public void FinishedShip_IsDocked_AndLaunchesThroughTheLaunchBay()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Fighter());
            SecondsUntil(world, () => world.Fleet.Count == 1);
            var docked = world.Fleet.IsVisible(0);

            var launched = SecondsUntil(world, () => world.Fleet.IsVisible(0), 10f);

            Assert.That(docked, Is.False);
            Assert.That(launched, Is.LessThan(10f));
        }

        [Test]
        public void WithoutALaunchBay_TheFinishedShipWaits_ThenJoinsWhenOneIsBuilt()
        {
            var (world, factory) = Setup(launchBay: false);
            world.Production.Enqueue(factory, Fighter());
            FleetTests.Run(world, 12f);
            var blocked = world.Production.StatusOf(factory);

            world.Tree.Attach(ShipTree.HullNode, Top, LaunchBay(), out _);
            world.Step();
            world.Step();

            Assert.That(blocked, Is.EqualTo(ProductionStatus.Blocked));
            Assert.That(world.Fleet.Count, Is.EqualTo(1));
        }

        [Test]
        public void CompletedFactorySite_IsListed_BeforeTheNextStep()
        {
            var (world, factory) = Setup(asSite: true);
            world.Step();

            world.Tree.AddWork(factory, 1000f);

            Assert.That(world.Production.IsFactory(factory), Is.True);
            Assert.That(world.Production.Factories, Is.EqualTo(new[] { factory }));
        }

        [Test]
        public void RemovedFactory_DropsItsQueue()
        {
            var (world, factory) = Setup();
            world.Production.Enqueue(factory, Fighter(), 2);
            world.Step();

            world.Tree.Detach(factory);
            FleetTests.Run(world, 30f);

            Assert.That(world.Production.IsFactory(factory), Is.False);
            Assert.That(world.Fleet.Count, Is.Zero);
            Assert.That(world.Hub.Population, Is.EqualTo(20), "the crew of the ship in the works became civilians again");
        }
    }
}
