using System;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Hardpoints: the fighter's forward gun, turrets on the mothership and on ships; arcs, range, fire
    /// rate, and turrets holding fire when the hull or a friendly is in the line.</summary>
    public class GunneryTests
    {
        private static readonly WeaponDef FighterGun = new WeaponDef(10f, 2f, 600f, 800f);
        private static readonly WeaponDef LightTurret = new WeaponDef(15f, 1.5f, 900f, 700f);
        private static readonly WeaponDef HeavyCannon = new WeaponDef(120f, 0.25f, 1500f, 400f);

        /// <summary>A gun at the nose, facing the bow (+X in ship space).</summary>
        private static ShipClassDef ArmedFighter(float fuelSeconds = 120f) => new ShipClassDef("fighter", "Fighter", ShipRole.Fighter, SizeClass.Small, 120f, fuelSeconds,
            hardpoints: new[] { Hardpoint.Gun(new Vector3(6f, 0f, 0f), FighterGun) });

        /// <summary>An armed fighter that ran dry on its way out: it cannot turn toward a target, so only its gun's arc
        /// decides. Returns where it is and its heading.</summary>
        private static (int Ship, Vector3 At, Vector3 Heading, Vector3 Side) StrandedFighter(World world)
        {
            var ship = world.Fleet.Spawn(ArmedFighter(fuelSeconds: 3f));
            Run(world, 8f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Stranded));
            var heading = world.Fleet.HeadingOf(ship);
            return (ship, world.Fleet.Positions[ship], heading, Vector3.Cross(Vector3.UnitY, heading));
        }

        /// <summary>One turret on top of the ship, facing the given ship-space direction.</summary>
        private static ShipClassDef Gunboat(Vector3 facing) => new ShipClassDef("gunboat", "Gunboat", ShipRole.Frigate, SizeClass.Large, 50f, 600f,
            hp: 1500f, hardpoints: new[] { Hardpoint.Turret(new Pose(Vector3.Zero, TestShapes.Facing(facing)), LightTurret) });

        private static PartDef Turret(WeaponDef weapon, SizeClass size = SizeClass.Small) => new PartDef(
            "turret", "Turret", PartKind.Weapon, size, Array.Empty<SlotDef>(),
            new[] { new BoxDef(new Vector3(0f, 0f, 5f), new Vector3(5f, 5f, 5f), Quaternion.Identity) }, weapon: weapon);

        /// <summary>The test hull (box +-500 x, +-75 y, +-125 z) with hardpoints S on the +Z face at x = 400 and on the
        /// -Z face, a part slot on the +Z face at x = 0, and a hybrid L slot on top.</summary>
        private static HullDef ArmedHull()
        {
            var hull = TestShapes.Hull();
            return new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, new[]
            {
                TestShapes.Slot(new Vector3(400f, 0f, 125f), Vector3.UnitZ, SlotKind.Hardpoint, SizeClass.Small),
                TestShapes.Slot(new Vector3(400f, 0f, -125f), -Vector3.UnitZ, SlotKind.Hardpoint, SizeClass.Small),
                TestShapes.Slot(new Vector3(0f, 0f, 125f), Vector3.UnitZ, SlotKind.Part, SizeClass.Medium),
                TestShapes.Slot(new Vector3(-10f, 75f, 0f), Vector3.UnitY, SlotKind.Hybrid, SizeClass.Large),
                TestShapes.Slot(new Vector3(-500f, 0f, 0f), -Vector3.UnitX, SlotKind.Part, SizeClass.Medium),
            }, hull.Boxes, Hub.ShipTreeBayTests.HullWithBays().Bays);
        }

        private const int FrontTurret = 0;
        private const int BackTurret = 1;
        private const int FrontPart = 2;
        private const int TopHybrid = 3;
        private const int SternPart = 4;

        private static (ShipTree Tree, World World) Armed(params (int Slot, PartDef Part)[] parts)
        {
            var config = Config(start: 0);
            var tree = new ShipTree(ArmedHull());
            foreach (var (slot, part) in parts)
            {
                Assert.That(tree.Attach(ShipTree.HullNode, slot, part, out _), Is.EqualTo(AttachResult.Ok));
            }

            return (tree, new World(config, tree));
        }

        private static ShipClassDef Target() => Fighter(fuelSeconds: 1000f); // no weapons

        [Test]
        public void AMount_RefusesABadArc()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Hardpoint(Pose.Identity, FighterGun, 0f, false));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Hardpoint(Pose.Identity, FighterGun, 181f, false));
            Assert.Throws<ArgumentNullException>(() => new Hardpoint(Pose.Identity, null, 5f, false));
            Assert.That(Hardpoint.Gun(Vector3.Zero, FighterGun).HalfAngleDegrees, Is.EqualTo(5f));
            Assert.That(Hardpoint.Turret(Pose.Identity, LightTurret).HalfAngleDegrees, Is.EqualTo(90f));
        }

        [Test]
        public void AShip_HeadsTheWayItFlies_AndHoldsFacingTheBowInTheParade()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(ArmedFighter());
            Run(world, 40f);
            Assert.That(world.Fleet.HoldsParade(ship), Is.True);
            Assert.That(world.Fleet.HeadingOf(ship), Is.EqualTo(ParadeLayout.Facing));

            world.Fleet.Order(OrderKind.Move, new[] { ship }, world.Fleet.Positions[ship] + new Vector3(0f, 0f, -1000f));
            Run(world, 2f);
            Assert.That(Vector3.Distance(world.Fleet.HeadingOf(ship), -Vector3.UnitZ), Is.LessThan(0.01f));

            var enemy = world.Enemies.Spawn(Target(), 1, new Vector3(3000f, 0f, 0f))[0];
            Assert.That(world.Enemies.HeadingOf(enemy), Is.EqualTo(Vector3.UnitX), "a new enemy faces +X");
            world.Enemies.Move(new[] { enemy }, new Vector3(3000f, 0f, 1000f));
            Run(world, 1f);
            Assert.That(Vector3.Distance(world.Enemies.HeadingOf(enemy), Vector3.UnitZ), Is.LessThan(0.01f));
        }

        [Test]
        public void AFighter_FiresAtAnEnemyAheadInRange()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(ArmedFighter());
            Run(world, 40f);
            var enemy = world.Enemies.Spawn(Target(), 1, world.Fleet.Positions[ship] + new Vector3(300f, 0f, 0f))[0];
            Run(world, 2f);
            Assert.That(world.Enemies.HpOf(enemy), Is.LessThanOrEqualTo(80f), "about two shots a second");
            Assert.That(world.Enemies.HpOf(enemy), Is.GreaterThanOrEqualTo(50f), "not faster than its rate");
        }

        [Test]
        public void AGroupSpawnedTogether_DoesNotFireInOneVolley()
        {
            // Every gun of a new ship starts its reload at its own point, so a group does not fire all in one step
            // (which made every 16th step slow in a large battle).
            var (_, world) = Setup();
            var tough = new ShipClassDef("target", "Target", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, hp: 1e6f);
            var ship = world.Fleet.Spawn(tough);
            Run(world, 40f);
            world.Enemies.Spawn(ArmedFighter(fuelSeconds: 1000f), 20, world.Fleet.Positions[ship] + new Vector3(400f, 0f, 0f));
            Run(world, 3f); // the enemies turn to face their target
            var most = 0;
            for (var step = 0; step < 30; step++)
            {
                var before = world.Shots.Count;
                world.Step();
                most = Math.Max(most, world.Shots.Count - before);
            }

            Assert.That(world.Fleet.HpOf(ship), Is.LessThan(1e6f), "the group fires");
            Assert.That(most, Is.LessThanOrEqualTo(6), "new shots in the busiest step, of 20 guns");
        }

        [Test]
        public void AFighter_DoesNotFireBesideOrBehind_OrOutOfRange()
        {
            var (_, world) = Setup();
            var (_, at, ahead, side) = StrandedFighter(world);
            var beside = world.Enemies.Spawn(Target(), 1, at + ahead * 300f + side * 60f)[0]; // 11 degrees off the nose
            var behind = world.Enemies.Spawn(Target(), 1, at - ahead * 300f)[0];
            var far = world.Enemies.Spawn(Target(), 1, at + ahead * 700f)[0];
            Run(world, 3f);
            Assert.That(new[] { beside, behind, far }.Select(world.Enemies.HpOf), Has.All.EqualTo(100f));
            Assert.That(world.Shots.Count, Is.Zero);
        }

        [Test]
        public void AFighterGun_AimsAFewDegreesOffItsNose()
        {
            var (_, world) = Setup();
            var (_, at, ahead, side) = StrandedFighter(world);
            var enemy = world.Enemies.Spawn(Target(), 1, at + ahead * 300f + side * 21f)[0]; // 4 degrees
            Run(world, 2f);
            Assert.That(world.Enemies.HpOf(enemy), Is.LessThan(100f));
        }

        [Test]
        public void AMothershipTurret_FiresAtAnEnemyInFrontOfItsSlot_NotBehindOrOutOfRange()
        {
            var (_, world) = Armed((FrontTurret, Turret(LightTurret)));
            var front = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, 800f))[0];
            var behind = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, -700f))[0];
            var far = world.Enemies.Spawn(Target(), 1, new Vector3(-600f, 0f, 1100f))[0];
            Run(world, 3f);
            Assert.That(world.Enemies.HpOf(front), Is.LessThan(100f));
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(100f), "behind its slot, across the hull");
            Assert.That(world.Enemies.HpOf(far), Is.EqualTo(100f), "beyond 900 m");
        }

        [Test]
        public void ATurret_LeadsAMovingTarget_AndHitsIt()
        {
            // Las, 2026-12-09: turrets aim where a moving target will be when the shot arrives (fighter guns do not).
            var (_, world) = Armed((FrontTurret, Turret(LightTurret)));
            var crossing = world.Enemies.Spawn(Target(), 1, new Vector3(0f, 0f, 725f))[0];
            world.Enemies.Move(new[] { crossing }, new Vector3(5000f, 0f, 725f)); // across the turret's front at full speed
            Run(world, 5f);
            Assert.That(world.Enemies.HpOf(crossing), Is.LessThanOrEqualTo(100f - 4f * LightTurret.Damage), "most shots hit");
        }

        [Test]
        public void AMothershipTurret_FiresStraightAlongItsOwnBarrel()
        {
            // the Light Turret's shape: a base on the slot and a barrel out along its facing
            var barrelled = new PartDef("turret", "Turret", PartKind.Weapon, SizeClass.Small, Array.Empty<SlotDef>(), new[]
            {
                new BoxDef(new Vector3(0f, 0f, 5f), new Vector3(10f, 10f, 5f), Quaternion.Identity),
                new BoxDef(new Vector3(0f, 0f, 25f), new Vector3(2f, 2f, 15f), Quaternion.Identity),
            }, weapon: LightTurret);
            var (_, world) = Armed((FrontTurret, barrelled));
            var ahead = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, 700f))[0];
            Run(world, 3f);
            Assert.That(world.Enemies.HpOf(ahead), Is.LessThan(100f));
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp), "its shots leave through the barrel");
        }

        [Test]
        public void AMothershipTurret_FiresAtItsRate()
        {
            var (_, world) = Armed((TopHybrid, Turret(HeavyCannon, SizeClass.Large)));
            var tank = new ShipClassDef("tank", "Tank", ShipRole.Frigate, SizeClass.Large, 50f, 600f, hp: 1500f);
            var enemy = world.Enemies.Spawn(tank, 1, new Vector3(0f, 300f, 0f))[0]; // above the cannon
            Run(world, 9f);
            Assert.That(world.Enemies.HpOf(enemy), Is.EqualTo(1500f - 3 * 120f), "shells at 0, 4 and 8 s");
        }

        [Test]
        public void AMothershipTurret_HoldsFire_WhenTheHullIsInTheLine()
        {
            var target = new Vector3(-400f, 0f, 200f); // in front of the slot's face, behind a block that sticks out
            var (_, blocked) = Armed((FrontTurret, Turret(LightTurret)), (FrontPart, TestShapes.Block("block", SizeClass.Medium, SizeClass.Small)));
            var enemy = blocked.Enemies.Spawn(Target(), 1, target)[0];
            Run(blocked, 3f);
            Assert.That(blocked.Enemies.HpOf(enemy), Is.EqualTo(100f));
            Assert.That(blocked.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp), "it never shot its own block");

            var (_, open) = Armed((FrontTurret, Turret(LightTurret)));
            var other = open.Enemies.Spawn(Target(), 1, target)[0];
            Run(open, 3f);
            Assert.That(open.Enemies.HpOf(other), Is.LessThan(100f), "without the block it fires");
        }

        [Test]
        public void AMothershipTurret_HoldsFire_WhenAnOwnShipIsInTheLine()
        {
            var (_, world) = Armed((FrontTurret, Turret(LightTurret)), (SternPart, LaunchBay()));
            var ship = world.Fleet.Spawn(Target());
            var spot = new Vector3(400f, 0f, 450f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, spot);
            for (var i = 0; i < 30 * 120 && world.Fleet.Positions[ship] != spot; i++)
            {
                world.Step();
            }

            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(spot));
            var enemy = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, 800f))[0];
            Run(world, 3f);
            Assert.That(world.Enemies.HpOf(enemy), Is.EqualTo(100f));
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(Target().Hp));

            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(-300f, 0f, 600f));
            Run(world, 6f);
            Assert.That(world.Enemies.HpOf(enemy), Is.LessThan(100f), "the line is clear again");
        }

        [Test]
        public void AMothershipTurret_FiresThroughACivilianInTheLine()
        {
            var config = Config(start: 20, fuelSeconds: 1f); // shuttles to the dock run dry just outside and stay put
            var tree = new ShipTree(ArmedHull());
            Assert.That(tree.Attach(ShipTree.HullNode, FrontTurret, Turret(LightTurret), out _), Is.EqualTo(AttachResult.Ok));
            Assert.That(tree.Attach(ShipTree.HullNode, SternPart, Dock(), out _), Is.EqualTo(AttachResult.Ok));
            var world = new World(config, tree);
            for (var i = 0; i < 30 * 120 && world.Hub.CountState(CivilianState.Stranded) == 0; i++)
            {
                world.Step();
            }

            var civilian = Enumerable.Range(0, world.Hub.Count).First(s => world.Hub.StateOf(s) == CivilianState.Stranded);
            var enemy = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, 800f))[0];
            var muzzle = new Vector3(400f, 0f, 126f);
            world.Hub.Positions[civilian] = Vector3.Lerp(muzzle, world.Enemies.Positions[enemy], 0.5f); // on the line of fire
            var hp = world.Hub.HpOf(civilian);
            var lowest = hp;
            for (var i = 0; i < 90; i++)
            {
                world.Step();
                lowest = Math.Min(lowest, world.Hub.HpOf(civilian)); // a destroyed civilian comes back at full HP
            }

            Assert.That(world.Enemies.HpOf(enemy), Is.LessThan(100f), "civilians do not block its line");
            Assert.That(lowest, Is.LessThan(hp), "the shots went through it");
        }

        [Test]
        public void AnEnemyTurret_HoldsFire_WhenAnotherEnemyIsInTheLine_AndShootsTheMothershipOtherwise()
        {
            var (_, world) = Armed();
            world.Enemies.Spawn(Gunboat(-Vector3.UnitZ), 1, new Vector3(0f, 0f, 600f)); // within its standoff: it holds still
            var blocker = world.Enemies.Spawn(Target(), 1, new Vector3(0f, 0f, 400f))[0];
            Run(world, 3f);
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp));
            Assert.That(world.Enemies.HpOf(blocker), Is.EqualTo(100f));

            world.Enemies.Damage(blocker, 1000f);
            Run(world, 3f);
            Assert.That(world.MothershipHp, Is.LessThan(new HubConfig().MothershipHp), "the mothership is a target");
        }

        [Test]
        public void AnEnemyTurret_HoldsFire_WhenAnEnemyPodIsInTheLine()
        {
            var config = Config(start: 0);
            config.PodRange = 1f; // the pod runs dry at once and stays put
            var world = new World(config, new ShipTree(ArmedHull()));
            var crewed = new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: 40);
            world.Enemies.Damage(world.Enemies.Spawn(crewed, 1, new Vector3(3000f, 0f, 0f))[0], 1e6f);
            world.Wrecks.Clear();
            world.Step();
            Assert.That(world.Pods.StateOf(0), Is.EqualTo(PodState.Stranded));
            world.Pods.Positions[0] = new Vector3(0f, 0f, 400f);
            world.Enemies.Spawn(Gunboat(-Vector3.UnitZ), 1, new Vector3(0f, 0f, 600f)); // within its standoff: it holds still
            Run(world, 3f);
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp), "its own pod is in the way");
            Assert.That(world.Pods.HpOf(0), Is.EqualTo(new HubConfig().PodHp));
        }

        [Test]
        public void ALostMothership_StopsItsTurrets()
        {
            var (_, world) = Armed((FrontTurret, Turret(LightTurret)));
            world.DamageMothership(1e9f);
            var enemy = world.Enemies.Spawn(Target(), 1, new Vector3(400f, 0f, 800f))[0];
            Run(world, 3f);
            Assert.That(world.Enemies.HpOf(enemy), Is.EqualTo(100f));
        }

        [Test]
        public void AnEnemyFighter_ShootsAPlayerShipAhead()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Target());
            var spot = new Vector3(0f, 0f, -1500f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, spot);
            Run(world, 40f);
            Assert.That(world.Fleet.Positions[ship], Is.EqualTo(spot));
            world.Enemies.Spawn(ArmedFighter(), 1, spot - new Vector3(300f, 0f, 0f));
            Run(world, 2f);
            Assert.That(world.Fleet.HpOf(ship), Is.LessThan(Target().Hp));
        }

        [Test]
        public void TheSameSkirmish_GivesTheSameResult()
        {
            float[] Play()
            {
                var (_, world) = Armed((FrontTurret, Turret(LightTurret)), (TopHybrid, Turret(HeavyCannon, SizeClass.Large)));
                var enemies = world.Enemies.Spawn(ArmedFighter(), 10, new Vector3(400f, 0f, 700f));
                world.Enemies.Spawn(Gunboat(-Vector3.UnitZ), 2, new Vector3(-200f, 0f, 600f));
                Run(world, 20f);
                return enemies.Select(world.Enemies.HpOf).Append(world.MothershipHp).ToArray();
            }

            var a = Play();
            Assert.That(Play(), Is.EqualTo(a));
        }
    }
}
