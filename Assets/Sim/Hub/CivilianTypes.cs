namespace Mothership.Sim
{
    public enum CivilianRole : byte
    {
        /// <summary>No job: rests docked and makes visits from bay to bay.</summary>
        Jobless,
        Shuttle,
    }

    public enum CivilianState : byte
    {
        /// <summary>Inside the mothership, resting or about to launch.</summary>
        Docked,

        /// <summary>Inside, in a bay's launch queue.</summary>
        WaitingLaunch,

        /// <summary>Inside, in a bay slot, launching.</summary>
        Launching,

        /// <summary>Taken as crew for a built ship: gone from the population, never launches again.</summary>
        Retired,

        /// <summary>Inside a civilian door (M6b), stopping on an outing; hidden like a docked ship.</summary>
        InDoor,

        /// <summary>On a route.</summary>
        Flying,

        /// <summary>In line on a facility's approach, waiting for a berth.</summary>
        Queued,

        /// <summary>In a facility berth, being served.</summary>
        Berthed,

        /// <summary>In line on a bay's approach, waiting to land.</summary>
        LandingLine,

        /// <summary>In a bay slot, landing.</summary>
        Landing,

        /// <summary>Out of fuel, waiting for a maintenance ship.</summary>
        Stranded,
    }
}
