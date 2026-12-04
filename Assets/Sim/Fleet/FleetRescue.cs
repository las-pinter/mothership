namespace Mothership.Sim
{
    /// <summary>Rescue by maintenance ships: the hub's dispatch picks stranded player ships alongside stranded
    /// civilians, nearest first, and leaves ships a tanker already serves to the tanker.</summary>
    public sealed partial class Fleet
    {
        private readonly int[] _rescuer;

        /// <summary>The maintenance ship id on its way to this stranded ship, or -1.</summary>
        public int RescuerOf(int ship) => _rescuer[ship];

        /// <summary>Stranded, and neither a maintenance ship nor a tanker is on its way.</summary>
        internal bool NeedsRescue(int ship) =>
            _state[ship] == PlayerShipState.Stranded && _rescuer[ship] < 0 && !IsServed(ship);

        internal void SetRescuer(int ship, int maintenanceId) => _rescuer[ship] = maintenanceId;

        internal void ClearRescuer(int ship, int maintenanceId)
        {
            if (_rescuer[ship] == maintenanceId)
            {
                _rescuer[ship] = -1;
            }
        }

        /// <summary>The maintenance ship is done. Only a ship still waiting for this one gets a full tank: a ship a
        /// tanker refuelled meanwhile (and that may have run dry elsewhere since) is no longer its job.</summary>
        internal void Rescued(int ship, int maintenanceId)
        {
            if (_rescuer[ship] != maintenanceId)
            {
                return;
            }

            _rescuer[ship] = -1;
            if (_state[ship] == PlayerShipState.Stranded)
            {
                _fuel[ship] = 1f;
                _state[ship] = PlayerShipState.Idle;
            }
        }
    }
}
