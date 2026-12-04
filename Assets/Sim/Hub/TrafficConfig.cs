namespace Mothership.Sim
{
    /// <summary>Settings for background traffic: lanes as in the M1 swarm, plus trips between them.</summary>
    public sealed class TrafficConfig
    {
        public int LaneCount = 8;
        public int LaneSegments = 64;
        public float LaneMinRadius = 1500f;
        public float LaneMaxRadius = 4500f;
        public float LaneMaxHeight = 400f;
        public float MinGap = 40f;
        public float TripMinRadius = 1200f;
        public float TripMaxRadius = 5000f;
        public float HeightBand = 500f;

        /// <summary>Share of traffic ships that ride lanes; the rest fly trips.</summary>
        public float LaneShare = 0.8f;
    }
}
