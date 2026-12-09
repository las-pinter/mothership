using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A civilian door (M6b): a pass-through opening in a hull or part box. Civilians fly in, stop inside
    /// for a while and come out of a door again; nobody launches or lands here. The pose is in its owner's space;
    /// its +Z points out of the ship.</summary>
    public sealed class DoorDef
    {
        public const int MaxDoorsPerNode = 8;

        /// <summary>The opening, sized for a Large civilian (16 m long).</summary>
        public const float Width = 20f;

        public const float Height = 10f;

        /// <summary>How far the dark tunnel behind the opening reaches into the box.</summary>
        public const float Depth = 20f;

        public DoorDef(Pose pose)
        {
            Pose = pose;
        }

        public Pose Pose { get; }

        internal static IReadOnlyList<DoorDef> Check(IReadOnlyList<DoorDef> doors)
        {
            doors = doors ?? Array.Empty<DoorDef>();
            if (doors.Count > MaxDoorsPerNode)
            {
                throw new ArgumentException($"At most {MaxDoorsPerNode} doors per hull or part.", nameof(doors));
            }

            return doors;
        }
    }

    /// <summary>A door of a built hull or part, with its pose in ship space.</summary>
    public readonly struct InstalledDoor
    {
        public InstalledDoor(int node, int index, Pose pose)
        {
            Node = node;
            Index = index;
            Pose = pose;
        }

        public int Id => Node * DoorDef.MaxDoorsPerNode + Index;
        public int Node { get; }
        public int Index { get; }
        public Pose Pose { get; }

        /// <summary>The direction out of the opening.</summary>
        public Vector3 Outward => Vector3.Transform(Vector3.UnitZ, Pose.Rotation);
    }
}
