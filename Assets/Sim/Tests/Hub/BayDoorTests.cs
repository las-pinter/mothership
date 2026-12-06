using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    public class BayDoorTests
    {
        private const float Dt = 1f / 30f;

        private static (BayRegistry Bays, int Bow) Setup()
        {
            var tree = new ShipTree(ShipTreeBayTests.HullWithBays());
            var bays = new BayRegistry(100);
            bays.Sync(tree, new List<int>(), new List<int>());
            return (bays, bays.Bays.First(b => b.Launch.Position.X > 0f).Id);
        }

        private static List<(int Ship, int Bay)> Run(BayRegistry bays, float seconds)
        {
            var launched = new List<(int Ship, int Bay)>();
            for (var i = 0; i < (int)System.Math.Round(seconds / Dt); i++)
            {
                bays.Step(Dt, launched, new List<(int Ship, int Bay)>());
            }

            return launched;
        }

        [TestCase(SizeClass.Small, 0.3f)]
        [TestCase(SizeClass.Medium, 0.6f)]
        [TestCase(SizeClass.Large, 3f)]
        public void SlotTime_BySize(SizeClass size, float seconds)
        {
            Assert.That(BayRegistry.SlotSeconds(size), Is.EqualTo(seconds));
        }

        [Test]
        public void UnknownBayOrFacility_ReadsAsClosedAndEmpty()
        {
            var (bays, _) = Setup();
            var facilities = new FacilityRegistry(10);

            var state = (bays.IsDoorOpen(999), bays.SlotsInUse(999), facilities.IsDoorOpen(999));

            Assert.That(state, Is.EqualTo((false, 0, false)), "a removed bay or facility must not throw");
        }

        [Test]
        public void SmallShips_StreamThroughAnOpenBay()
        {
            var (bays, bow) = Setup();
            for (var ship = 0; ship < 10; ship++)
            {
                bays.RequestLaunch(bow, ship, SizeClass.Small);
            }

            var launched = Run(bays, 1.5f);

            // Three slots (Small, Small, Large) at 0.3 s each: ten ships within about 1.2 s.
            Assert.That(launched.Count, Is.EqualTo(10));
        }

        [Test]
        public void Door_OpensForALaunch_StaysOpenForTheQueue_AndClosesASecondAfterTheLast()
        {
            var (bays, bow) = Setup();
            var closedAtStart = !bays.IsDoorOpen(bow);
            for (var ship = 0; ship < 6; ship++)
            {
                bays.RequestLaunch(bow, ship, SizeClass.Small);
            }

            Run(bays, Dt);
            var openAtOnce = bays.IsDoorOpen(bow);
            var steps = 0;
            var lastLaunchStep = -1;
            var openThroughout = true;
            var launched = new List<(int Ship, int Bay)>();
            while (steps < 30 * 5)
            {
                var before = launched.Count;
                bays.Step(Dt, launched, new List<(int Ship, int Bay)>());
                steps++;
                if (launched.Count > before)
                {
                    lastLaunchStep = steps;
                }

                if (launched.Count < 5)
                {
                    openThroughout &= bays.IsDoorOpen(bow);
                }

                if (!bays.IsDoorOpen(bow))
                {
                    break;
                }
            }

            Assert.That(closedAtStart, Is.True);
            Assert.That(openAtOnce, Is.True);
            Assert.That(openThroughout, Is.True);
            Assert.That((steps - lastLaunchStep) * Dt, Is.EqualTo(BayRegistry.DoorCloseSeconds).Within(2 * Dt));
        }

        [Test]
        public void FacilityDoor_IsOpenWhileAShipIsBerthed()
        {
            var (_, hub) = HubTestKit.Setup(Config(start: 20, allSmall: true), (Starboard, Dock(12)));
            var dock = hub.World.Tree.Facilities().Single().Node;
            var wasClosed = !hub.Facilities.IsDoorOpen(dock);
            var openWhileBerthed = true;
            var sawBerth = false;

            HubTestKit.Run(hub, 200f, h =>
            {
                if (h.Facilities.BerthedCount(dock) > 0)
                {
                    sawBerth = true;
                    openWhileBerthed &= h.Facilities.IsDoorOpen(dock);
                }
            });

            Assert.That(wasClosed, Is.True);
            Assert.That(sawBerth, Is.True);
            Assert.That(openWhileBerthed, Is.True);
        }
    }
}
