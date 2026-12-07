namespace Mothership.Sim
{
    public enum PlayerShipState : byte
    {
        /// <summary>Inside the mothership.</summary>
        Docked,

        /// <summary>Inside, in a bay's launch queue.</summary>
        WaitingLaunch,

        /// <summary>Inside, in a bay slot, launching.</summary>
        Launching,

        /// <summary>Destroyed; its number is reused by a later ship.</summary>
        Destroyed,

        /// <summary>Outside, holding position.</summary>
        Idle,

        /// <summary>On a route to a point.</summary>
        Moving,

        /// <summary>On a route to a bay's landing line.</summary>
        Inbound,

        /// <summary>In line on a bay's approach, waiting to land.</summary>
        LandingLine,

        /// <summary>In a bay slot, landing.</summary>
        Landing,

        /// <summary>Out of fuel, waiting for a rescue.</summary>
        Stranded,

        /// <summary>Following a moving goal: escorting, guarding, or a tanker closing in.</summary>
        Following,

        /// <summary>A tanker pumping fuel into another ship.</summary>
        Pumping,

        /// <summary>A miner at its rock.</summary>
        Mining,

        /// <summary>In line on a facility's approach, waiting for a berth.</summary>
        Queued,

        /// <summary>In a facility berth, being served.</summary>
        Berthed,
    }

    /// <summary>A standing order a ship keeps working on until it gets a new one.</summary>
    public enum ShipMission : byte
    {
        None,
        Patrol,
        Escort,
        Guard,
        Mine,
        Refuel,
    }

    public enum OrderKind : byte
    {
        Move,
        Dock,
        Launch,

        /// <summary>Sets the formation the ships use for group moves.</summary>
        Formation,

        /// <summary>Loop through waypoints.</summary>
        Patrol,

        /// <summary>A right click on an own ship: tankers refuel it, others escort it.</summary>
        OnShip,

        /// <summary>A right click on the mothership: circle it.</summary>
        Guard,

        /// <summary>A right click on an asteroid: miners mine in a loop, others move there.</summary>
        Mine,

        /// <summary>To the ship's slot in the parade around the mothership (a ship inside launches first).</summary>
        Parade,
    }
}
