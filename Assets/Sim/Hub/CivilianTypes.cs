namespace Mothership.Sim
{
    public enum CivilianRole : byte
    {
        Traffic,
        Miner,
        Shuttle,
    }

    public enum CivilianState : byte
    {
        /// <summary>Flying background traffic.</summary>
        Traffic,

        /// <summary>On a route to a facility, an asteroid or a free point.</summary>
        Flying,

        /// <summary>Circling near a facility, waiting for a berth.</summary>
        Queued,

        /// <summary>In a berth, being served.</summary>
        Berthed,

        Mining,

        /// <summary>Out of fuel, waiting for a maintenance ship.</summary>
        Stranded,
    }
}
