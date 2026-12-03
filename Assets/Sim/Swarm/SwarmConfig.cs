using System;

namespace Mothership.Sim
{
    /// <summary>
    /// Plain-data settings for the civilian swarm. Distances in metres, speeds in metres per second.
    /// The mothership sits at the origin; Y is up; the play space is a thin slab |Y| &lt;= HeightBand.
    /// </summary>
    public sealed class SwarmConfig
    {
        public ulong Seed = 1;
        public int TickRate = 30;

        public int ShipCount = 2000;
        public float TripShare = 0.2f;

        public float HullRadius = 600f;
        public float HeightBand = 500f;

        public int LaneCount = 8;
        public int LaneSegments = 64;
        public float LaneMinRadius = 1500f;
        public float LaneMaxRadius = 4500f;
        public float LaneMaxHeight = 400f;
        public float MinGap = 40f;

        public float TripMinRadius = 1200f;
        public float TripMaxRadius = 5000f;

        public float MinSpeed = 40f;
        public float MaxSpeed = 80f;
        public float MinShipSize = 10f;
        public float MaxShipSize = 30f;

        public float StepSeconds => 1f / TickRate;

        /// <summary>Throws ArgumentException when the settings cannot describe a working swarm.</summary>
        public void Validate()
        {
            Require(TickRate > 0, "TickRate must be positive.");
            Require(ShipCount >= 0, "ShipCount must not be negative.");
            Require(TripShare >= 0f && TripShare <= 1f, "TripShare must be within 0..1.");
            Require(HullRadius > 0f && HeightBand > 0f, "HullRadius and HeightBand must be positive.");
            Require(LaneCount > 0 || TripShare >= 1f || ShipCount == 0, "Lane ships need at least one lane.");
            Require(LaneSegments >= 3, "LaneSegments must be at least 3.");
            Require(LaneMinRadius > HullRadius && LaneMinRadius <= LaneMaxRadius,
                "Lane radii must lie outside the hull, with LaneMinRadius <= LaneMaxRadius.");
            Require(LaneMaxHeight >= 0f && LaneMaxHeight <= HeightBand, "LaneMaxHeight must lie within the height band.");
            Require(MinGap > 0f, "MinGap must be positive.");
            Require(TripMinRadius > HullRadius && TripMinRadius <= TripMaxRadius,
                "Trip radii must lie outside the hull, with TripMinRadius <= TripMaxRadius.");
            Require(MinSpeed > 0f && MinSpeed <= MaxSpeed, "Speeds must be positive, with MinSpeed <= MaxSpeed.");
            Require(MinShipSize > 0f && MinShipSize <= MaxShipSize, "Ship sizes must be positive, with MinShipSize <= MaxShipSize.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new ArgumentException(message);
            }
        }
    }
}
