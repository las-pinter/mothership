using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Hull HP: every ship has one pool; damage lowers it; at zero the ship is destroyed once.</summary>
    public class DamageTests
    {
        private static void StepUntil(World world, Func<bool> done, float seconds = 120f)
        {
            for (var i = 0; i < (int)(seconds * 30f) && !done(); i++)
            {
                world.Step();
            }

            Assert.That(done(), Is.True, "condition reached");
        }

        [Test]
        public void AShipClass_CarriesItsHp_AndRefusesNone()
        {
            Assert.That(new ShipClassDef("m", "M", ShipRole.Miner, SizeClass.Medium, 60f, 240f, hp: 150f).Hp, Is.EqualTo(150f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShipClassDef("m", "M", ShipRole.Miner, SizeClass.Medium, 60f, 240f, hp: 0f));
        }

        [Test]
        public void ASpawnedShip_StartsAtFullHp()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(Fighter().Hp));
        }

        [Test]
        public void Damage_LowersHp_AndAtZero_DestroysTheShipOnce()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => world.Fleet.IsVisible(ship));
            var at = world.Fleet.Positions[ship];

            Assert.That(world.Fleet.Damage(ship, 60f), Is.False);
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(40f));
            Assert.That(world.Fleet.Damage(ship, 50f), Is.True, "this hit destroys it");
            Assert.That(world.Fleet.HpOf(ship), Is.Zero);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Destroyed));
            Assert.That(world.Fleet.IsVisible(ship), Is.False);
            Assert.That(world.Destroyed, Is.EqualTo(new[] { new Destruction(BodyKind.Player, ship, at) }));

            Assert.That(world.Fleet.Damage(ship, 10f), Is.False, "a destroyed ship takes no more damage");
            Assert.That(world.Destroyed.Count, Is.EqualTo(1));
            world.Step();
            Assert.That(world.Destroyed, Is.Empty, "events last until the next step");
        }

        [Test]
        public void ADockedShip_TakesNoDamage()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Assert.That(world.Fleet.IsVisible(ship), Is.False);
            Assert.That(world.Fleet.Damage(ship, 500f), Is.False);
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(Fighter().Hp));
        }

        [Test]
        public void NegativeDamage_Throws()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Assert.Throws<ArgumentOutOfRangeException>(() => world.Fleet.Damage(ship, -1f));
        }

        [Test]
        public void ADestroyedShip_LeavesTheParade_AndTheOthersMoveUp()
        {
            var (_, world) = Setup();
            var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter())).ToArray();
            StepUntil(world, () => ships.All(world.Fleet.HoldsParade));
            var first = ships.Single(s => world.Fleet.ParadeIndexOf(s) == 0);

            world.Fleet.Damage(first, 1000f);
            Assert.That(world.Fleet.InParade(first), Is.False);
            Assert.That(ships.Where(s => s != first).Select(world.Fleet.ParadeIndexOf).OrderBy(i => i), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void ADestroyedShip_FreesRoomUnderTheCap_AndItsNumberIsReused()
        {
            var (_, world) = Setup(maxPlayers: 2);
            var a = world.Fleet.Spawn(Fighter());
            world.Fleet.Spawn(Fighter());
            StepUntil(world, () => world.Fleet.IsVisible(a));
            Assert.That(world.Fleet.CanSpawn(Fighter()), Is.False, "full");

            world.Fleet.Damage(a, 1000f);
            Assert.That(world.Fleet.Alive, Is.EqualTo(1));
            Assert.That(world.Fleet.CanSpawn(Fighter()), Is.True);
            var c = world.Fleet.Spawn(Miner());
            Assert.That(c, Is.EqualTo(a), "the destroyed ship's number is reused");
            Assert.That(world.Fleet.ClassOf(c).Role, Is.EqualTo(ShipRole.Miner));
            Assert.That(world.Fleet.HpOf(c), Is.EqualTo(Miner().Hp));
            Assert.That(world.Fleet.Count, Is.EqualTo(2));
        }

        [Test]
        public void AGroupOrder_WithADestroyedShip_GivesTheSurvivorsTheSameSlots()
        {
            Vector3[] Slots(bool destroyFirst)
            {
                var (_, world) = Setup();
                var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter())).ToArray();
                StepUntil(world, () => ships.All(world.Fleet.HoldsParade));
                if (destroyFirst)
                {
                    world.Fleet.Damage(ships[0], 1000f);
                }

                var group = destroyFirst ? ships : ships.Skip(1).ToArray();
                world.Fleet.Order(OrderKind.Move, group, new Vector3(0f, 0f, -1500f));
                StepUntil(world, () => ships.Skip(1).All(s => world.Fleet.StateOf(s) == PlayerShipState.Idle && !world.Fleet.InParade(s)));
                Assert.That(world.Fleet.StateOf(ships[0]), Is.EqualTo(destroyFirst ? PlayerShipState.Destroyed : PlayerShipState.Idle));
                return ships.Skip(1).Select(s => world.Fleet.Positions[s]).ToArray();
            }

            Assert.That(Slots(destroyFirst: true), Is.EqualTo(Slots(destroyFirst: false)));
        }

        [Test]
        public void AShipDestroyedOnItsWayToLand_StaysDestroyed()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => world.Fleet.HoldsParade(ship));
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.LandingLine || world.Fleet.StateOf(ship) == PlayerShipState.Landing);
            world.Fleet.Damage(ship, 1000f);
            Run(world, 20f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Destroyed));
        }

        [Test]
        public void WhenTheEscortedShipIsDestroyed_TheEscortHoldsWhereItIs()
        {
            var (_, world) = Setup();
            var target = world.Fleet.Spawn(Fighter());
            var escort = world.Fleet.Spawn(Fighter());
            StepUntil(world, () => world.Fleet.HoldsParade(target) && world.Fleet.HoldsParade(escort));
            world.Fleet.OrderOnShip(new[] { escort }, target);
            world.Fleet.Order(OrderKind.Move, new[] { target }, new Vector3(0f, 0f, -1500f));
            StepUntil(world, () => world.Fleet.StateOf(escort) == PlayerShipState.Following);
            Run(world, 3f);

            world.Fleet.Damage(target, 1000f);
            Assert.That(world.Fleet.MissionOf(escort), Is.EqualTo(ShipMission.None));
            var at = world.Fleet.Positions[escort];
            Run(world, 5f);
            Assert.That(world.Fleet.StateOf(escort), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(Vector3.Distance(world.Fleet.Positions[escort], at), Is.LessThan(20f), "it holds (separation may nudge it)");
        }

        [Test]
        public void WhenAStrandedShipIsDestroyed_ItsRescuerTurnsBack()
        {
            var (_, hub) = Setup(Config(start: 0), (Top, LaunchBay()), (Port, Maintenance()));
            var world = hub.World;
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 15f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(1500f, 0f, 4000f));
            StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded);
            StepUntil(world, () => Enumerable.Range(0, hub.MaintenanceCount).Any(hub.MaintenanceVisible), 30f);

            world.Fleet.Damage(ship, 1000f);
            Assert.That(world.Fleet.RescuerOf(ship), Is.EqualTo(-1));
            StepUntil(world, () => !Enumerable.Range(0, hub.MaintenanceCount).Any(hub.MaintenanceVisible), 300f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Destroyed), "not revived by a refuel");
        }

        [Test]
        public void TheSameDamage_GivesTheSameWorld()
        {
            (Vector3[], CivilianState[], int) Play()
            {
                var (_, hub) = Setup(Config(start: 200), (Top, LaunchBay()));
                var world = hub.World;
                for (var i = 0; i < 4; i++)
                {
                    world.Fleet.Spawn(Fighter());
                }

                Run(world, 40f);
                world.Fleet.Damage(1, 1000f);
                foreach (var ship in Enumerable.Range(0, hub.Count).Where(hub.IsVisible).Take(5).ToArray())
                {
                    hub.Damage(ship, 1000f);
                }

                hub.AddCivilians(3);
                Run(world, 40f);
                return (world.Fleet.Positions.Take(world.Fleet.Count).Concat(hub.Positions.Take(hub.Count)).ToArray(),
                    Enumerable.Range(0, hub.Count).Select(hub.StateOf).ToArray(), hub.Population);
            }

            var (positionsA, statesA, populationA) = Play();
            var (positionsB, statesB, populationB) = Play();
            Assert.That(positionsB, Is.EqualTo(positionsA));
            Assert.That(statesB, Is.EqualTo(statesA));
            Assert.That(populationB, Is.EqualTo(populationA));
        }

        [Test]
        public void ACivilian_HasHpBySize()
        {
            var (_, hub) = Setup(Config(start: 50));
            var config = new HubConfig();
            foreach (var ship in Enumerable.Range(0, hub.Count))
            {
                var expected = hub.SizeOf(ship) == SizeClass.Small ? config.CivilianHpSmall
                    : hub.SizeOf(ship) == SizeClass.Medium ? config.CivilianHpMedium : config.CivilianHpLarge;
                Assert.That(hub.HpOf(ship), Is.EqualTo(expected));
            }
        }

        [Test]
        public void ADestroyedCivilian_LeavesThePopulationAlone_AndComesBackDocked()
        {
            var (_, hub) = Setup(Config(start: 50));
            var world = hub.World;
            StepUntil(world, () => Enumerable.Range(0, hub.Count).Any(hub.IsVisible));
            var ship = Enumerable.Range(0, hub.Count).First(hub.IsVisible);
            var at = hub.Positions[ship];
            var hp = hub.HpOf(ship);
            var population = hub.Population;
            var count = hub.Count;

            Assert.That(hub.Damage(ship, 10000f), Is.True);
            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Docked));
            Assert.That(hub.HpOf(ship), Is.EqualTo(hp), "back at full HP");
            Assert.That(hub.Population, Is.EqualTo(population));
            Assert.That(hub.Count, Is.EqualTo(count));
            Assert.That(hub.CrewTaken, Is.Zero);
            Assert.That(world.Destroyed, Is.EqualTo(new[] { new Destruction(BodyKind.Civilian, ship, at) }), "still reported, for the look");
            Run(world, 5f);
        }

        [Test]
        public void AStrandedCivilian_DestroyedWhileRescued_IsBackInside_AndItsRescuerTurnsBack()
        {
            var (_, hub) = Setup(Config(start: 100, fuelSeconds: 5f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
            var world = hub.World;
            StepUntil(world, () => Enumerable.Range(0, hub.Count).Any(s => hub.RescuerOf(s) >= 0), 300f);
            var ship = Enumerable.Range(0, hub.Count).First(s => hub.RescuerOf(s) >= 0);
            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Stranded));
            var population = hub.Population;

            Assert.That(hub.Damage(ship, 10000f), Is.True);
            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Docked));
            Assert.That(hub.RescuerOf(ship), Is.EqualTo(-1));
            Assert.That(hub.FuelOf(ship), Is.EqualTo(1f), "docking refuels");
            Assert.That(world.Facilities.IsQueued(ship) || world.Facilities.IsBerthed(ship), Is.False);
            Run(world, 60f); // it goes back to work like any docked ship
            Assert.That(hub.Population, Is.EqualTo(population));
        }

        [Test]
        public void ACivilianFlyingHomeAsCrew_CountsAsCrewWhenDestroyed_AsIfItLanded()
        {
            var (_, hub) = Setup(Config(start: 50));
            var world = hub.World;
            StepUntil(world, () => Enumerable.Range(0, hub.Count).Count(hub.IsVisible) >= 3);
            Assert.That(hub.TakeCrew(hub.Population), Is.True, "everyone, so those outside are marked");
            var ship = Enumerable.Range(0, hub.Count).First(s => hub.IsVisible(s) && hub.IsCrewOnLanding(s));
            var crew = hub.CrewTaken;

            Assert.That(hub.Damage(ship, 10000f), Is.True);
            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Retired));
            Assert.That(hub.CrewTaken, Is.EqualTo(crew), "still counted as crew");
            Assert.That(hub.Population, Is.Zero);
            Assert.That(hub.CanAddCivilians, Is.True);
        }

        [Test]
        public void ADockedCivilian_TakesNoDamage()
        {
            var (_, hub) = Setup(Config(start: 50));
            var ship = Enumerable.Range(0, hub.Count).First(s => !hub.IsVisible(s));
            var hp = hub.HpOf(ship);
            Assert.That(hub.Damage(ship, 10000f), Is.False);
            Assert.That(hub.HpOf(ship), Is.EqualTo(hp));
        }

        [Test]
        public void TheMothership_AtZeroHp_IsLost()
        {
            var (_, world) = Setup();
            Assert.That(world.MothershipHp, Is.EqualTo(new HubConfig().MothershipHp));
            Assert.That(world.DamageMothership(new HubConfig().MothershipHp - 1f), Is.False);
            Assert.That(world.MothershipMaxHp, Is.EqualTo(new HubConfig().MothershipHp), "the max stays");
            Assert.That(world.Lost, Is.False);
            Assert.That(world.DamageMothership(5f), Is.True);
            Assert.That(world.Lost, Is.True);
            Assert.That(world.MothershipHp, Is.Zero);
            Assert.That(world.Destroyed.Select(d => d.Kind), Is.EqualTo(new[] { BodyKind.Mothership }));
            Assert.That(world.DamageMothership(5f), Is.False, "destroyed once");
        }

        [Test]
        public void TheHpNumbers_MatchTheStudyTable()
        {
            var config = new HubConfig();
            Assert.That(new[] { config.CivilianHpSmall, config.CivilianHpMedium, config.CivilianHpLarge, config.MothershipHp },
                Is.EqualTo(new[] { 40f, 80f, 200f, 20000f }));
        }
    }
}
