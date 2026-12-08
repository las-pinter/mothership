using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>Civilian bays are part of hulls and modules; military/utility bays are built as parts.
    /// Civilians may use both; military and utility ships only military/utility bays.</summary>
    public enum BayClass
    {
        Civilian,
        MilitaryUtility,
    }

    /// <summary>A launch bay: ships launch and land through its slots. Each slot takes ships up to its size.
    /// The launch pose is in its owner's space; its +Z points out of the ship.</summary>
    public sealed class BayDef
    {
        public BayDef(BayClass bayClass, IReadOnlyList<SizeClass> slots, Pose launch)
        {
            if (slots == null || slots.Count == 0)
            {
                throw new ArgumentException("A bay needs at least one slot.", nameof(slots));
            }

            Class = bayClass;
            Slots = new List<SizeClass>(slots).ToArray();
            Launch = launch;
        }

        public BayClass Class { get; }
        public IReadOnlyList<SizeClass> Slots { get; }
        public Pose Launch { get; }

        public static bool Allows(BayClass bayClass, bool utilityShip) => !utilityShip || bayClass == BayClass.MilitaryUtility;

        /// <summary>How far the bay's tunnel reaches in from the door: two lengths of the largest ship its slots take.</summary>
        public float TunnelDepth
        {
            get
            {
                var largest = SizeClass.Small;
                foreach (var size in Slots)
                {
                    largest = size > largest ? size : largest;
                }

                return 2f * Formation.ShipLength(largest);
            }
        }
    }

    /// <summary>A bay installed in a ship tree. Its id is stable while its part stays attached.</summary>
    public readonly struct InstalledBay
    {
        public const int MaxBaysPerNode = 8;

        public InstalledBay(int node, int index, BayDef def, Pose launch)
        {
            Node = node;
            Index = index;
            Def = def;
            Launch = launch;
        }

        public int Id => Node * MaxBaysPerNode + Index;
        public int Node { get; }
        public int Index { get; }
        public BayDef Def { get; }
        public Pose Launch { get; }
    }
}
