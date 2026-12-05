using System.Numerics;

namespace Mothership.Sim
{
    public sealed partial class Fleet
    {
        /// <summary>Where the ship is heading now, for drawing a line to it: the end of the route it flies (a move,
        /// a patrol leg, a trip to a rock, a facility or a bay), the point on the guard circle, or the ship it
        /// escorts or refuels. False while it holds, waits in a line, is stranded or is inside.</summary>
        public bool TryGetDestination(int ship, out Vector3 point)
        {
            point = default;
            switch (_state[ship])
            {
                case PlayerShipState.Moving:
                case PlayerShipState.Inbound:
                    point = _route[ship].Destination;
                    return true;

                case PlayerShipState.Following:
                    if (_mission[ship] == ShipMission.Guard)
                    {
                        point = GuardPoint(ship);
                        return true;
                    }

                    if (!IsVisible(_target[ship]))
                    {
                        return false; // its ship is inside: it waits
                    }

                    point = Positions[_target[ship]] + (_mission[ship] == ShipMission.Escort ? _offset[ship] : Vector3.Zero);
                    return true;

                case PlayerShipState.Pumping:
                    point = Positions[_target[ship]];
                    return true;

                default:
                    return false;
            }
        }
    }
}
