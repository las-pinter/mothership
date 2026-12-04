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
    }

    public enum OrderKind : byte
    {
        Move,
        Dock,
        Launch,

        /// <summary>Sets the formation the ships use for group moves.</summary>
        Formation,
    }
}
