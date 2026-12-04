using System.Linq;
using Mothership.Game.Parts;
using Mothership.Sim;
using NUnit.Framework;
using SimVector3 = System.Numerics.Vector3;

namespace Mothership.Game.Tests
{
    public class PartContentTests
    {
        private const string CatalogPath = "Assets/Game/Content/PartCatalog.asset";

        private static PartCatalog LoadCatalog()
        {
#if UNITY_EDITOR
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<PartCatalog>(CatalogPath);
            Assert.That(catalog, Is.Not.Null, CatalogPath);
            return catalog;
#else
            Assert.Ignore("needs the editor asset database");
            return null;
#endif
        }

        [Test]
        public void Catalog_HoldsTheBaseHullAndNineParts()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            var parts = catalog.Parts.Select(PartConverter.ToSim).ToArray();

            int Count(SlotKind kind, SizeClass size) => hull.Slots.Count(s => s.Kind == kind && s.Size == size);
            Assert.That(Count(SlotKind.Part, SizeClass.Medium), Is.EqualTo(4));
            Assert.That(Count(SlotKind.Hybrid, SizeClass.Large), Is.EqualTo(2));
            Assert.That(Count(SlotKind.Utility, SizeClass.Small), Is.EqualTo(2));
            Assert.That(Count(SlotKind.Weapon, SizeClass.Small), Is.EqualTo(2));
            Assert.That(hull.Slots.Count, Is.EqualTo(10));
            Assert.That(parts.Select(p => p.Id), Is.EquivalentTo(new[]
            {
                "connector-strut", "hab-module", "dock-arm", "light-turret", "heavy-cannon", "sensor-mast",
                "drop-off-bay", "fuel-depot", "maintenance-dock",
            }));
        }

        [TestCase("dock-arm", FacilityType.Dock, 4, 5f, 12, 0)]
        [TestCase("drop-off-bay", FacilityType.DropOff, 4, 4f, 20, 0)]
        [TestCase("fuel-depot", FacilityType.Refuel, 3, 6f, 0, 0)]
        [TestCase("maintenance-dock", FacilityType.Maintenance, 1, 5f, 0, 3)]
        public void Facilities_CarryTheAgreedNumbers(string id, FacilityType type, int berths, float service, int jobRoom, int maintenanceShips)
        {
            var part = PartConverter.ToSim(LoadCatalog().Parts.Single(p => p.id == id));
            Assert.That(part.Facility, Is.Not.Null, id);
            Assert.That(part.Facility.Type, Is.EqualTo(type));
            Assert.That(part.Facility.Berths, Is.EqualTo(berths));
            Assert.That(part.Facility.ServiceSeconds, Is.EqualTo(service));
            Assert.That(part.Facility.JobRoom, Is.EqualTo(jobRoom));
            Assert.That(part.Facility.MaintenanceShips, Is.EqualTo(maintenanceShips));
        }

        [Test]
        public void FacilityParts_FitTheHullsMediumSlots()
        {
            var catalog = LoadCatalog();
            foreach (var id in new[] { "drop-off-bay", "fuel-depot", "maintenance-dock" })
            {
                var part = PartConverter.ToSim(catalog.Parts.Single(p => p.id == id));
                Assert.That(part.Kind, Is.EqualTo(PartKind.Part));
                Assert.That(part.Size, Is.EqualTo(SizeClass.Medium));
            }
        }

        [Test]
        public void HubSettings_ConvertToAValidConfig()
        {
#if UNITY_EDITOR
            var settings = UnityEditor.AssetDatabase.LoadAssetAtPath<HubSettings>("Assets/Game/Content/HubSettings.asset");
            Assert.That(settings, Is.Not.Null);
            var config = settings.ToSim();
            Assert.DoesNotThrow(config.Validate);
            Assert.That(config.StartCivilians, Is.EqualTo(100));
            Assert.That(config.MaxCivilians, Is.EqualTo(2000));
            Assert.That(config.FuelSeconds, Is.EqualTo(240f));
            Assert.That(config.FieldMinRadius, Is.EqualTo(2000f));
            Assert.That(config.FieldMaxRadius, Is.EqualTo(4000f));
#else
            Assert.Ignore("needs the editor asset database");
#endif
        }

        [Test]
        public void Converter_KeepsTheSlotFacing()
        {
            var hull = PartConverter.ToSim(LoadCatalog().Hull);
            foreach (var slot in hull.Slots.Where(s => s.Kind == SlotKind.Hybrid))
            {
                var facing = SimVector3.Transform(SimVector3.UnitZ, slot.Pose.Rotation);
                Assert.That(SimVector3.Distance(facing, SimVector3.UnitY), Is.LessThan(1e-4f), slot.Name + " faces up");
            }
        }

        [Test]
        public void EveryPart_AttachesOnAnEmptyHull_DirectlyOrOnAnotherPart()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            var parts = catalog.Parts.Select(PartConverter.ToSim).ToArray();

            foreach (var part in parts)
            {
                Assert.That(CanPlace(hull, parts, part), Is.True, part.Id);
            }
        }

        [Test]
        public void GreedyBuild_FillsManySlotsWithoutErrors()
        {
            var catalog = LoadCatalog();
            var tree = new ShipTree(PartConverter.ToSim(catalog.Hull));
            var parts = catalog.Parts.Select(PartConverter.ToSim).ToArray();

            for (var round = 0; round < 3; round++)
            {
                foreach (var (node, slot) in tree.FreeSlots())
                {
                    foreach (var part in parts)
                    {
                        if (tree.Attach(node, slot, part, out _) == AttachResult.Ok)
                        {
                            break;
                        }
                    }
                }
            }

            Assert.That(tree.NodeIds.Count, Is.GreaterThanOrEqualTo(15), "the content leaves room to build");
        }

        private static bool CanPlace(HullDef hull, PartDef[] parts, PartDef part)
        {
            var empty = new ShipTree(hull);
            if (empty.FreeSlots().Any(s => empty.CanAttach(s.Node, s.Slot, part) == AttachResult.Ok))
            {
                return true;
            }

            foreach (var carrier in parts)
            {
                foreach (var (node, slot) in empty.FreeSlots())
                {
                    var tree = new ShipTree(hull);
                    if (tree.Attach(node, slot, carrier, out var id) != AttachResult.Ok)
                    {
                        continue;
                    }

                    for (var s = 0; s < tree.SlotsOf(id).Count; s++)
                    {
                        if (tree.CanAttach(id, s, part) == AttachResult.Ok)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
