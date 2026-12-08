using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class BayRegistryTests
    {
        private const float Dt = 1f / 30f;
        private const int Capacity = 100;

        private static (ShipTree Tree, BayRegistry Bays) Setup(bool launchBay = false)
        {
            var tree = new ShipTree(ShipTreeBayTests.HullWithBays());
            if (launchBay)
            {
                tree.Attach(ShipTree.HullNode, 0, ShipTreeBayTests.LaunchBayBlock(), out _);
            }

            var bays = new BayRegistry(Capacity);
            bays.Sync(tree, new List<int>(), new List<int>());
            return (tree, bays);
        }

        private sealed class Events
        {
            public readonly List<(int Ship, int Bay)> Launched = new List<(int Ship, int Bay)>();
            public readonly List<(int Ship, int Bay)> Landed = new List<(int Ship, int Bay)>();
        }

        /// <summary>Steps the registry; every landing ship is at its door at once unless <paramref name="atDoor"/> is false.</summary>
        private static Events Run(BayRegistry bays, float seconds, bool atDoor = true)
        {
            var events = new Events();
            for (var i = 0; i < (int)System.Math.Round(seconds / Dt); i++)
            {
                if (atDoor)
                {
                    for (var ship = 0; ship < Capacity; ship++)
                    {
                        bays.ReachDoor(ship);
                    }
                }

                bays.Step(Dt, events.Launched, events.Landed);
            }

            return events;
        }

        [Test]
        public void ALandingSlot_StartsItsTime_OnlyAtTheDoor()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            bays.ReserveLanding(bow, 1, SizeClass.Small);
            bays.ArriveLanding(1);
            var events = Run(bays, 2f, atDoor: false);
            Assert.That(bays.IsLanding(1), Is.True, "still gliding in");
            Assert.That(events.Landed, Is.Empty);
            Assert.That(bays.SlotTimeLeft(1), Is.EqualTo(BayRegistry.SlotSeconds(SizeClass.Small)));

            bays.ReachDoor(1);
            events = Run(bays, BayRegistry.SlotSeconds(SizeClass.Small) + Dt, atDoor: false);
            Assert.That(events.Landed.Select(e => e.Ship), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void TheRestOfTheStepAfterTheDoor_CountsAsSlotTime_Once()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            bays.ReserveLanding(bow, 1, SizeClass.Small);
            bays.ArriveLanding(1);
            Run(bays, Dt, atDoor: false);
            Assert.That(bays.IsLanding(1), Is.True);

            bays.ReachDoor(1, 0.02f);
            bays.ReachDoor(1, 0.02f); // still at the door in the next step: no more time taken
            Assert.That(bays.SlotTimeLeft(1), Is.EqualTo(BayRegistry.SlotSeconds(SizeClass.Small) - 0.02f).Within(1e-5f));
        }

        private static int Bow(BayRegistry bays) => bays.Bays.First(b => b.Launch.Position.X > 0f && b.Def.Class == BayClass.Civilian).Id;

        [Test]
        public void Launches_UseEachSlotOnce_SmallShipsMayTakeTheLargeSlot()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            for (var ship = 0; ship < 5; ship++)
            {
                bays.RequestLaunch(bow, ship, SizeClass.Small);
            }

            Run(bays, Dt);
            Assert.That(Enumerable.Range(0, 5).Count(bays.IsLaunching), Is.EqualTo(3), "2 Small slots + 1 Large slot");

            var events = Run(bays, 0.32f); // a Small launch takes 0.3 s
            Assert.That(events.Launched.Select(e => e.Ship), Is.EquivalentTo(new[] { 0, 1, 2 }));
            Assert.That(Enumerable.Range(0, 5).Count(bays.IsLaunching), Is.EqualTo(2));
        }

        [TestCase(SizeClass.Small, 0.3f)]
        [TestCase(SizeClass.Medium, 0.6f)]
        [TestCase(SizeClass.Large, 3f)]
        public void LaunchTime_DependsOnShipSize(SizeClass size, float seconds)
        {
            var (_, bays) = Setup();
            bays.RequestLaunch(Bow(bays), 0, size);
            Assert.That(Run(bays, seconds - 0.1f).Launched, Is.Empty);
            Assert.That(Run(bays, 0.2f).Launched.Single().Ship, Is.EqualTo(0));
        }

        [Test]
        public void MediumShips_WaitForTheLargeSlot()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            bays.RequestLaunch(bow, 0, SizeClass.Medium);
            bays.RequestLaunch(bow, 1, SizeClass.Medium);
            Run(bays, Dt);
            Assert.That(bays.IsLaunching(0), Is.True);
            Assert.That(bays.IsLaunching(1), Is.False, "the only slot that fits is busy");
            Assert.That(Run(bays, 0.65f).Launched.Select(e => e.Ship), Is.EqualTo(new[] { 0 })); // Medium: 0.6 s
        }

        [Test]
        public void UtilityShips_UseOnlyMilitaryUtilityBays()
        {
            var (tree, bays) = Setup();
            Assert.That(bays.ChooseLaunch(SizeClass.Medium, utility: true), Is.EqualTo(-1));
            Assert.That(bays.ChooseLaunch(SizeClass.Medium, utility: false), Is.Not.EqualTo(-1));

            tree.Attach(ShipTree.HullNode, 0, ShipTreeBayTests.LaunchBayBlock(), out _);
            bays.Sync(tree, new List<int>(), new List<int>());
            var chosen = bays.ChooseLaunch(SizeClass.Medium, utility: true);
            Assert.That(bays.Get(chosen).Def.Class, Is.EqualTo(BayClass.MilitaryUtility));
            Assert.That(bays.ChooseLaunch(SizeClass.Large, utility: true), Is.EqualTo(-1), "no Large slot there");
        }

        [Test]
        public void Landings_LineUpFirstComeFirstServed_AndGoBeforeLaunches()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            foreach (var ship in new[] { 5, 3, 8 })
            {
                bays.ReserveLanding(bow, ship, SizeClass.Large);
                bays.ArriveLanding(ship);
            }

            bays.RequestLaunch(bow, 9, SizeClass.Large);
            Assert.That(bays.LineIndex(5), Is.EqualTo(0));
            Assert.That(bays.LineIndex(8), Is.EqualTo(2));

            var events = Run(bays, 12.3f);
            Assert.That(events.Landed.Select(e => e.Ship), Is.EqualTo(new[] { 5, 3, 8 }));
            Assert.That(events.Launched.Select(e => e.Ship), Is.EqualTo(new[] { 9 }));
        }

        [Test]
        public void ChooseLanding_WeighsTheLineAgainstTheDistance()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            var stern = bays.Bays.Single(b => b.Launch.Position.X < 0f).Id;
            var nearBow = new Vector3(700f, 0f, 60f);
            Assert.That(bays.ChooseLanding(nearBow, 50f, SizeClass.Large, false), Is.EqualTo(bow));

            for (var ship = 0; ship < 20; ship++)
            {
                bays.ReserveLanding(bow, ship, SizeClass.Large); // 20 x 3 s through one Large slot
            }

            Assert.That(bays.ChooseLanding(nearBow, 50f, SizeClass.Large, false), Is.EqualTo(stern));
        }

        [Test]
        public void Cancel_FreesTheShipInEveryPhase()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            bays.RequestLaunch(bow, 0, SizeClass.Large);
            Run(bays, Dt);                                   // 0 takes the Large slot: launching
            bays.RequestLaunch(bow, 1, SizeClass.Large);     // waits in the launch queue
            bays.ReserveLanding(bow, 2, SizeClass.Small);    // inbound
            bays.ReserveLanding(bow, 3, SizeClass.Large);
            bays.ArriveLanding(3);                           // in line
            Run(bays, Dt);
            Assert.That(bays.IsLaunching(0) && bays.IsWaitingToLaunch(1) && bays.LineIndex(3) == 0, Is.True);

            foreach (var ship in new[] { 0, 1, 2, 3 })
            {
                bays.Cancel(ship);
                Assert.That(bays.BayOf(ship), Is.EqualTo(-1), "ship " + ship);
            }

            // The freed Large slot serves a new ship at once, and the cancelled ones never finish.
            bays.RequestLaunch(bow, 4, SizeClass.Large);
            var events = Run(bays, 3.2f);
            Assert.That(events.Launched.Select(e => e.Ship), Is.EqualTo(new[] { 4 }));
            Assert.That(events.Landed, Is.Empty);
        }

        [Test]
        public void Misuse_IsRefused()
        {
            var (_, bays) = Setup();
            var bow = Bow(bays);
            bays.RequestLaunch(bow, 0, SizeClass.Small);
            Assert.Throws<System.InvalidOperationException>(() => bays.ReserveLanding(bow, 0, SizeClass.Small), "already at a bay");
            Assert.Throws<System.InvalidOperationException>(() => bays.ArriveLanding(1), "no reservation");
            Assert.Throws<System.ArgumentOutOfRangeException>(() => bays.ChooseLanding(Vector3.Zero, 0f, SizeClass.Small, false));
        }

        [Test]
        public void RemovedBay_ReleasesShipsInsideAndOutside()
        {
            var (tree, bays) = Setup(launchBay: true);
            var launch = bays.Bays.Single(b => b.Def.Class == BayClass.MilitaryUtility).Id;
            bays.RequestLaunch(launch, 1, SizeClass.Medium);
            bays.ReserveLanding(launch, 2, SizeClass.Medium);
            bays.ArriveLanding(2);
            bays.ReserveLanding(launch, 3, SizeClass.Medium);

            tree.Detach(tree.Bays().Single(b => b.Id == launch).Node);
            var outside = new List<int>();
            var inside = new List<int>();
            bays.Sync(tree, outside, inside);

            Assert.That(inside, Is.EqualTo(new[] { 1 }));
            Assert.That(outside, Is.EquivalentTo(new[] { 2, 3 }));
            Assert.That(bays.Exists(launch), Is.False);
            Assert.That(bays.BayOf(1), Is.EqualTo(-1));
        }
    }
}
