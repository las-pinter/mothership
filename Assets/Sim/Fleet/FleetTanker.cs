using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Tankers: refuel a ship from the fuel cargo, help stranded player ships nearby on their own, and
    /// refill an empty hold at a Fuel Depot.</summary>
    public sealed partial class Fleet
    {
        /// <summary>Tankers pump when this close to their target.</summary>
        private const float PumpRange = 40f;

        /// <summary>An idle tanker helps stranded player ships up to this far away on its own.</summary>
        private const float AssistRange = 2000f;

        /// <summary>Pumps fuel into the target at one tank per pump time, until it is full or the cargo is out.</summary>
        private void Pump(int ship)
        {
            var target = _target[ship];
            if (!IsVisible(target) || Vector3.Distance(Positions[ship], Positions[target]) > PumpRange)
            {
                _state[ship] = PlayerShipState.Following;
                StepFollowing(ship);
                return;
            }

            var give = Math.Min(_dt / Math.Max(_class[ship].PumpSecondsPerTank, _dt), Math.Min(_fuelCargo[ship], 1f - _fuel[target]));
            _fuelCargo[ship] -= give;
            _fuel[target] += give;
            if (_state[target] == PlayerShipState.Stranded && _fuel[target] > 0f)
            {
                _state[target] = PlayerShipState.Idle; // it can fly again
                _rescuer[target] = -1; // a maintenance ship on its way has nothing to do
            }

            if (_fuel[target] >= 1f - 1e-4f || _fuelCargo[ship] <= 1e-4f)
            {
                _fuel[target] = Math.Min(_fuel[target], 1f);
                FinishRefuel(ship);
            }
        }

        /// <summary>The job is done. A tanker with an empty hold refills at the nearest Fuel Depot, if any.</summary>
        private void FinishRefuel(int ship)
        {
            ClearMission(ship);
            _state[ship] = PlayerShipState.Idle;
            if (_fuelCargo[ship] <= 1e-4f)
            {
                _fuelCargo[ship] = 0f;
                GoToFacility(ship, FacilityType.Refuel);
            }
        }

        /// <summary>An idle tanker with fuel in its hold helps the nearest stranded player ship within 2 km that no
        /// other tanker or maintenance ship serves.</summary>
        private void AutoAssist()
        {
            if (CountState(PlayerShipState.Stranded) == 0)
            {
                return;
            }

            for (var ship = 0; ship < Count; ship++)
            {
                if (_class[ship].Role != ShipRole.Tanker || _state[ship] != PlayerShipState.Idle
                    || _mission[ship] != ShipMission.None || _wantsDock[ship] || _fuelCargo[ship] <= 1e-4f)
                {
                    continue;
                }

                var best = -1;
                var bestDistance = AssistRange;
                for (var other = 0; other < Count; other++)
                {
                    if (!NeedsRescue(other))
                    {
                        continue;
                    }

                    var d = Vector3.Distance(Positions[ship], Positions[other]);
                    if (d <= bestDistance)
                    {
                        bestDistance = d;
                        best = other;
                    }
                }

                if (best >= 0)
                {
                    BeginMission(ship, ShipMission.Refuel);
                    _target[ship] = best;
                    StartMission(ship);
                }
            }
        }

        private bool IsServed(int stranded)
        {
            for (var ship = 0; ship < Count; ship++)
            {
                if (_mission[ship] == ShipMission.Refuel && _target[ship] == stranded)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
