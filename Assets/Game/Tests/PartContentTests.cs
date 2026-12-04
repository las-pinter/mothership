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
        public void Catalog_HoldsTheBaseHullAndSixParts()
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
            }));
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
