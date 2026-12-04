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
            FacilityDef facility = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name;
            Kind = kind;
            Size = size;
            Slots = slots ?? Array.Empty<SlotDef>();
            Boxes = boxes ?? Array.Empty<BoxDef>();
            Facility = facility;
        }

        public string Id { get; }
        public string Name { get; }
        public PartKind Kind { get; }
        public SizeClass Size { get; }
        public IReadOnlyList<SlotDef> Slots { get; }
        public IReadOnlyList<BoxDef> Boxes { get; }

        /// <summary>The facility this part provides, or null.</summary>
        public FacilityDef Facility { get; }
    }

    /// <summary>The base of a ship: faction, class, its own slots and boxes.</summary>
    public sealed class HullDef
    {
        public HullDef(string id, string name, string faction, string shipClass, IReadOnlyList<SlotDef> slots, IReadOnlyList<BoxDef> boxes)
        {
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
    }
}
