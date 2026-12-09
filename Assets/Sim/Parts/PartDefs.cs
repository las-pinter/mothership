using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A snap point on a hull or part, in its owner's space.</summary>
    public sealed class SlotDef
    {
        public SlotDef(string name, Pose pose, SlotKind kind, SizeClass size)
        {
            Name = name;
            Pose = pose;
            Kind = kind;
            Size = size;
        }

        public string Name { get; }
        public Pose Pose { get; }
        public SlotKind Kind { get; }
        public SizeClass Size { get; }
    }

    /// <summary>A collision box in its owner's space.</summary>
    public sealed class BoxDef
    {
        public BoxDef(Vector3 center, Vector3 halfExtents, Quaternion rotation)
        {
            Center = center;
            HalfExtents = halfExtents;
            Rotation = rotation;
        }

        public Vector3 Center { get; }
        public Vector3 HalfExtents { get; }
        public Quaternion Rotation { get; }
    }

    /// <summary>A part that attaches at a slot. Its local origin is the mount point; it grows along +Z.</summary>
    public sealed class PartDef
    {
        public PartDef(string id, string name, PartKind kind, SizeClass size, IReadOnlyList<SlotDef> slots, IReadOnlyList<BoxDef> boxes,
            FacilityDef facility = null, IReadOnlyList<BayDef> bays = null, float workAmount = 0f, FactoryDef factory = null, WeaponDef weapon = null,
            IReadOnlyList<DoorDef> doors = null)
        {
            if (!(workAmount >= 0f) || float.IsInfinity(workAmount))
            {
                throw new ArgumentException("Work amount must be finite and not negative.", nameof(workAmount));
            }

            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name;
            Kind = kind;
            Size = size;
            Slots = slots ?? Array.Empty<SlotDef>();
            Boxes = boxes ?? Array.Empty<BoxDef>();
            Facility = facility;
            Bays = CheckBays(bays);
            Doors = DoorDef.Check(doors);
            WorkAmount = workAmount > 0f ? workAmount : DefaultWork(size);
            Factory = factory;
            Weapon = weapon;
        }

        public string Id { get; }
        public string Name { get; }
        public PartKind Kind { get; }
        public SizeClass Size { get; }
        public IReadOnlyList<SlotDef> Slots { get; }
        public IReadOnlyList<BoxDef> Boxes { get; }

        /// <summary>The facility this part provides, or null.</summary>
        public FacilityDef Facility { get; }

        public IReadOnlyList<BayDef> Bays { get; }

        /// <summary>Civilian doors (M6b) on this part.</summary>
        public IReadOnlyList<DoorDef> Doors { get; }

        /// <summary>The weapon this part fires (a turret or cannon), or null.</summary>
        public WeaponDef Weapon { get; }

        /// <summary>The factory this part provides, or null.</summary>
        public FactoryDef Factory { get; }

        /// <summary>Drone-seconds of work a construction site of this part needs.</summary>
        public float WorkAmount { get; }

        /// <summary>The work amount when the data gives none: S 10, M 30, L 60 drone-seconds.</summary>
        public static float DefaultWork(SizeClass size) => size switch
        {
            SizeClass.Small => 10f,
            SizeClass.Medium => 30f,
            _ => 60f,
        };

        internal static IReadOnlyList<BayDef> CheckBays(IReadOnlyList<BayDef> bays)
        {
            bays = bays ?? Array.Empty<BayDef>();
            if (bays.Count > InstalledBay.MaxBaysPerNode)
            {
                throw new ArgumentException($"At most {InstalledBay.MaxBaysPerNode} bays per hull or part.", nameof(bays));
            }

            return bays;
        }
    }

    /// <summary>The base of a ship: faction, class, its own slots and boxes.</summary>
    public sealed class HullDef
    {
        public HullDef(string id, string name, string faction, string shipClass, IReadOnlyList<SlotDef> slots, IReadOnlyList<BoxDef> boxes,
            IReadOnlyList<BayDef> bays = null, int constructionDrones = 0, IReadOnlyList<DoorDef> doors = null)
        {
            if (constructionDrones < 0)
            {
                throw new ArgumentException("Drone count must not be negative.", nameof(constructionDrones));
            }

            ConstructionDrones = constructionDrones;
            Bays = PartDef.CheckBays(bays);
            Doors = DoorDef.Check(doors);
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name;
            Faction = faction;
            ShipClass = shipClass;
            Slots = slots ?? Array.Empty<SlotDef>();
            Boxes = boxes ?? Array.Empty<BoxDef>();
        }

        public string Id { get; }
        public string Name { get; }
        public string Faction { get; }
        public string ShipClass { get; }
        public IReadOnlyList<SlotDef> Slots { get; }
        public IReadOnlyList<BoxDef> Boxes { get; }
        public IReadOnlyList<BayDef> Bays { get; }

        /// <summary>Civilian doors (M6b) on the hull.</summary>
        public IReadOnlyList<DoorDef> Doors { get; }

        /// <summary>Construction drones the hull carries; they build the ship's construction sites.</summary>
        public int ConstructionDrones { get; }
    }
}
