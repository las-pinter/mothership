using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Enemy ships: placed in groups at a point from the player's ship data, at most the cap, burning fuel
    /// like player ships, destroyed at zero HP, and cleared all at once.</summary>
    public class EnemyTests
    {
        private static readonly Vector3 Point = new Vector3(2000f, 0f, 1500f);

        private static ShipClassDef Frigate() =>
            new ShipClassDef("frigate", "Frigate", ShipRole.Frigate, SizeClass.Large, 50f, 600f, crew: 10, hp: 1500f);

        [Test]
        public void AGroup_AppearsAroundThePoint_AtFullHpAndFuel()
        {
            var (_, world) = Setup();
            var ships = world.Enemies.Spawn(Fighter(), 5, Point);
            Assert.That(ships.Length, Is.EqualTo(5));
            Assert.That(world.Enemies.Alive, Is.EqualTo(5));
            foreach (var ship in ships)
            {
                Assert.That(Vector3.Distance(world.Enemies.Positions[ship], Point), Is.LessThan(150f), "near the point");
                Assert.That(world.Enemies.HpOf(ship), Is.EqualTo(Fighter().Hp));
                Assert.That(world.Enemies.FuelOf(ship), Is.EqualTo(1f));
                Assert.That(world.Enemies.StateOf(ship), Is.EqualTo(EnemyState.Idle));
                Assert.That(world.Enemies.ClassOf(ship).Role, Is.EqualTo(ShipRole.Fighter));
            }

            Assert.That(ships.Select(s => world.Enemies.Positions[s]).Distinct().Count(), Is.EqualTo(5), "each on its own spot");
        }

        [Test]
        public void ThePlayersCrew_IsNotTaken()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 50));
            var population = hub.Population;
            hub.World.Enemies.Spawn(Frigate(), 1, Point);
            Assert.That(hub.Population, Is.EqualTo(population));
        }

        [Test]
        public void TheCap_StopsAt100()
        {
            var (_, world) = Setup();
            Assert.That(world.Enemies.Spawn(Fighter(), 10, Point).Length, Is.EqualTo(10));
            for (var i = 0; i < 9; i++)
            {
                world.Enemies.Spawn(Fighter(), 10, Point);
            }

            Assert.That(world.Enemies.Alive, Is.EqualTo(100));
            Assert.That(world.Enemies.CanSpawn, Is.False);
            Assert.That(world.Enemies.Spawn(Fighter(), 1, Point), Is.Empty, "the 101st is refused");
        }

        [Test]
        public void AGroupOverTheCap_IsCutShort()
        {
            var (_, world) = Setup();
            for (var i = 0; i < 9; i++)
            {
                world.Enemies.Spawn(Fighter(), 10, Point);
            }

            world.Enemies.Spawn(Fighter(), 5, Point);
            Assert.That(world.Enemies.Spawn(Fighter(), 10, Point).Length, Is.EqualTo(5));
        }

        [Test]
        public void AMovingEnemy_BurnsFuel_AndStopsWhenDry()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(fuelSeconds: 5f), 1, Point)[0];
            world.Enemies.Move(new[] { ship }, Point + new Vector3(0f, 0f, 3000f));
            Run(world, 1f);
            Assert.That(world.Enemies.StateOf(ship), Is.EqualTo(EnemyState.Moving));
            Assert.That(world.Enemies.FuelOf(ship), Is.EqualTo(0.8f).Within(0.01f));

            Run(world, 5f);
            Assert.That(world.Enemies.StateOf(ship), Is.EqualTo(EnemyState.Stranded));
            Assert.That(world.Enemies.FuelOf(ship), Is.Zero);
            var at = world.Enemies.Positions[ship];
            Run(world, 2f);
            Assert.That(world.Enemies.Positions[ship], Is.EqualTo(at), "it cannot move");
            Assert.That(Vector3.Distance(at, Point), Is.EqualTo(120f * 5f).Within(5f), "it flew at its speed until dry");
        }

        [Test]
        public void AnEnemyThatArrives_HoldsAndBurnsNoMore()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, Point)[0];
            var goal = Point + new Vector3(0f, 0f, 240f);
            world.Enemies.Move(new[] { ship }, goal);
            Run(world, 3f);
            Assert.That(world.Enemies.StateOf(ship), Is.EqualTo(EnemyState.Idle));
            Assert.That(world.Enemies.Positions[ship], Is.EqualTo(goal));
            var fuel = world.Enemies.FuelOf(ship);
            Run(world, 2f);
            Assert.That(world.Enemies.FuelOf(ship), Is.EqualTo(fuel));
        }

        [Test]
        public void AnEnemy_RoutesAroundTheMothership()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, new Vector3(-2000f, 0f, 0f))[0];
            world.Enemies.Move(new[] { ship }, new Vector3(2000f, 0f, 0f));
            var hull = Footprint.Of(world.Tree, 0f); // the hull itself; routes run along the skirt, 40 m outside
            var inside = false;
            for (var i = 0; i < 30 * 60 && world.Enemies.StateOf(ship) == EnemyState.Moving; i++)
            {
                world.Step();
                var p = world.Enemies.Positions[ship];
                inside |= Footprint.Contains(hull, new Vector2(p.X, p.Z));
            }

            Assert.That(inside, Is.False, "it never cut through the hull outline");
        }

        [Test]
        public void Damage_AtZero_DestroysTheEnemyOnce_AndFreesRoom()
        {
            var (_, world) = Setup();
            var ship = world.Enemies.Spawn(Fighter(), 1, Point)[0];
            var at = world.Enemies.Positions[ship];
            Assert.That(world.Enemies.Damage(ship, 99f), Is.False);
            Assert.That(world.Enemies.HpOf(ship), Is.EqualTo(1f));
            Assert.That(world.Enemies.Damage(ship, 5f), Is.True);
            Assert.That(world.Enemies.StateOf(ship), Is.EqualTo(EnemyState.Destroyed));
            Assert.That(world.Enemies.IsVisible(ship), Is.False);
            Assert.That(world.Enemies.Damage(ship, 5f), Is.False);
            Assert.That(world.Destroyed, Is.EqualTo(new[] { new Destruction(BodyKind.Enemy, ship, at) }));
            Assert.That(world.Enemies.Alive, Is.Zero);
            Assert.That(world.Enemies.Spawn(Frigate(), 1, Point), Is.EqualTo(new[] { ship }), "its number is reused");
            Assert.That(world.Enemies.HpOf(ship), Is.EqualTo(1500f));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.Enemies.Damage(ship, -1f));
        }

        [Test]
        public void Clear_RemovesEveryEnemy_WithoutDestructions()
        {
            var (_, world) = Setup();
            world.Enemies.Spawn(Fighter(), 10, Point);
            world.Enemies.Spawn(Frigate(), 1, Point);
            world.Enemies.Clear();
            Assert.That(world.Enemies.Alive, Is.Zero);
            Assert.That(world.Enemies.Count, Is.Zero);
            Assert.That(world.Destroyed, Is.Empty, "cleared, not destroyed: no wrecks or pods");
            Assert.That(world.Enemies.Spawn(Fighter(), 1, Point), Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void EnemiesSentToOneSpot_KeepTwoShipLengthsApart()
        {
            var (_, world) = Setup();
            var a = world.Enemies.Spawn(Fighter(), 1, Point)[0];
            var b = world.Enemies.Spawn(Fighter(), 1, Point + new Vector3(0f, 0f, 400f))[0];
            var goal = Point + new Vector3(600f, 0f, 200f);
            world.Enemies.Move(new[] { a }, goal);
            world.Enemies.Move(new[] { b }, goal);
            Run(world, 15f);
            Assert.That(Vector3.Distance(world.Enemies.Positions[a], world.Enemies.Positions[b]), Is.GreaterThanOrEqualTo(2f * 12f - 0.5f));
        }

        [Test]
        public void TheSameSpawnsAndMoves_GiveTheSamePositions()
        {
            Vector3[] Play()
            {
                var (_, world) = Setup();
                var ships = world.Enemies.Spawn(Fighter(), 10, Point);
                world.Enemies.Move(ships, new Vector3(-1500f, 0f, -800f));
                Run(world, 30f);
                return world.Enemies.Positions.Take(world.Enemies.Count).ToArray();
            }

            Assert.That(Play(), Is.EqualTo(Play()));
        }
    }
}
