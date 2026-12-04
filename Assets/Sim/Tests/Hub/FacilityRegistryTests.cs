using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class FacilityRegistryTests
    {
        private const float Dt = 1f / 30f;
        private const int Starboard = 0;
        private const int Port = 1;

        private static (ShipTree Tree, FacilityRegistry Registry) Setup(params (int Slot, PartDef Part)[] parts)
        {
            var tree = new ShipTree(TestShapes.Hull());
            foreach (var (slot, part) in parts)
            {
                tree.Attach(ShipTree.HullNode, slot, part, out _);
            }

            var registry = new FacilityRegistry(100);
            registry.Sync(tree, new List<int>());
            return (tree, registry);
        }

        private static List<(int Ship, int Node)> Run(FacilityRegistry registry, float seconds)
        {
            var finished = new List<(int Ship, int Node)>();
            for (var t = 0f; t < seconds; t += Dt)
            {
                registry.Step(Dt, finished);
            }

            return finished;
        }

        [Test]
        public void Berths_NeverExceedCapacity_ExtraShipsQueue()
        {
            var (_, registry) = Setup((Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 2, service: 4f)));
            var node = registry.Facilities.Single().Node;
            for (var ship = 0; ship < 3; ship++)
            {
                registry.Reserve(node, ship);
                registry.Arrive(ship);
            }

            Assert.That(registry.BerthedCount(node), Is.EqualTo(2));
            Assert.That(registry.QueueIndex(2), Is.EqualTo(0));
            Assert.That(registry.IsBerthed(2), Is.False);

            var finished = Run(registry, 4.1f);
            Assert.That(finished.Select(f => f.Ship), Is.EquivalentTo(new[] { 0, 1 }));
            Assert.That(registry.IsBerthed(2), Is.True);
        }

        [Test]
        public void Queue_IsFirstComeFirstServed()
        {
            var (_, registry) = Setup((Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.Refuel, berths: 1, service: 1f)));
            var node = registry.Facilities.Single().Node;
            foreach (var ship in new[] { 7, 3, 9, 1 })
            {
                registry.Reserve(node, ship);
                registry.Arrive(ship);
            }

            var finished = Run(registry, 4.2f);
            Assert.That(finished.Select(f => f.Ship), Is.EqualTo(new[] { 7, 3, 9, 1 }));
            Assert.That(finished.All(f => f.Node == node));
        }

        [Test]
        public void Choose_TakesTheShortestExpectedWait()
        {
            var (_, registry) = Setup(
                (Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 1, service: 10f)),
                (Port, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 1, service: 10f)));
            var starboard = registry.Facilities.Single(f => f.Berth.Position.X > 0f).Node;
            var port = registry.Facilities.Single(f => f.Berth.Position.X < 0f).Node;
            var nearStarboard = new Vector3(700f, 0f, 0f);

            Assert.That(registry.Choose(FacilityType.DropOff, nearStarboard, 50f), Is.EqualTo(starboard), "empty: nearest wins");

            // Five ships for starboard: 50 s of waiting beats the 1,320 m / 50 m/s = 26 s detour.
            for (var ship = 0; ship < 5; ship++)
            {
                registry.Reserve(starboard, ship);
            }

            Assert.That(registry.Choose(FacilityType.DropOff, nearStarboard, 50f), Is.EqualTo(port));
            Assert.That(registry.Choose(FacilityType.Dock, nearStarboard, 50f), Is.EqualTo(-1), "no dock built");
        }

        [Test]
        public void RemovedFacility_ReleasesEveryShipTiedToIt()
        {
            var (tree, registry) = Setup((Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 1, service: 5f)));
            var node = registry.Facilities.Single().Node;
            registry.Reserve(node, 1);
            registry.Arrive(1);       // berthed
            registry.Reserve(node, 2);
            registry.Arrive(2);       // queued
            registry.Reserve(node, 3); // inbound

            tree.Detach(node);
            var released = new List<int>();
            registry.Sync(tree, released);

            Assert.That(released, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(registry.Exists(node), Is.False);
            Assert.That(registry.FacilityOf(1), Is.EqualTo(-1));
            Assert.That(Run(registry, 6f), Is.Empty);
        }

        [Test]
        public void SurvivingFacilities_KeepTheirShipsAcrossASync()
        {
            var (tree, registry) = Setup((Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock, berths: 1, service: 5f)));
            var node = registry.Facilities.Single().Node;
            registry.Reserve(node, 4);
            registry.Arrive(4);

            tree.Attach(ShipTree.HullNode, Port, ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock), out _);
            var released = new List<int>();
            registry.Sync(tree, released);

            Assert.That(released, Is.Empty);
            Assert.That(registry.IsBerthed(4), Is.True);
            Assert.That(registry.Facilities.Count, Is.EqualTo(2));
        }

        [Test]
        public void JobRoom_SumsOverFacilitiesOfAType()
        {
            var (_, registry) = Setup(
                (Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, jobRoom: 20)),
                (Port, ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, jobRoom: 20)));
            Assert.That(registry.JobRoom(FacilityType.DropOff), Is.EqualTo(40));
            Assert.That(registry.JobRoom(FacilityType.Dock), Is.EqualTo(0));
        }

        [Test]
        public void Cancel_FreesTheBerthForTheNextInLine()
        {
            var (_, registry) = Setup((Starboard, ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock, berths: 1, service: 5f)));
            var node = registry.Facilities.Single().Node;
            registry.Reserve(node, 1);
            registry.Arrive(1);
            registry.Reserve(node, 2);
            registry.Arrive(2);

            registry.Cancel(1);
            Run(registry, Dt);
            Assert.That(registry.IsBerthed(2), Is.True);
            Assert.That(registry.FacilityOf(1), Is.EqualTo(-1));
        }
    }
}
