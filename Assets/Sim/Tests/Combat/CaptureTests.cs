using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Tankers collect dry pods: an own pod's crew rejoin the population, a dry enemy pod's crew become
    /// captured crew. A tanker goes on a Collect order or, when idle, for a dry pod within 2 km.</summary>
    public class CaptureTests
    {
        private static ShipClassDef Crewed(int crew) =>
            new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: crew);

        private static int Pod(World world) => Enumerable.Range(0, world.Pods.Count).Last(world.Pods.IsVisible);

        private static int Ready(World world, ShipClassDef def, Vector3 at)
        {
            var ship = world.Fleet.Spawn(def);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, at);
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "ready at its spot");
            return ship;
        }

        /// <summary>An enemy destroyed at the point; its pod flies out about 2 km and strands.</summary>
        private static int DryEnemyPod(World world, Vector3 at)
        {
            world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, at)[0], 1e6f);
            Assert.That(world.Pods.Alive, Is.GreaterThan(0));
            var pod = Pod(world);
            Run(world, 40f);
            Assert.That(world.Pods.StateOf(pod), Is.EqualTo(PodState.Stranded));
            return pod;
        }

        private static void RunUntilGone(World world, int pod)
        {
            for (var i = 0; i < 30 * 300 && world.Pods.IsVisible(pod); i++)
            {
                world.Step();
            }
        }

        [Test]
        public void AnOrderedTanker_CollectsADryEnemyPod_AndItsCrewAreCaptured()
        {
            var (_, hub) = Setup(Config(start: 0), (Top, LaunchBay()));
            var world = hub.World;
            var tanker = Ready(world, Tanker(), new Vector3(-1500f, 0f, 0f));
            var pod = DryEnemyPod(world, new Vector3(2000f, 0f, 0f));
            var crew = world.Pods.CrewOf(pod);
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None), "too far to go alone");

            world.Fleet.Collect(new[] { tanker }, pod);
            world.Step();
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.Collect));
            Assert.That(world.Fleet.PodTargetOf(tanker), Is.EqualTo(pod));
            Assert.That(world.Pods.CollectorOf(pod), Is.EqualTo(tanker));
            RunUntilGone(world, pod);

            Assert.That(world.Pods.IsVisible(pod), Is.False, "collected");
            Assert.That(world.Pods.CapturedCrew, Is.EqualTo(crew));
            Assert.That(hub.Population, Is.Zero, "captured crew are not population");
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None));
            Assert.That(world.Fleet.PodTargetOf(tanker), Is.EqualTo(-1));
        }

        [Test]
        public void AnIdleTanker_CollectsADryEnemyPodWithin2Km_ButNotFurther()
        {
            var (_, hub) = Setup(Config(start: 0), (Top, LaunchBay()));
            var world = hub.World;
            var tanker = Ready(world, Tanker(), new Vector3(2500f, 0f, 0f));
            var far = DryEnemyPod(world, new Vector3(-2000f, 0f, 0f)); // strands near x = -4000
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None), "too far");

            var near = DryEnemyPod(world, new Vector3(2000f, 0f, 0f)); // strands near x = 4000
            var crew = world.Pods.CrewOf(near);
            RunUntilGone(world, near);
            Assert.That(world.Pods.IsVisible(near), Is.False);
            Assert.That(world.Pods.CapturedCrew, Is.EqualTo(crew));
            Assert.That(world.Pods.IsVisible(far), Is.True);
        }

        [Test]
        public void AnIdleTanker_CollectsADryOwnPod_AndItsCrewRejoinThePopulation()
        {
            var (_, hub) = Setup(Config(start: 60), (Top, LaunchBay()));
            var world = hub.World;
            var tanker = Ready(world, Tanker(), new Vector3(2500f, 0f, 1000f));
            var ship = world.Fleet.Spawn(Crewed(40));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(4000f, 0f, 0f));
            Run(world, 60f);
            var population = hub.Population;
            world.Fleet.Damage(ship, 1e6f);
            var pod = Pod(world);
            var crew = world.Pods.CrewOf(pod);
            var stranded = false;
            for (var i = 0; i < 30 * 300 && world.Pods.IsVisible(pod); i++)
            {
                world.Step();
                stranded |= world.Pods.StateOf(pod) == PodState.Stranded;
            }

            Assert.That(stranded, Is.True, "it ran dry before the tanker came");
            Assert.That(world.Pods.IsVisible(pod), Is.False);
            Assert.That(hub.Population, Is.EqualTo(population + crew));
            Assert.That(world.Pods.CapturedCrew, Is.Zero);
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None));
        }

        [Test]
        public void ATanker_GivesUp_WhenItsPodIsShotDown_EvenIfANewPodTakesTheNumber()
        {
            var (_, hub) = Setup(Config(start: 0), (Top, LaunchBay()));
            var world = hub.World;
            var tanker = Ready(world, Tanker(), new Vector3(-1500f, 0f, 0f));
            var pod = DryEnemyPod(world, new Vector3(2000f, 0f, 0f));
            world.Fleet.Collect(new[] { tanker }, pod);
            Run(world, 5f);
            Assert.That(world.Pods.Damage(pod, 1e6f), Is.True);
            world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, new Vector3(0f, 0f, 3000f))[0], 1e6f);
            Assert.That(Pod(world), Is.EqualTo(pod), "the new pod took the number");
            world.Step();
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None));
            Assert.That(world.Pods.CollectorOf(pod), Is.EqualTo(-1));
            Assert.That(world.Pods.CapturedCrew, Is.Zero);
        }

        [Test]
        public void Collect_IsIgnored_ByNonTankers_AndForAPodStillFlying()
        {
            var (_, hub) = Setup(Config(start: 0), (Top, LaunchBay()));
            var world = hub.World;
            var tanker = Ready(world, Tanker(), new Vector3(-1500f, 0f, 0f));
            var fighter = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(-1500f, 0f, 300f));
            world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, new Vector3(2000f, 0f, 0f))[0], 1e6f);
            var flying = Pod(world);
            world.Fleet.Collect(new[] { tanker, fighter }, flying);
            world.Step();
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None), "not dry yet");

            Run(world, 40f);
            world.Fleet.Collect(new[] { tanker, fighter }, flying);
            world.Step();
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.Collect));
            Assert.That(world.Fleet.MissionOf(fighter), Is.EqualTo(ShipMission.None));
            Assert.That(world.Fleet.StateOf(fighter), Is.EqualTo(PlayerShipState.Idle));
        }

        [Test]
        public void AMaintenanceShip_TurnsBack_WhenThePodItFliesTo_IsShotDown()
        {
            var (_, hub) = Setup(Config(start: 60), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 5f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(4000f, 0f, 0f));
            Run(world, 45f);
            world.Fleet.Damage(ship, 1e6f);
            var pod = Pod(world);
            var outbound = -1;
            for (var i = 0; i < 30 * 200 && outbound < 0; i++)
            {
                world.Step();
                if (world.Pods.RescuerOf(pod) >= 0)
                {
                    outbound = Enumerable.Range(0, hub.MaintenanceCount)
                        .Where(m => hub.MaintenanceStateOf(m) == Mothership.Sim.Hub.MaintenanceState.Outbound).DefaultIfEmpty(-1).First();
                }
            }

            Assert.That(outbound, Is.GreaterThanOrEqualTo(0), "a maintenance ship set out for the pod");
            world.Pods.Damage(pod, 1e6f);
            Assert.That(hub.MaintenanceStateOf(outbound), Is.EqualTo(Mothership.Sim.Hub.MaintenanceState.Returning));
        }

        [Test]
        public void AtTheCap_APodWithNoRoomToMake_DoesNotLaunch()
        {
            var config = Config(start: 60);
            config.MaxPods = 1;
            var (_, hub) = Setup(config, (Top, LaunchBay()));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 40f);
            world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, new Vector3(3000f, 0f, 0f))[0], 1e6f);
            Assert.That(world.Pods.StateOf(0), Is.EqualTo(PodState.Flying), "an enemy pod not yet dry cannot be dropped");
            world.Fleet.Damage(ship, 1e6f);
            Assert.That(world.Pods.Alive, Is.EqualTo(1));
            Assert.That(world.Pods.SideOf(0), Is.EqualTo(PodSide.Enemy));
        }
    }
}
