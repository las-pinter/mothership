using NUnit.Framework;
using Mothership.Sim.Tests.Parts;

namespace Mothership.Sim.Tests.Hub
{
    public class WorldTests
    {
        [Test]
        public void IdRanges_FollowEachOther_CiviliansThenMaintenanceThenPlayers()
        {
            var config = new HubConfig { MaxCivilians = 500, MaxMaintenanceShips = 20, MaxPlayerShips = 100 };
            var world = new World(config, new ShipTree(TestShapes.Hull()));
            Assert.That(world.MaintenanceBase, Is.EqualTo(500));
            Assert.That(world.PlayerBase, Is.EqualTo(520));
            Assert.DoesNotThrow(() => world.Bays.Cancel(619), "the registries cover the player range");
            Assert.That(world.Facilities.FacilityOf(619), Is.EqualTo(-1));
        }

        [Test]
        public void TheHub_SharesTheWorldsRegistriesAndClock()
        {
            var config = new HubConfig();
            var world = new World(config, new ShipTree(TestShapes.Hull()));
            Assert.That(world.Hub.Facilities, Is.SameAs(world.Facilities));
            Assert.That(world.Hub.Bays, Is.SameAs(world.Bays));
            world.Step();
            world.Step();
            Assert.That(world.Hub.Tick, Is.EqualTo(2));
            Assert.That(world.Asteroids.Count, Is.EqualTo(config.AsteroidFields * config.AsteroidsPerField));
        }

        [Test]
        public void NegativePlayerCap_IsRefused()
        {
            Assert.Throws<System.ArgumentException>(() => new HubConfig { MaxPlayerShips = -1 }.Validate());
        }
    }
}
