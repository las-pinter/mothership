using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Projectiles: they fly at their speed, expire at their range, and hit the first body in their path, of
    /// either side, never their own shooter.</summary>
    public class ShotTests
    {
        private static readonly WeaponDef Gun = new WeaponDef(damage: 10f, shotsPerSecond: 2f, range: 600f, shotSpeed: 800f);
        private static readonly Vector3 Far = new Vector3(3000f, 0f, 3000f);

        private static BodyRef Enemy(int index) => new BodyRef(BodyKind.Enemy, index);

        [Test]
        public void AWeapon_HasTheStudyNumbers_AndRefusesNonsense()
        {
            Assert.That((Gun.Damage, Gun.ShotsPerSecond, Gun.Range, Gun.ShotSpeed), Is.EqualTo((10f, 2f, 600f, 800f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDef(0f, 1f, 100f, 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDef(1f, 0f, 100f, 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDef(1f, 1f, 0f, 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDef(1f, 1f, 100f, 0f));
        }

        [Test]
        public void AShot_FliesAtItsSpeed_AndExpiresAtItsRange()
        {
            var (_, world) = Setup();
            world.Shots.Fire(Enemy(0), Far, Vector3.UnitX, Gun);
            Assert.That(world.Shots.Count, Is.EqualTo(1));
            Run(world, 0.5f);
            Assert.That(world.Shots.Positions[0].X, Is.EqualTo(Far.X + 400f).Within(0.5f));
            Run(world, 0.3f);
            Assert.That(world.Shots.Count, Is.Zero, "gone after 600 m (0.75 s)");
        }

        [Test]
        public void AShot_HitsTheFirstShipInItsPath_Only()
        {
            var (_, world) = Setup();
            var near = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(200f, 0f, 0f))[0];
            var far = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(400f, 0f, 0f))[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), Far, Vector3.UnitX, Gun);
            Run(world, 1f);
            Assert.That(world.Enemies.HpOf(near), Is.EqualTo(90f));
            Assert.That(world.Enemies.HpOf(far), Is.EqualTo(100f));
            Assert.That(world.Shots.Count, Is.Zero, "a hit ends the shot");
        }

        [Test]
        public void FriendlyFire_HitsAnOwnShipInTheLine()
        {
            var (_, world) = Setup();
            var shooter = world.Enemies.Spawn(Fighter(), 1, Far)[0];
            var friend = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(150f, 0f, 0f))[0];
            world.Shots.Fire(Enemy(shooter), world.Enemies.Positions[shooter], Vector3.UnitX, Gun);
            Run(world, 1f);
            Assert.That(world.Enemies.HpOf(friend), Is.EqualTo(90f));
            Assert.That(world.Enemies.HpOf(shooter), Is.EqualTo(100f), "never its own shooter");
        }

        [Test]
        public void AShot_HitsAPlayerShipOutside()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Run(world, 40f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            var target = world.Fleet.Positions[ship];
            world.Shots.Fire(Enemy(0), target + new Vector3(0f, 0f, 300f), -Vector3.UnitZ, Gun);
            Run(world, 1f);
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(90f));
        }

        [Test]
        public void AShot_DamagesACivilianOnce_AndFliesOnToTheShipBehindIt()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 50));
            var world = hub.World;
            Run(world, 5f);
            var ship = Enumerable.Range(0, hub.Count).First(s => hub.IsVisible(s) && hub.StateOf(s) == CivilianState.Flying);
            var at = hub.Positions[ship];
            var hp = hub.HpOf(ship);
            var outward = Vector3.Normalize(new Vector3(at.X, 0f, at.Z)); // civilians fly near the hull: shoot away from it
            var behind = world.Enemies.Spawn(Fleet.FleetTests.Fighter(), 1, at + outward * 150f)[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), at - outward * 30f, outward, new WeaponDef(5f, 1f, 600f, 2000f));
            for (var i = 0; i < 4; i++)
            {
                world.Step();
            }

            Assert.That(hub.HpOf(ship), Is.EqualTo(hp - 5f), "hit once on the way through");
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(95f), "the shot was not stopped");
            Assert.That(world.Shots.Count, Is.Zero);
        }

        [Test]
        public void ASlowShot_DamagesEachOfTwoOverlappingCiviliansOnce()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 100, fuelSeconds: 1f),
                (Hub.HubTestKit.Starboard, Hub.HubTestKit.Dock(12)), (Hub.HubTestKit.Top, Hub.HubTestKit.LaunchBay()));
            var world = hub.World;
            for (var i = 0; i < 30 * 120 && hub.CountState(CivilianState.Stranded) < 2; i++)
            {
                world.Step();
            }

            var pair = Enumerable.Range(0, hub.Count).Where(s => hub.StateOf(s) == CivilianState.Stranded).Take(2).ToArray();
            Assert.That(pair.Length, Is.EqualTo(2));
            hub.Positions[pair[0]] = new Vector3(0f, 0f, 2000f);
            hub.Positions[pair[1]] = new Vector3(0f, 0f, 2003f); // overlapping spheres on the shot's path
            var hp = pair.Select(hub.HpOf).ToArray();
            world.Shots.Fire(Enemy(0), new Vector3(0f, 0f, 2100f), -Vector3.UnitZ, new WeaponDef(1f, 1f, 300f, 30f)); // 1 m a step
            Run(world, 6f);
            Assert.That(pair.Select(hub.HpOf), Is.EqualTo(hp.Select(h => h - 1f)), "each hit once");
        }

        [Test]
        public void Civilians_AreHalfTheLengthOfFleetShips()
        {
            Assert.That(new[] { SizeClass.Small, SizeClass.Medium, SizeClass.Large }.Select(Sim.Hub.CivilianLength),
                Is.EqualTo(new[] { 6f, 10f, 16f }));
        }

        [Test]
        public void AShot_PassingACivilianOutsideItsHalfSize_Misses_AndOneInside_Hits()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 100, fuelSeconds: 1f),
                (Hub.HubTestKit.Starboard, Hub.HubTestKit.Dock(12)), (Hub.HubTestKit.Top, Hub.HubTestKit.LaunchBay()));
            var world = hub.World;
            for (var i = 0; i < 30 * 120 && hub.CountState(CivilianState.Stranded) < 1; i++)
            {
                world.Step();
            }

            var ship = Enumerable.Range(0, hub.Count).First(s => hub.StateOf(s) == CivilianState.Stranded);
            var at = new Vector3(0f, 0f, 2000f);
            hub.Positions[ship] = at;
            var size = hub.SizeOf(ship);
            var halfSize = 0.5f * Sim.Hub.CivilianLength(size);
            var wide = 0.5f * (halfSize + 0.5f * Formation.ShipLength(size)); // inside a fleet ship's radius, outside the civilian's
            var hp = hub.HpOf(ship);
            var weapon = new WeaponDef(1f, 1f, 300f, 600f);
            world.Shots.Fire(Enemy(0), at + new Vector3(wide, 0f, 100f), -Vector3.UnitZ, weapon);
            Run(world, 1f);
            Assert.That(hub.HpOf(ship), Is.EqualTo(hp), "a miss beside the smaller hull");
            world.Shots.Fire(Enemy(0), at + new Vector3(0.8f * halfSize, 0f, 100f), -Vector3.UnitZ, weapon);
            Run(world, 1f);
            Assert.That(hub.HpOf(ship), Is.EqualTo(hp - 1f), "a hit inside it");
        }

        [Test]
        public void AShot_HitsTheMothershipHull()
        {
            var (_, world) = Setup();
            world.Shots.Fire(Enemy(0), new Vector3(0f, 0f, 1200f), -Vector3.UnitZ, new WeaponDef(120f, 0.25f, 1500f, 400f));
            Run(world, 4f);
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp - 120f));
            Assert.That(world.Shots.Count, Is.Zero);
        }

        [Test]
        public void AShotFromTheMothership_LeavesItsHullUnharmed()
        {
            var (_, world) = Setup();
            var hull = world.MothershipHp;
            world.Shots.Fire(new BodyRef(BodyKind.Mothership, 0), Vector3.Zero, Vector3.UnitZ, Gun);
            Run(world, 1f);
            Assert.That(world.MothershipHp, Is.EqualTo(hull), "it starts inside the hull and flies out");
        }

        [Test]
        public void TheHull_ShieldsAShipBehindIt()
        {
            var (_, world) = Setup();
            var behind = world.Enemies.Spawn(Fighter(), 1, new Vector3(0f, 0f, -400f))[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), new Vector3(0f, 0f, 400f), -Vector3.UnitZ, Gun);
            Run(world, 1.5f);
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp - 10f));
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(100f));
        }

        [Test]
        public void AShipInFrontOfTheHull_TakesTheShot()
        {
            var (_, world) = Setup();
            var front = world.Enemies.Spawn(Fighter(), 1, new Vector3(0f, 0f, 300f))[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), new Vector3(0f, 0f, 500f), -Vector3.UnitZ, Gun);
            Run(world, 1f);
            Assert.That(world.Enemies.HpOf(front), Is.EqualTo(90f));
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp));
        }

        [Test]
        public void AShot_CanHitAShipThatTookItsShootersNumber_OnceClear()
        {
            var (_, world) = Setup();
            var shooter = world.Enemies.Spawn(Fighter(), 1, Far)[0];
            world.Shots.Fire(Enemy(shooter), Far, Vector3.UnitX, Gun);
            world.Step(); // flown 27 m
            world.Step(); // 53 m: clear of the shooter
            world.Enemies.Damage(shooter, 1000f);
            var heir = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(200f, 0f, 0f))[0];
            Assert.That(heir, Is.EqualTo(shooter));
            Run(world, 0.5f);
            Assert.That(world.Enemies.HpOf(heir), Is.EqualTo(90f));
        }

        [Test]
        public void AVeryFastShot_StillHitsAShipItPasses()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(300f, 0f, 0f))[0];
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), Far, Vector3.UnitX, new WeaponDef(10f, 1f, 5000f, 60000f));
            world.Step(); // 2 km in one step
            Assert.That(world.Enemies.HpOf(ship), Is.EqualTo(90f));
        }

        [Test]
        public void AShot_NeedsAFiniteStartAndDirection()
        {
            var (_, world) = Setup();
            Assert.Throws<ArgumentException>(() => world.Shots.Fire(BodyRef.None, new Vector3(float.NaN, 0f, 0f), Vector3.UnitX, Gun));
            Assert.Throws<ArgumentException>(() => world.Shots.Fire(BodyRef.None, Far, Vector3.Zero, Gun));
        }

        [Test]
        public void AShotAtAMovingShip_CanMiss()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, Far)[0];
            world.Enemies.Move(new[] { ship }, Far + new Vector3(0f, 0f, 2000f));
            world.Step();
            var from = world.Enemies.Positions[ship] + new Vector3(500f, 0f, 0f);
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), from, Vector3.Normalize(world.Enemies.Positions[ship] - from), Gun);
            Run(world, 1f);
            Assert.That(world.Enemies.HpOf(ship), Is.EqualTo(100f), "aimed where it was; it flew on");
        }

        [Test]
        public void ADestroyedShip_IsNoLongerHit()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, Far + new Vector3(200f, 0f, 0f))[0];
            world.Enemies.Damage(ship, 1000f);
            world.Wrecks.Clear(); // the ship, not its wreck (wrecks stop shots: WreckTests)
            world.Shots.Fire(new BodyRef(BodyKind.Player, 0), Far, Vector3.UnitX, Gun);
            Run(world, 0.5f);
            Assert.That(world.Shots.Count, Is.EqualTo(1), "it flies through");
        }

        [Test]
        public void TheSameShots_GiveTheSameDamage()
        {
            float[] Play()
            {
                var (_, world) = Setup();
                var ships = world.Enemies.Spawn(Fighter(), 10, Far);
                for (var i = 0; i < 40; i++)
                {
                    var angle = i * 0.4f;
                    var from = Far + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * 400f;
                    world.Shots.Fire(new BodyRef(BodyKind.Player, 0), from, Vector3.Normalize(Far - from), Gun);
                }

                Run(world, 2f);
                return ships.Select(world.Enemies.HpOf).ToArray();
            }

            var a = Play();
            Assert.That(a.Sum(), Is.LessThan(1000f), "some hits");
            Assert.That(Play(), Is.EqualTo(a));
        }
    }
}
