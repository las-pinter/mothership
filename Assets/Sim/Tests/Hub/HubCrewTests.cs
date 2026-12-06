using System.Linq;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    public class HubCrewTests
    {
        [Test]
        public void TakeCrew_LowersThePopulation_AndRetiresDockedCivilians()
        {
            var (_, hub) = Setup(Config(start: 20));

            var taken = hub.TakeCrew(5);

            Assert.That(taken, Is.True);
            Assert.That(hub.Population, Is.EqualTo(15));
            Assert.That(hub.CountState(CivilianState.Retired), Is.EqualTo(5));
            Assert.That(hub.CountInside(), Is.EqualTo(15), "retired civilians are not counted inside");
        }

        [Test]
        public void TakeCrew_MoreThanThePopulation_ChangesNothing()
        {
            var (_, hub) = Setup(Config(start: 3));

            var taken = hub.TakeCrew(4);

            Assert.That(taken, Is.False);
            Assert.That(hub.Population, Is.EqualTo(3));
            Assert.That(hub.CountState(CivilianState.Retired), Is.Zero);
        }

        [Test]
        public void TakeCrew_UsesJoblessDockedCiviliansFirst()
        {
            var (_, hub) = Setup(Config(start: 20, allSmall: true), (Starboard, Dock(5)));
            hub.World.Step(); // 5 become shuttles
            var shuttles = Ships(hub, s => hub.RoleOf(s) == CivilianRole.Shuttle);

            hub.TakeCrew(10);

            Assert.That(shuttles.All(s => hub.StateOf(s) != CivilianState.Retired), Is.True);
            Assert.That(hub.CountRole(CivilianRole.Shuttle), Is.EqualTo(5));
        }

        [Test]
        public void CiviliansOutside_RetireWhenTheyLand()
        {
            var (_, hub) = Setup(Config(start: 10, allSmall: true), (Starboard, Dock(12)));
            Run(hub, 60f); // shuttles are out
            var outside = Ships(hub, hub.IsVisible);
            Assume.That(outside, Is.Not.Empty);

            hub.TakeCrew(10);
            var populationAtOnce = hub.Population;
            Run(hub, 300f);

            Assert.That(populationAtOnce, Is.Zero, "crew counts at once");
            Assert.That(outside.All(s => hub.StateOf(s) == CivilianState.Retired), Is.True, "everyone flew home and retired");
            Assert.That(Ships(hub, hub.IsVisible), Is.Empty);
        }

        [Test]
        public void StrandedCivilian_TakenAsCrew_FliesHomeAfterItsRescue_NotBackToWork()
        {
            var (_, hub) = Setup(Config(start: 20, fuelSeconds: 40f, allSmall: true), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
            for (var i = 0; i < 30 * 600 && hub.CountState(CivilianState.Stranded) == 0; i++)
            {
                hub.World.Step();
            }

            var stranded = Ships(hub, s => hub.StateOf(s) == CivilianState.Stranded);
            Assume.That(stranded, Is.Not.Empty);

            hub.TakeCrew(hub.Population);
            var backToWork = false;
            Run(hub, 600f, h => backToWork |= stranded.Any(s =>
                h.StateOf(s) == CivilianState.Queued || h.StateOf(s) == CivilianState.Berthed));

            Assert.That(backToWork, Is.False, "a ship taken as crew takes no more job legs");
            Assert.That(stranded.All(s => hub.StateOf(s) == CivilianState.Retired), Is.True);
        }

        [Test]
        public void BerthedShuttle_TakenAsCrew_LeavesTheDockAndRetires()
        {
            // A long tank, so no shuttle lands to refuel on its own within the test.
            var (tree, hub) = Setup(Config(start: 20, fuelSeconds: 5000f, allSmall: true), (Starboard, Dock(12)));
            for (var i = 0; i < 30 * 300 && hub.CountState(CivilianState.Berthed) == 0; i++)
            {
                hub.World.Step();
            }

            var berthed = Ships(hub, s => hub.StateOf(s) == CivilianState.Berthed);
            Assume.That(berthed, Is.Not.Empty);

            hub.TakeCrew(hub.Population);
            Run(hub, 120f);

            Assert.That(berthed.All(s => hub.StateOf(s) == CivilianState.Retired), Is.True);
            Assert.That(hub.Facilities.BerthedCount(tree.Facilities().Single().Node), Is.Zero);
        }

        [Test]
        public void NewComers_TakeRetiredSlots()
        {
            var config = Config(start: 10, max: 10);
            var (_, hub) = Setup(config);
            hub.TakeCrew(4);

            var added = hub.AddCivilians(10);

            Assert.That(added, Is.EqualTo(4));
            Assert.That(hub.Count, Is.EqualTo(10));
            Assert.That(hub.Population, Is.EqualTo(10));
        }

        [Test]
        public void ReturnedCrew_DocksAsCiviliansAgain_InTheirOldSlots()
        {
            var (_, hub) = Setup(Config(start: 10));
            hub.TakeCrew(4);

            var back = hub.ReturnCrew(3);

            Assert.That(back, Is.EqualTo(3));
            Assert.That(hub.Population, Is.EqualTo(9));
            Assert.That(hub.Count, Is.EqualTo(10), "no new slots while retired ones are free");
            Assert.That(hub.CountState(CivilianState.Retired), Is.EqualTo(1));
            Assert.That(hub.CountState(CivilianState.Docked), Is.EqualTo(9));
        }

        [Test]
        public void ReturnedCrew_StillFlyingHome_JustStaysCivilian()
        {
            var (_, hub) = Setup(Config(start: 10, allSmall: true), (Starboard, Dock(12)));
            Run(hub, 60f); // shuttles are out
            var outside = Ships(hub, hub.IsVisible);
            Assume.That(outside, Is.Not.Empty);
            hub.TakeCrew(10);

            hub.ReturnCrew(10);
            Run(hub, 300f);

            Assert.That(hub.Population, Is.EqualTo(10));
            Assert.That(outside.Any(hub.IsCrewOnLanding), Is.False);
            Assert.That(hub.CountState(CivilianState.Retired), Is.EqualTo(0), "the ones outside never retired");
        }

        [Test]
        public void ReturnedCrew_NeverPassesTheCap()
        {
            var (_, hub) = Setup(Config(start: 10, max: 10));
            hub.TakeCrew(4);
            hub.AddCivilians(4); // newcomers took the retired slots

            var back = hub.ReturnCrew(4);

            Assert.That(back, Is.Zero);
            Assert.That(hub.Population, Is.EqualTo(10));
        }
    }
}
