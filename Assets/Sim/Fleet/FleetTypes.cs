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

        /// <summary>Fighting an enemy: closing to its weapon range and facing it. It keeps its parade place and
        /// mission, and goes back to them when the fight ends.</summary>
        Engaging,
    }

    /// <summary>How a ship reacts to enemies (an Attack order works in every stance).</summary>
    public enum Stance : byte
    {
        /// <summary>Fires at enemies in weapon range and chases them a short way from its point, then returns.</summary>
        Defensive,

        /// <summary>Chases and fires at any enemy it sees.</summary>
        Aggressive,

        /// <summary>Never fires, even when hit.</summary>
        Passive,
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

        /// <summary>A tanker on its way to collect a dry pod.</summary>
        Collect,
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

        /// <summary>Sets the ships' stance.</summary>
        Stance,

        /// <summary>A right click on an enemy: armed ships outside fight it, whatever their stance.</summary>
        Attack,

        /// <summary>A right click on a dry pod: tankers collect it.</summary>
        Collect,
    }
}
