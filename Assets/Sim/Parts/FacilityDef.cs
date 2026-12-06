using System;

namespace Mothership.Sim
{
    public enum FacilityType
    {
        Dock,
        DropOff,
        Refuel,
        Maintenance,

        /// <summary>An open landing platform on a factory for ships too big for a bay; only they use it.</summary>
        Platform,
    }

    /// <summary>A service a part provides to autonomous ships. The berth point is in the part's own space.</summary>
    public sealed class FacilityDef
    {
        public FacilityDef(FacilityType type, int berths, float serviceSeconds, int jobRoom, int maintenanceShips, Pose berthPoint)
        {
            if (berths < 1)
            {
                throw new ArgumentException("A facility needs at least one berth.", nameof(berths));
            }

            if (serviceSeconds < 0f)
            {
                throw new ArgumentException("Service time must not be negative.", nameof(serviceSeconds));
            }

            if (jobRoom < 0 || maintenanceShips < 0)
            {
                throw new ArgumentException("Job room and maintenance ships must not be negative.");
            }

            if (type == FacilityType.Maintenance && maintenanceShips < 1)
            {
                throw new ArgumentException("A maintenance dock needs at least one maintenance ship.", nameof(maintenanceShips));
            }

            Type = type;
            Berths = berths;
            ServiceSeconds = serviceSeconds;
            JobRoom = jobRoom;
            MaintenanceShips = maintenanceShips;
            BerthPoint = berthPoint;
        }

        public FacilityType Type { get; }

        /// <summary>Ships served at the same time.</summary>
        public int Berths { get; }

        /// <summary>Time a ship spends in a berth: stay, unload, refuel, or on-site refuel for maintenance.</summary>
        public float ServiceSeconds { get; }

        /// <summary>How many job ships this facility makes room for (shuttles for a dock, miners for a drop-off).</summary>
        public int JobRoom { get; }

        /// <summary>Maintenance ships housed here (maintenance docks only).</summary>
        public int MaintenanceShips { get; }

        public Pose BerthPoint { get; }
    }

    /// <summary>A facility installed in a ship tree, with its berth in ship space.</summary>
    public readonly struct InstalledFacility
    {
        public InstalledFacility(int node, FacilityDef def, Pose berth)
        {
            Node = node;
            Def = def;
            Berth = berth;
        }

        public int Node { get; }
        public FacilityDef Def { get; }
        public Pose Berth { get; }
    }
}
