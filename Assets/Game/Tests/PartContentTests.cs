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
        public void WeaponParts_HaveTheStudyNumbers_AndOtherPartsNone()
        {
            var parts = LoadCatalog().Parts.Select(PartConverter.ToSim).ToDictionary(p => p.Id);
            var turret = parts["light-turret"].Weapon;
            var cannon = parts["heavy-cannon"].Weapon;
            Assert.That((turret.Damage, turret.ShotsPerSecond, turret.Range, turret.ShotSpeed), Is.EqualTo((15f, 1.5f, 900f, 700f)));
            Assert.That((cannon.Damage, cannon.ShotsPerSecond, cannon.Range, cannon.ShotSpeed), Is.EqualTo((120f, 0.25f, 1500f, 400f)));
            Assert.That(parts.Values.Where(p => p.Kind != PartKind.Weapon).Select(p => p.Weapon), Has.All.Null);
        }

        [Test]
        public void Catalog_HoldsTheBaseHullAndItsParts()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            var parts = catalog.Parts.Select(PartConverter.ToSim).ToArray();

            int Count(SlotKind kind, SizeClass size) => hull.Slots.Count(s => s.Kind == kind && s.Size == size);
            Assert.That(Count(SlotKind.Part, SizeClass.Medium), Is.EqualTo(8));
            Assert.That(Count(SlotKind.Hybrid, SizeClass.Large), Is.EqualTo(4), "two on top, two on the bottom");
            Assert.That(Count(SlotKind.Utility, SizeClass.Small), Is.EqualTo(2));
            Assert.That(Count(SlotKind.Hardpoint, SizeClass.Small), Is.EqualTo(2));
            Assert.That(hull.Slots.Count, Is.EqualTo(16));
            Assert.That(parts.Select(p => p.Id), Is.EquivalentTo(new[]
            {
                "hab-module", "dock-arm", "light-turret", "heavy-cannon", "sensor-mast",
                "drop-off-bay", "fuel-depot", "maintenance-dock", "launch-bay", "fighter-factory", "utility-factory", "frigate-factory",
            }));
        }

        [Test]
        public void Factories_BuildTheirClasses_AndTheHullCarriesSixDrones()
        {
            var catalog = LoadCatalog();
            PartDef Part(string id) => PartConverter.ToSim(catalog.Parts.Single(p => p.id == id));

            var fighter = Part("fighter-factory");
            var utility = Part("utility-factory");

            Assert.That(fighter.Factory.Builds, Is.EqualTo(new[] { ShipRole.Fighter }));
            Assert.That(utility.Factory.Builds, Is.EqualTo(new[] { ShipRole.Miner, ShipRole.Tanker }));
            Assert.That((fighter.Size, utility.Size), Is.EqualTo((SizeClass.Medium, SizeClass.Medium)));
            Assert.That(Part("hab-module").Factory, Is.Null);
            var habSides = Part("hab-module").Slots.Where(s => s.Name == "Left" || s.Name == "Right").ToArray();
            Assert.That(habSides.Select(s => (s.Kind, s.Size)), Is.EqualTo(new[] { (SlotKind.Hardpoint, SizeClass.Small), (SlotKind.Hardpoint, SizeClass.Small) }),
                "the hab's side slots take a Light Turret");
            var frigate = Part("frigate-factory");
            Assert.That(frigate.Size, Is.EqualTo(SizeClass.Large));
            Assert.That(frigate.Factory.Builds, Is.EqualTo(new[] { ShipRole.Frigate }));
            Assert.That((frigate.Facility.Type, frigate.Facility.Berths), Is.EqualTo((FacilityType.Platform, 1)));
            Assert.That(PartConverter.ToSim(catalog.Hull).ConstructionDrones, Is.EqualTo(6));
        }

        [Test]
        public void Bays_CarryTheAgreedNumbers()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            PartDef Part(string id) => PartConverter.ToSim(catalog.Parts.Single(p => p.id == id));
            var s = SizeClass.Small;
            var m = SizeClass.Medium;
            var l = SizeClass.Large;

            Assert.That(hull.Bays.Count, Is.EqualTo(2), "bow and stern");
            foreach (var bay in hull.Bays)
            {
                Assert.That(bay.Class, Is.EqualTo(BayClass.Civilian));
                Assert.That(bay.Slots, Is.EqualTo(new[] { s, s, l }));
            }

            Assert.That(Part("dock-arm").Bays.Single().Class, Is.EqualTo(BayClass.Civilian));
            Assert.That(Part("dock-arm").Bays.Single().Slots, Is.EqualTo(new[] { m, m }));
            Assert.That(Part("hab-module").Bays.Single().Class, Is.EqualTo(BayClass.Civilian));
            Assert.That(Part("hab-module").Bays.Single().Slots, Is.EqualTo(new[] { s, s }));

            var launch = Part("launch-bay");
            Assert.That(launch.Kind, Is.EqualTo(PartKind.Part));
            Assert.That(launch.Size, Is.EqualTo(SizeClass.Medium));
            Assert.That(launch.Bays.Single().Class, Is.EqualTo(BayClass.MilitaryUtility));
            Assert.That(launch.Bays.Single().Slots, Is.EqualTo(new[] { m, m }));
            Assert.That(catalog.Parts.Where(p => p.id != "dock-arm" && p.id != "hab-module" && p.id != "launch-bay")
                .Select(PartConverter.ToSim).SelectMany(p => p.Bays), Is.Empty);
        }

        [Test]
        public void EveryBay_IsSquareToItsBoxes_AndItsTunnelEndsInsideThem()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            var owners = new[] { (hull.Name, hull.Bays, hull.Boxes) }
                .Concat(catalog.Parts.Select(PartConverter.ToSim).Select(p => (p.Name, p.Bays, p.Boxes)));
            foreach (var (name, bays, boxes) in owners)
            {
                foreach (var bay in bays)
                {
                    var outward = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, bay.Launch.Rotation);
                    var end = bay.Launch.Position - outward * bay.TunnelDepth;
                    var holder = boxes.FirstOrDefault(b => Inside(b, end));
                    Assert.That(holder, Is.Not.Null, $"{name}: the tunnel ends inside its own boxes");
                    var local = System.Numerics.Vector3.Transform(outward, System.Numerics.Quaternion.Conjugate(holder.Rotation));
                    var square = new[] { local.X, local.Y, local.Z }.Max(System.Math.Abs);
                    Assert.That(square, Is.EqualTo(1f).Within(1e-4f), $"{name}: the bay is square to its box");
                }
            }
        }

        [Test]
        public void Doors_HullFour_HabModuleTwo_DockArmOne_EachOnAFaceOfItsBoxes()
        {
            var catalog = LoadCatalog();
            var hull = PartConverter.ToSim(catalog.Hull);
            var parts = catalog.Parts.Select(PartConverter.ToSim).ToDictionary(p => p.Id);
            Assert.That(hull.Doors.Count, Is.EqualTo(4));
            Assert.That(parts["hab-module"].Doors.Count, Is.EqualTo(2));
            Assert.That(parts["dock-arm"].Doors.Count, Is.EqualTo(1));
            Assert.That(parts.Values.Where(p => p.Id != "hab-module" && p.Id != "dock-arm").SelectMany(p => p.Doors), Is.Empty);

            var owners = new[] { (hull.Name, hull.Doors, hull.Boxes) }.Concat(parts.Values.Select(p => (p.Name, p.Doors, p.Boxes)));
            foreach (var (name, doors, boxes) in owners)
            {
                foreach (var door in doors)
                {
                    var outward = SimVector3.Transform(SimVector3.UnitZ, door.Pose.Rotation);
                    var inside = door.Pose.Position - outward * DoorDef.Depth;
                    var outside = door.Pose.Position + outward * 1f;
                    var holder = boxes.FirstOrDefault(b => Inside(b, inside));
                    Assert.That(holder, Is.Not.Null, $"{name}: the door's tunnel ends inside its own boxes");
                    Assert.That(boxes.Any(b => Inside(b, outside)), Is.False, $"{name}: the door opens to the outside");
                    var local = SimVector3.Transform(outward, System.Numerics.Quaternion.Conjugate(holder.Rotation));
                    Assert.That(new[] { local.X, local.Y, local.Z }.Max(System.Math.Abs), Is.EqualTo(1f).Within(1e-4f),
                        $"{name}: the door is square to its box");
                }
            }
        }

        private static bool Inside(BoxDef box, System.Numerics.Vector3 point)
        {
            var local = System.Numerics.Vector3.Transform(point - box.Center, System.Numerics.Quaternion.Conjugate(box.Rotation));
            return System.Math.Abs(local.X) < box.HalfExtents.X && System.Math.Abs(local.Y) < box.HalfExtents.Y
                && System.Math.Abs(local.Z) < box.HalfExtents.Z;
        }

        [Test]
        public void HullBays_FaceOutOfTheBowAndStern()
        {
            var hull = PartConverter.ToSim(LoadCatalog().Hull);
            foreach (var bay in hull.Bays)
            {
                var facing = SimVector3.Transform(SimVector3.UnitZ, bay.Launch.Rotation);
                var outward = bay.Launch.Position.X > 0f ? SimVector3.UnitX : -SimVector3.UnitX;
                Assert.That(SimVector3.Distance(facing, outward), Is.LessThan(1e-4f));
                Assert.That(System.MathF.Abs(bay.Launch.Position.X), Is.EqualTo(500f), "on the hull's end face");
            }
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
            foreach (var id in new[] { "drop-off-bay", "fuel-depot", "maintenance-dock", "launch-bay" })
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
            Assert.That(config.SmallShare, Is.EqualTo(0.6f));
            Assert.That(config.MediumShare, Is.EqualTo(0.3f));
            Assert.That(config.RestMinSeconds, Is.EqualTo(30f));
            Assert.That(config.RestMaxSeconds, Is.EqualTo(120f));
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
                var outward = slot.Pose.Position.Y > 0f ? SimVector3.UnitY : -SimVector3.UnitY;
                Assert.That(SimVector3.Distance(facing, outward), Is.LessThan(1e-4f), slot.Name + " faces away from the hull");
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
