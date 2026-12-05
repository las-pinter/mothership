using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>The mining loop: rock, drop-off, rock; refuel on the way when the fuel would not last.</summary>
    public sealed partial class Fleet
    {
        /// <summary>How often a mission on hold (nowhere to unload yet) tries again, in seconds.</summary>
        private const float RetrySeconds = 1f;

        /// <summary>A miner's next leg: refuel when low (or when the leg would cut into the reserve), unload when
        /// loaded, else back to its rock. With no drop-off it holds and tries again.</summary>
        private void NextMiningLeg(int ship)
        {
            if (_fuel[ship] < Reserve(ship, Positions[ship]) && Refuel(ship))
            {
                return;
            }

            Vector3 goal;
            if (_cargo[ship] > 0)
            {
                var node = _world.Facilities.Choose(FacilityType.DropOff, Positions[ship], _class[ship].Speed);
                if (node < 0)
                {
                    _state[ship] = PlayerShipState.Idle; // nowhere to unload yet
                    _timer[ship] = RetrySeconds;
                    return;
                }

                goal = _world.FacilityLineSpot(node, 0);
                if (WouldCutReserve(ship, goal) && Refuel(ship))
                {
                    return;
                }

                _world.Facilities.Reserve(node, RegistryId(ship));
                FlyTo(ship, goal);
                _trip[ship] = TripFacility;
                return;
            }

            goal = _rock[ship];
            if (WouldCutReserve(ship, goal) && Refuel(ship))
            {
                return;
            }

            FlyTo(ship, goal);
            _trip[ship] = TripRock;
        }

        private bool WouldCutReserve(int ship, Vector3 goal)
        {
            var after = _fuel[ship] - FuelFor(ship, Positions[ship], goal);
            return after < Reserve(ship, goal) && _fuel[ship] < 0.999f;
        }

        /// <summary>The fuel a ship must keep at a point: enough to reach the nearest Fuel Depot or Launch Bay from
        /// there with a margin, and never less than the refuel threshold.</summary>
        private float Reserve(int ship, Vector3 at)
        {
            var home = float.PositiveInfinity;
            var depot = _world.Facilities.Choose(FacilityType.Refuel, at, _class[ship].Speed);
            if (depot >= 0)
            {
                home = FuelFor(ship, at, _world.FacilityLineSpot(depot, 0));
            }

            var bay = _world.Bays.ChooseLanding(at, _class[ship].Speed, _class[ship].Size, utility: true);
            if (bay >= 0)
            {
                home = Math.Min(home, FuelFor(ship, at, _world.BayLineSpot(bay, 0)));
            }

            return float.IsInfinity(home) ? _config.RefuelThreshold : Math.Max(_config.RefuelThreshold, home + 0.1f);
        }

        /// <summary>The share of a full tank a flight between two points burns.</summary>
        private float FuelFor(int ship, Vector3 from, Vector3 to)
        {
            var route = Route.PlanDirect(from, to, _world.Clearance, _class[ship].Speed);
            return route.Length / _class[ship].Speed / _class[ship].FuelSeconds;
        }

        /// <summary>To a Fuel Depot, else home to dock (docking refuels; the miner launches again after).</summary>
        private bool Refuel(int ship)
        {
            if (GoToFacility(ship, FacilityType.Refuel))
            {
                return true;
            }

            if (_world.Bays.ChooseLanding(Positions[ship], _class[ship].Speed, _class[ship].Size, utility: true) < 0)
            {
                return false;
            }

            TryDock(ship);
            return true;
        }

        private bool GoToFacility(int ship, FacilityType type)
        {
            var node = _world.Facilities.Choose(type, Positions[ship], _class[ship].Speed);
            if (node < 0)
            {
                return false;
            }

            _world.Facilities.Reserve(node, RegistryId(ship));
            FlyTo(ship, _world.FacilityLineSpot(node, 0));
            _trip[ship] = TripFacility;
            return true;
        }

        private Vector3 NearestRock(Vector3 point)
        {
            var best = point;
            var bestDistance = float.PositiveInfinity;
            foreach (var rock in _world.Asteroids)
            {
                var d = Vector3.DistanceSquared(point, rock);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = rock;
                }
            }

            return best;
        }
    }
}
