using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Escape pods: part of a destroyed ship's crew escapes (seeded, per crew member). Player pods fly home
    /// and their crew rejoin the population; dry ones wait for a maintenance ship. Enemy pods flee and run dry. A
    /// destroyed civilian's pod is decoration: it always launches, never runs dry and changes nothing.</summary>
    public class PodTests
    {
        private static ShipClassDef Crewed(int crew, float hp = 100f) =>
            new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: crew, hp: hp);

        private static (ShipTree, Mothership.Sim.Hub) SetupWith(HubConfig config) => Setup(config, (Top, LaunchBay()));

        private static int Pod(World world) => Enumerable.Range(0, world.Pods.Count).Last(world.Pods.IsVisible);

        [Test]
        public void EachCrewMember_EscapesByChance_TheSameWayForTheSameSeed()
        {
            int[] Escaped()
            {
                var (_, world) = Setup();
                var crews = new int[20];
                for (var i = 0; i < crews.Length; i++)
                {
                    var enemy = world.Enemies.Spawn(Crewed(10), 1, new Vector3(3000f, 0f, 300f * i))[0];
                    var pods = world.Pods.Alive;
                    world.Enemies.Damage(enemy, 1e6f);
                    crews[i] = world.Pods.Alive > pods ? world.Pods.CrewOf(Pod(world)) : 0;
                }

                return crews;
            }

            var a = Escaped();
            Assert.That(Escaped(), Is.EqualTo(a));
            Assert.That(a, Has.All.InRange(0, 10));
            Assert.That(a.Sum(), Is.InRange(70, 130), "about half of 200");
        }

        [Test]
        public void AShipWithoutCrew_LaunchesNoPod()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(Crewed(0), 1, new Vector3(3000f, 0f, 0f))[0];
            world.Enemies.Damage(enemy, 1e6f);
            Assert.That(world.Pods.Alive, Is.Zero);
        }

        [Test]
        public void APlayerPod_FliesToABay_AndItsCrewRejoinThePopulation()
        {
            var (_, hub) = Setup(Config(start: 60), (Top, LaunchBay()));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 40f);
            var population = hub.Population;
            world.Fleet.Damage(ship, 1e6f);
            Assert.That(world.Pods.Alive, Is.EqualTo(1));
            var pod = Pod(world);
            Assert.That(world.Pods.SideOf(pod), Is.EqualTo(PodSide.Player));
            Assert.That(world.Pods.HpOf(pod), Is.EqualTo(20f));
            var crew = world.Pods.CrewOf(pod);

            Run(world, 60f);
            Assert.That(world.Pods.Alive, Is.Zero, "landed");
            Assert.That(hub.Population, Is.EqualTo(population + crew));
        }

        [Test]
        public void ADryPlayerPod_Strands_AndAMaintenanceShipBringsItHome()
        {
            var (_, hub) = Setup(Config(start: 60), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 5f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(4000f, 0f, 0f));
            Run(world, 45f);
            var population = hub.Population;
            world.Fleet.Damage(ship, 1e6f);
            var pod = Pod(world);
            var crew = world.Pods.CrewOf(pod);

            Run(world, 40f); // about 2 km of fuel at 60 m/s
            Assert.That(world.Pods.StateOf(pod), Is.EqualTo(PodState.Stranded));
            Assert.That(world.Pods.FuelOf(pod), Is.Zero);
            var at = world.Pods.Positions[pod];
            Assert.That(at.Length(), Is.GreaterThan(1500f), "it ran dry on the way");

            for (var i = 0; i < 30 * 300 && world.Pods.Alive > 0; i++)
            {
                world.Step();
            }

            Assert.That(world.Pods.Alive, Is.Zero, "rescued and landed");
            Assert.That(hub.Population, Is.EqualTo(population + crew));
        }

        [Test]
        public void AnEnemyPod_FliesAwayFromTheMothership_UntilItRunsDry()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(Crewed(40), 1, new Vector3(2000f, 0f, 0f))[0];
            world.Enemies.Damage(enemy, 1e6f);
            var pod = Pod(world);
            Assert.That(world.Pods.SideOf(pod), Is.EqualTo(PodSide.Enemy));
            Run(world, 10f);
            Assert.That(world.Pods.Positions[pod].X, Is.GreaterThan(2400f), "outward");
            Run(world, 40f);
            Assert.That(world.Pods.StateOf(pod), Is.EqualTo(PodState.Stranded));
            Assert.That(world.Pods.Positions[pod].X, Is.InRange(3800f, 4100f), "about 2 km out");
        }

        [Test]
        public void ACivilianPod_AlwaysLaunches_FliesHome_AndChangesNothing()
        {
            var (_, hub) = Setup(Config(start: 50, fuelSeconds: 10000f));
            var world = hub.World;
            Run(world, 5f);
            var population = hub.Population;
            var civilian = Enumerable.Range(0, hub.Count).First(hub.IsVisible);
            hub.Damage(civilian, 1e6f);
            var pod = Pod(world);
            Assert.That(world.Pods.SideOf(pod), Is.EqualTo(PodSide.Civilian));
            Assert.That(world.Pods.CrewOf(pod), Is.EqualTo(1));
            Run(world, 120f);
            Assert.That(world.Pods.IsVisible(pod), Is.False, "home");
            Assert.That(world.Pods.FuelOf(pod), Is.EqualTo(1f), "never burns fuel");
            Assert.That(hub.Population, Is.EqualTo(population));
        }

        [Test]
        public void APod_CanBeShot_AndItsCrewIsLost()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(Crewed(40), 1, new Vector3(3000f, 0f, 0f))[0];
            world.Enemies.Damage(enemy, 1e6f);
            var pod = Pod(world);
            Assert.That(world.Pods.Damage(pod, 15f), Is.False);
            Assert.That(world.Pods.Damage(pod, 15f), Is.True);
            Assert.That(world.Pods.IsVisible(pod), Is.False);
            Assert.That(world.Destroyed.Select(d => d.Kind), Contains.Item(BodyKind.Pod));
        }

        [Test]
        public void AShot_HitsAPod()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(Crewed(40), 1, new Vector3(3000f, 0f, 0f))[0];
            world.Enemies.Damage(enemy, 1e6f);
            world.Wrecks.Clear();
            var pod = Pod(world);
            var at = world.Pods.Positions[pod];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), at + new Vector3(0f, 0f, 100f), -Vector3.UnitZ, new WeaponDef(5f, 1f, 600f, 3000f));
            world.Step();
            Assert.That(world.Pods.HpOf(pod), Is.EqualTo(15f));
        }

        [Test]
        public void AShot_FliesThroughACivilianPod()
        {
            var (_, hub) = Setup(Config(start: 50, fuelSeconds: 10000f));
            var world = hub.World;
            Run(world, 5f);
            hub.Damage(Enumerable.Range(0, hub.Count).First(hub.IsVisible), 1e6f);
            var pod = Pod(world);
            var at = world.Pods.Positions[pod];
            var behind = world.Enemies.Spawn(Fighter(), 1, at - new Vector3(0f, 0f, 40f))[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), at + new Vector3(0f, 0f, 40f), -Vector3.UnitZ, new WeaponDef(5f, 1f, 600f, 3000f));
            world.Step();
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(95f), "the civilian pod is not in the way");
            Assert.That(world.Pods.IsVisible(pod), Is.True);
        }

        [Test]
        public void AtTheCap_APlayerPod_TakesTheRoomOfAStrandedEnemyPod()
        {
            var config = Config(start: 60);
            config.MaxPods = 2;
            var (_, hub) = SetupWith(config);
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 40f);
            for (var i = 0; i < 2; i++)
            {
                world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, new Vector3(3000f, 0f, 600f * i))[0], 1e6f);
            }

            Run(world, 40f);
            Assert.That(Enumerable.Range(0, 2).Select(world.Pods.StateOf), Has.All.EqualTo(PodState.Stranded));
            world.Fleet.Damage(ship, 1e6f);
            Assert.That(world.Pods.Alive, Is.EqualTo(2));
            Assert.That(world.Pods.SideOf(0), Is.EqualTo(PodSide.Player), "it took the lowest-numbered enemy pod's place");
            Assert.That(world.Pods.SideOf(1), Is.EqualTo(PodSide.Enemy));
        }

        [Test]
        public void ClearSide_RemovesOnlyThatSidesPods()
        {
            var (_, hub) = SetupWith(Config(start: 60));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Crewed(40));
            Run(world, 40f);
            world.Enemies.Damage(world.Enemies.Spawn(Crewed(40), 1, new Vector3(3000f, 0f, 0f))[0], 1e6f);
            world.Fleet.Damage(ship, 1e6f);
            Assert.That(world.Pods.Alive, Is.EqualTo(2));
            world.Pods.ClearSide(PodSide.Enemy);
            Assert.That(world.Pods.Alive, Is.EqualTo(1));
            Assert.That(world.Pods.SideOf(Pod(world)), Is.EqualTo(PodSide.Player));
        }

        [Test]
        public void DefaultPodSettings_AreUnchanged()
        {
            var config = new HubConfig();
            Assert.That(new[] { config.PodHp, config.PodSpeed, config.PodRange, config.EscapeChance }, Is.EqualTo(new[] { 20f, 60f, 2000f, 0.5f }));
        }
    }
}
