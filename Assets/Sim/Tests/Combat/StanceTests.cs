using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Stances, the Attack order and the enemies' simple AI: who engages whom, how far a ship chases, what it
    /// does after a kill, and that fighters turn toward their target.</summary>
    public class StanceTests
    {
        private static readonly WeaponDef FighterGun = new WeaponDef(10f, 2f, 600f, 800f);

        private static ShipClassDef ArmedFighter(float fuelSeconds = 1000f) => new ShipClassDef("fighter", "Fighter", ShipRole.Fighter,
            SizeClass.Small, 120f, fuelSeconds, hardpoints: new[] { Hardpoint.Gun(new Vector3(6f, 0f, 0f), FighterGun) });

        /// <summary>An unarmed enemy that never acts: a target dummy.</summary>
        private static ShipClassDef Dummy(float hp = 100f) =>
            new ShipClassDef("dummy", "Dummy", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, hp: hp);

        /// <summary>An armed fighter holding its parade slot.</summary>
        private static (World World, int Ship, Vector3 Slot) InParade(Stance stance = Stance.Defensive)
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(ArmedFighter());
            world.Fleet.SetStance(new[] { ship }, stance);
            Run(world, 40f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            Assert.That(world.Fleet.TryGetParadeSlot(ship, out var slot), Is.True);
            return (world, ship, slot);
        }

        [Test]
        public void ANewShip_IsDefensive_AndTakesAStanceAtTheNextStep()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(ArmedFighter());
            Assert.That(world.Fleet.StanceOf(ship), Is.EqualTo(Stance.Defensive));
            world.Fleet.SetStance(new[] { ship }, Stance.Aggressive);
            Assert.That(world.Fleet.StanceOf(ship), Is.EqualTo(Stance.Defensive), "orders apply at the next step");
            world.Step();
            Assert.That(world.Fleet.StanceOf(ship), Is.EqualTo(Stance.Aggressive));
        }

        [Test]
        public void APassiveShip_NeitherEngagesNorFires()
        {
            var (world, ship, slot) = InParade(Stance.Passive);
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(300f, 0f, 0f))[0];
            Run(world, 4f);
            Assert.That(world.Enemies.HpOf(enemy), Is.EqualTo(100f));
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            Assert.That(world.Shots.Count, Is.Zero);
        }

        [Test]
        public void AnAttackOrder_WorksForAPassiveShip_AndItReturnsToItsSlot()
        {
            var (world, ship, slot) = InParade(Stance.Passive);
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(1500f, 0f, 400f))[0];
            world.Fleet.Attack(new[] { ship }, enemy);
            world.Step();
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Engaging));
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(enemy));
            Assert.That(world.Fleet.InParade(ship), Is.True, "it keeps its parade place while it fights");

            Run(world, 40f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Destroyed));
            Run(world, 30f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True, "back in the parade");
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(slot));
        }

        [Test]
        public void ADefensiveFighter_TurnsOnAnEnemyInRange_KillsIt_AndReturnsToItsSlot()
        {
            var (world, ship, slot) = InParade();
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(250f, 0f, 400f))[0]; // in range, far off the nose
            Run(world, 1f);
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(enemy));
            var to = world.Enemies.Positions[enemy] - world.Fleet.Positions[ship];
            to.Y = 0f;
            Assert.That(Vector3.Dot(world.Fleet.HeadingOf(ship), Vector3.Normalize(to)), Is.GreaterThan(0.99f), "it faces its target");

            Run(world, 15f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Destroyed));
            Run(world, 20f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(slot));
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(-1));
        }

        [Test]
        public void ADefensiveShip_IgnoresEnemiesOutOfRange_AndChasesNoFurtherThanItsLeash()
        {
            var (world, ship, slot) = InParade();
            world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(1200f, 0f, 0f));
            Run(world, 2f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True, "out of weapon range");
            world.Enemies.Clear();

            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(550f, 0f, 0f))[0];
            Run(world, 1f);
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(enemy));
            world.Enemies.Move(new[] { enemy }, slot + new Vector3(4000f, 0f, 0f));
            var furthest = 0f;
            for (var i = 0; i < 30 * 30; i++)
            {
                world.Step();
                furthest = System.Math.Max(furthest, Vector3.Distance(world.Fleet.Positions[ship], slot));
            }

            // A fighter on attack runs turns back at the leash; its turn carries it about two turning radii further.
            var config = new HubConfig();
            var turningRadius = ArmedFighter().Speed / (config.AttackTurnDegrees * System.MathF.PI / 180f);
            Assert.That(furthest, Is.LessThanOrEqualTo(config.DefensiveChase + 2f * turningRadius + 5f));
            Assert.That(world.Fleet.HoldsParade(ship), Is.True, "it gave up and went home");
        }

        [Test]
        public void AnAggressiveShip_ChasesWhatItSees_AndThenTheNextOne()
        {
            var (world, ship, slot) = InParade(Stance.Aggressive);
            var first = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(1500f, 0f, 300f))[0];
            var second = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(1900f, 0f, -900f))[0];
            var unseen = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(5000f, 0f, 0f))[0];
            Run(world, 1f);
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(first), "the nearest it sees");

            Run(world, 60f);
            Assert.That(world.Enemies.StateOf(first), Is.EqualTo(EnemyState.Destroyed));
            Assert.That(world.Enemies.StateOf(second), Is.EqualTo(EnemyState.Destroyed), "the next one after the kill");
            Assert.That(world.Enemies.HpOf(unseen), Is.EqualTo(100f), "beyond 2 km of where it fought");
        }

        [Test]
        public void APatrol_FightsOnTheWay_AndThenGoesOnPatrolling()
        {
            var (world, ship, slot) = InParade();
            world.Fleet.Patrol(new[] { ship }, new[] { slot + new Vector3(1500f, 0f, 0f) });
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(800f, 0f, 400f))[0];
            Run(world, 25f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Destroyed));
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.Patrol));
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(-1));
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Moving), "patrolling again");
        }

        [Test]
        public void AnAttackOrder_TurnsBackADockingShip()
        {
            var (world, ship, slot) = InParade(Stance.Passive);
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            world.Step();
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Inbound));
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(1000f, 0f, 0f))[0];
            world.Fleet.Attack(new[] { ship }, enemy);
            world.Step();
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Engaging));
            Assert.That(world.Bays.BayOf(world.Fleet.RegistryId(ship)), Is.LessThan(0), "its landing is given up");
            Run(world, 30f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Destroyed));
            Assert.That(world.Fleet.IsVisible(ship), Is.True, "it did not land");
        }

        [Test]
        public void AMoveOrder_TakesAnEnemyOffItsTarget_UntilItArrives()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(ArmedFighter(), 1, new Vector3(0f, 0f, -1500f))[0];
            world.Step();
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Engaging));
            world.Enemies.Move(new[] { enemy }, new Vector3(0f, 0f, -3000f));
            Assert.That(world.Enemies.TargetOf(enemy), Is.EqualTo(BodyRef.None));
            Run(world, 5f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Moving));
            Run(world, 15f);
            Assert.That(world.Enemies.TargetOf(enemy).Kind, Is.EqualTo(BodyKind.Mothership), "it picks again once there");
        }

        [Test]
        public void UnarmedShips_NeverEngage()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Dummy());
            world.Fleet.SetStance(new[] { ship }, Stance.Aggressive);
            Run(world, 40f);
            world.Fleet.TryGetParadeSlot(ship, out var slot);
            var enemy = world.Enemies.Spawn(Dummy(), 1, slot + new Vector3(300f, 0f, 0f))[0];
            world.Fleet.Attack(new[] { ship }, enemy);
            Run(world, 3f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(-1));
        }

        [Test]
        public void AShipOnAPlainMove_DoesNotStopToFight_AndAnyOrderEndsAnEngagement()
        {
            var (world, ship, slot) = InParade(Stance.Aggressive);
            world.Enemies.Spawn(Dummy(hp: 1e6f), 1, slot + new Vector3(1000f, 0f, 600f));
            var goal = slot + new Vector3(2000f, 0f, 0f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            Run(world, 3f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Moving));
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(-1));

            Run(world, 20f); // arrived and holding: now it engages
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Engaging));
            world.Fleet.Order(OrderKind.Parade, new[] { ship });
            world.Step();
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Moving));
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(-1));
        }

        [Test]
        public void AnEnemy_GoesForTheNearestTarget_TheMothershipIncluded()
        {
            var (_, world) = Setup();
            var enemy = world.Enemies.Spawn(ArmedFighter(), 1, new Vector3(0f, 0f, -1500f))[0];
            world.Step();
            Assert.That(world.Enemies.TargetOf(enemy).Kind, Is.EqualTo(BodyKind.Mothership), "nothing else is out");

            var ship = world.Fleet.Spawn(Dummy());
            var spot = new Vector3(400f, 0f, -1700f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, spot);
            world.Enemies.Clear();
            Run(world, 40f);
            world.Enemies.Clear();

            enemy = world.Enemies.Spawn(ArmedFighter(), 1, new Vector3(0f, 0f, -1800f))[0];
            world.Step();
            Assert.That(world.Enemies.TargetOf(enemy), Is.EqualTo(new BodyRef(BodyKind.Player, ship)));
        }

        [Test]
        public void AnEnemy_IgnoresCivilians_EvenNearer()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 100, fuelSeconds: 1f),
                (Hub.HubTestKit.Starboard, Hub.HubTestKit.Dock(12)), (Hub.HubTestKit.Top, Hub.HubTestKit.LaunchBay()));
            var world = hub.World;
            for (var i = 0; i < 30 * 120 && hub.CountState(CivilianState.Stranded) < 1; i++)
            {
                world.Step();
            }

            // A stranded civilian stays where it is put: far out, so the hull is much further from the enemy.
            var ship = Enumerable.Range(0, hub.Count).First(s => hub.StateOf(s) == CivilianState.Stranded);
            var at = new Vector3(0f, 0f, 2000f);
            hub.Positions[ship] = at;
            var enemy = world.Enemies.Spawn(ArmedFighter(), 1, at + Vector3.UnitZ * 100f)[0];
            world.Step();
            Assert.That(world.Enemies.TargetOf(enemy).Kind, Is.EqualTo(BodyKind.Mothership));
        }

        [Test]
        public void AnArmedEnemy_ClosesIn_FacesItsTarget_AndFires()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Dummy(hp: 1e6f)); // lives on, so the enemy stays on it
            var spot = new Vector3(0f, 0f, -1500f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, spot);
            Run(world, 40f);
            var enemy = world.Enemies.Spawn(ArmedFighter(), 1, spot + new Vector3(-1500f, 0f, -600f))[0];
            Run(world, 20f);
            Assert.That(world.Fleet.HpOf(ship), Is.LessThan(1e6f));
            Assert.That(Vector3.Distance(world.Enemies.Positions[enemy], spot), Is.LessThanOrEqualTo(FighterGun.Range));
        }

        [Test]
        public void AStrandedEnemy_StaysPut_ButStillFires()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Dummy());
            var spot = new Vector3(0f, 0f, -1500f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, spot);
            Run(world, 40f);
            var enemy = world.Enemies.Spawn(ArmedFighter(fuelSeconds: 1f), 1, spot + new Vector3(-700f, 0f, 0f))[0];
            Run(world, 2f);
            Assert.That(world.Enemies.StateOf(enemy), Is.EqualTo(EnemyState.Stranded));
            var at = world.Enemies.Positions[enemy];
            Assert.That(Vector3.Distance(at, spot), Is.LessThan(FighterGun.Range), "it got into range before it ran dry");
            Run(world, 3f);
            Assert.That(world.Enemies.Positions[enemy], Is.EqualTo(at));
            Assert.That(world.Enemies.TargetOf(enemy), Is.EqualTo(new BodyRef(BodyKind.Player, ship)));
            Assert.That(world.Fleet.HpOf(ship), Is.LessThan(Dummy().Hp));
        }

        [Test]
        public void TheSameDogfight_GivesTheSameResult()
        {
            float[] Play()
            {
                var (_, world) = Setup();
                var ships = Enumerable.Range(0, 6).Select(_ => world.Fleet.Spawn(ArmedFighter())).ToArray();
                Run(world, 40f);
                world.Fleet.SetStance(ships, Stance.Aggressive);
                var enemies = world.Enemies.Spawn(ArmedFighter(), 6, new Vector3(2500f, 0f, 0f));
                Run(world, 30f);
                return ships.Select(world.Fleet.HpOf).Concat(enemies.Select(world.Enemies.HpOf)).Append(world.MothershipHp).ToArray();
            }

            var a = Play();
            Assert.That(a.Distinct().Count(), Is.GreaterThan(1), "something was hit");
            Assert.That(Play(), Is.EqualTo(a));
        }

        [Test]
        public void AFightingFighter_FliesAttackRuns_AndNeverStops()
        {
            var (world, ship, slot) = InParade(Stance.Aggressive);
            var enemy = world.Enemies.Spawn(Dummy(hp: 1e6f), 1, slot + new Vector3(400f, 0f, 0f))[0];
            Run(world, 2f);
            Assert.That(world.Fleet.EngagedOf(ship), Is.EqualTo(enemy));
            var slowest = float.MaxValue;
            var closest = float.MaxValue;
            var farthest = 0f;
            for (var step = 0; step < 30 * 30; step++)
            {
                var before = world.Fleet.Positions[ship];
                world.Step();
                slowest = System.Math.Min(slowest, Vector3.Distance(before, world.Fleet.Positions[ship]) * 30f);
                var d = Vector3.Distance(world.Fleet.Positions[ship], world.Enemies.Positions[enemy]);
                closest = System.Math.Min(closest, d);
                farthest = System.Math.Max(farthest, d);
            }

            Assert.That(slowest, Is.GreaterThan(0.9f * ArmedFighter().Speed), "m/s in the slowest step");
            Assert.That(closest, Is.LessThan(150f), "it flies in");
            Assert.That(farthest, Is.GreaterThan(400f), "and out again");
            Assert.That(world.Enemies.HpOf(enemy), Is.LessThan(1e6f - 100f), "it hits on its runs");
        }

        [Test]
        public void AnEnemyFighter_MakesRunsAtTheMothership_WithoutFlyingIntoIt()
        {
            var (_, world) = Setup();
            world.Enemies.Spawn(ArmedFighter(), 1, new Vector3(1500f, 0f, 200f));
            var closest = float.MaxValue;
            for (var step = 0; step < 60 * 30; step++)
            {
                world.Step();
                var at = world.Enemies.Positions[0];
                Assert.That(Footprint.Contains(world.Footprint, new Vector2(at.X, at.Z)), Is.False, $"inside the outline at step {step}");
                closest = System.Math.Min(closest, new Vector2(at.X, at.Z).Length());
            }

            var outlineRadius = world.Footprint.Max(p => p.Length());
            Assert.That(closest, Is.LessThan(outlineRadius + 300f), "it comes close");
            Assert.That(world.MothershipHp, Is.LessThan(new HubConfig().MothershipHp), "and hits the hull");
        }
    }
}
