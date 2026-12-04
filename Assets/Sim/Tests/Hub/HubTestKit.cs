using System;
using System.Linq;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Shared setup for the hub tests: the test hull with a civilian bay at bow and stern;
    /// parts go on slots 0 (+X), 1 (-X), 2 (top) and the end of the part on slot 1.</summary>
    internal static class HubTestKit
    {
        public const int Starboard = 0;
        public const int Port = 1;
        public const int Top = 2;

        /// <summary>The end slot of the part on <see cref="Port"/>.</summary>
        public const int PortEnd = 100;

        public static HubConfig Config(int start = 100, int max = 2000, float fuelSeconds = 240f, bool allSmall = false)
        {
            var config = new HubConfig { StartCivilians = start, MaxCivilians = max, FuelSeconds = fuelSeconds };
            if (allSmall)
            {
                config.SmallShare = 1f;
                config.MediumShare = 0f;
            }

            return config;
        }

        public static PartDef DropOff(int room = 20) => ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 4, service: 4f, jobRoom: room);
        public static PartDef Dock(int room = 12) => ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock, berths: 4, service: 5f, jobRoom: room);
        public static PartDef Depot() => ShipTreeFacilityTests.FacilityBlock(FacilityType.Refuel, berths: 3, service: 6f, jobRoom: 0);
        public static PartDef Maintenance() => ShipTreeFacilityTests.FacilityBlock(FacilityType.Maintenance, berths: 1, service: 5f, jobRoom: 0, maintenanceShips: 3);
        public static PartDef LaunchBay() => ShipTreeBayTests.LaunchBayBlock();

        public static (ShipTree Tree, Mothership.Sim.Hub Hub) Setup(HubConfig config, params (int Slot, PartDef Part)[] parts)
        {
            return SetupOn(ShipTreeBayTests.HullWithBays(), config, parts);
        }

        public static (ShipTree Tree, Mothership.Sim.Hub Hub) SetupOn(HullDef hull, HubConfig config, params (int Slot, PartDef Part)[] parts)
        {
            var tree = new ShipTree(hull);
            var portNode = -1;
            foreach (var (slot, part) in parts)
            {
                var onPortEnd = slot == PortEnd;
                Assert.That(tree.Attach(onPortEnd ? portNode : ShipTree.HullNode, onPortEnd ? 0 : slot, part, out var node), Is.EqualTo(AttachResult.Ok));
                if (slot == Port)
                {
                    portNode = node;
                }
            }

            return (tree, new Mothership.Sim.Hub(config, tree));
        }

        public static void Run(Mothership.Sim.Hub hub, float seconds, Action<Mothership.Sim.Hub> eachTick = null)
        {
            var ticks = (int)(seconds * 30f);
            for (var i = 0; i < ticks; i++)
            {
                hub.Step();
                eachTick?.Invoke(hub);
            }
        }

        public static int[] Ships(Mothership.Sim.Hub hub, Func<int, bool> where) => Enumerable.Range(0, hub.Count).Where(where).ToArray();
    }
}
