using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Civilian behaviour: launching, landing, visits, jobs, and how each state advances a tick.</summary>
    public sealed partial class Hub
    {
        private bool IsUtility(int ship) => _role[ship] == CivilianRole.Miner;

        /// <summary>A docked civilian whose rest is over launches through the usable bay with the shortest wait.
        /// A jobless civilian launches only when there is another bay to visit.</summary>
        private void TryLaunch(int ship)
        {
            if (_role[ship] == CivilianRole.Jobless && CountUsableBays(_size[ship], false, -1) < 2)
            {
                _timer[ship] = RestTime();
                return;
            }

            var bay = _bays.ChooseLaunch(_size[ship], IsUtility(ship));
            if (bay < 0)
            {
                _timer[ship] = RestTime();
                return;
            }

            _bays.RequestLaunch(bay, ship, _size[ship]);
            _state[ship] = CivilianState.WaitingLaunch;
        }

        private void Launched(int ship, int bay)
        {
            Positions[ship] = PreviousPositions[ship] = _bays.Get(bay).Launch.Position;
            _state[ship] = CivilianState.Flying;
            if (_role[ship] != CivilianRole.Jobless)
            {
                Decide(ship);
                return;
            }

            // A visit: a random other bay this ship may use, else the best one.
            var count = CountUsableBays(_size[ship], false, bay);
            if (count > 0)
            {
                var pick = Math.Min(count - 1, (int)(_random.NextFloat() * count));
                foreach (var installed in _bays.Bays)
                {
                    if (installed.Id == bay || !Fits(installed, _size[ship], false))
                    {
                        continue;
                    }

                    if (pick-- == 0)
                    {
                        GoLandAt(ship, installed.Id);
                        return;
                    }
                }
            }

            GoLand(ship);
        }

        private void Landed(int ship)
        {
            _state[ship] = CivilianState.Docked;
            _targetKind[ship] = TargetNone;
            _fuel[ship] = 1f; // docking refuels
            if (_role[ship] == CivilianRole.Jobless)
            {
                _timer[ship] = RestTime();
                _needsRebalance = true;
            }
            else
            {
                _timer[ship] = 0f; // a job ship launches again at once
            }
        }

        /// <summary>Flies to the usable bay with the shortest expected landing. With no bay the ship holds where it
        /// is and tries again next tick.</summary>
        private void GoLand(int ship)
        {
            var bay = _bays.ChooseLanding(Positions[ship], _speed[ship], _size[ship], IsUtility(ship));
            if (bay < 0)
            {
                _route[ship] = Route.Plan(Positions[ship], Positions[ship], _clearance, _speed[ship]);
                _targetKind[ship] = TargetPoint;
                _state[ship] = CivilianState.Flying;
                return;
            }

            GoLandAt(ship, bay);
        }

        private void GoLandAt(int ship, int bay)
        {
            _registry.Cancel(ship);
            _bays.Cancel(ship);
            _bays.ReserveLanding(bay, ship, _size[ship]);
            _route[ship] = Route.Plan(Positions[ship], BayLineSpot(bay, 0), _clearance, _speed[ship]);
            _targetKind[ship] = TargetBay;
            _state[ship] = CivilianState.Flying;
        }

        private int CountUsableBays(SizeClass size, bool utility, int exclude)
        {
            var n = 0;
            foreach (var installed in _bays.Bays)
            {
                if (installed.Id != exclude && Fits(installed, size, utility))
                {
                    n++;
                }
            }

            return n;
        }

        private static bool Fits(InstalledBay bay, SizeClass size, bool utility)
        {
            if (!BayDef.Allows(bay.Def.Class, utility))
            {
                return false;
            }

            foreach (var slot in bay.Def.Slots)
            {
                if (slot >= size)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Picks the next step for a job ship that is out and free: refuel when low or when the next leg
        /// would cut into the reserve (at a depot, else by docking), else its job's next leg. A job ship whose
        /// facility type is gone is demoted and flies home. With no way to refuel it flies on and may strand.</summary>
        private void Decide(int ship)
        {
            _targetKind[ship] = TargetNone;
            if (_fuel[ship] < _config.RefuelThreshold && TryRefuel(ship))
            {
                return;
            }

            var node = -1;
            Vector3 target;
            byte kind;
            if (_role[ship] == CivilianRole.Miner)
            {
                if (!_registry.Any(FacilityType.DropOff))
                {
                    Demote(ship);
                    _needsRebalance = true;
                    return;
                }

                if (_cargo[ship] > 0)
                {
                    node = _registry.Choose(FacilityType.DropOff, Positions[ship], _speed[ship]);
                    target = FacilityLineSpot(node, 0);
                    kind = TargetFacility;
                }
                else
                {
                    target = NearestAsteroid(Positions[ship]);
                    kind = TargetAsteroid;
                }
            }
            else if (_role[ship] == CivilianRole.Shuttle)
            {
                if (!_registry.Any(FacilityType.Dock))
                {
                    Demote(ship);
                    _needsRebalance = true;
                    return;
                }

                // Another dock than the last one; with only one dock, out to a free point and back.
                node = _registry.Choose(FacilityType.Dock, Positions[ship], _speed[ship], _lastDock[ship]);
                if (node >= 0)
                {
                    target = FacilityLineSpot(node, 0);
                    kind = TargetFacility;
                }
                else
                {
                    _lastDock[ship] = -1;
                    target = RandomPoint();
                    kind = TargetPoint;
                }
            }
            else
            {
                GoLand(ship);
                return;
            }

            var route = Route.Plan(Positions[ship], target, _clearance, _speed[ship]);
            var fuelAfter = _fuel[ship] - route.Length / _speed[ship] / _config.FuelSeconds;
            if (fuelAfter < _config.RefuelThreshold && _fuel[ship] < 0.999f && TryRefuel(ship))
            {
                return;
            }

            if (node >= 0)
            {
                _registry.Reserve(node, ship);
            }

            _route[ship] = route;
            _targetKind[ship] = kind;
            _state[ship] = CivilianState.Flying;
        }

        /// <summary>To a fuel depot, else home to a bay (docking refuels). False when neither exists.</summary>
        private bool TryRefuel(int ship)
        {
            var node = _registry.Choose(FacilityType.Refuel, Positions[ship], _speed[ship]);
            if (node >= 0)
            {
                _registry.Reserve(node, ship);
                _route[ship] = Route.Plan(Positions[ship], FacilityLineSpot(node, 0), _clearance, _speed[ship]);
                _targetKind[ship] = TargetFacility;
                _state[ship] = CivilianState.Flying;
                return true;
            }

            var bay = _bays.ChooseLanding(Positions[ship], _speed[ship], _size[ship], IsUtility(ship));
            if (bay < 0)
            {
                return false;
            }

            GoLandAt(ship, bay);
            return true;
        }

        private void StepCivilian(int ship)
        {
            switch (_state[ship])
            {
                case CivilianState.Docked:
                    _timer[ship] -= _dt;
                    if (_timer[ship] <= 0f)
                    {
                        TryLaunch(ship);
                    }

                    break;

                case CivilianState.WaitingLaunch:
                    if (_bays.IsLaunching(ship))
                    {
                        _state[ship] = CivilianState.Launching;
                    }

                    break;

                case CivilianState.Flying:
                    Positions[ship] = _route[ship].Advance(_dt);
                    if (Burn(ship) && _route[ship].Done)
                    {
                        Arrive(ship);
                    }

                    break;

                case CivilianState.Queued:
                    if (_registry.IsBerthed(ship))
                    {
                        // The registry moved this ship from the line into a freed berth.
                        _state[ship] = CivilianState.Berthed;
                        Glide(ship, BerthPosition(ship), _config.GlideSpeed);
                        break;
                    }

                    Glide(ship, FacilityLineSpot(_registry.FacilityOf(ship), _registry.QueueIndex(ship)), _config.GlideSpeed);
                    Burn(ship);
                    break;

                case CivilianState.Berthed:
                    Glide(ship, BerthPosition(ship), _config.GlideSpeed);
                    break;

                case CivilianState.LandingLine:
                    if (_bays.IsLanding(ship))
                    {
                        _state[ship] = CivilianState.Landing;
                        GlideIntoBay(ship);
                        break;
                    }

                    Glide(ship, BayLineSpot(_bays.BayOf(ship), _bays.LineIndex(ship)), _config.GlideSpeed);
                    break;

                case CivilianState.Landing:
                    GlideIntoBay(ship);
                    break;

                case CivilianState.Mining:
                    _timer[ship] -= _dt;
                    if (_timer[ship] <= 0f)
                    {
                        _cargo[ship] = _config.CargoPerTrip;
                        Decide(ship);
                    }

                    break;
            }
        }

        /// <summary>Burns a tick of fuel for a job ship on the move (jobless ships burn none, as M3 traffic did).
        /// Returns false when the ship ran dry and is now stranded.</summary>
        private bool Burn(int ship)
        {
            if (_role[ship] == CivilianRole.Jobless)
            {
                return true;
            }

            _fuel[ship] -= _dt / _config.FuelSeconds;
            if (_fuel[ship] > 0f)
            {
                return true;
            }

            _fuel[ship] = 0f;
            _registry.Cancel(ship);
            _bays.Cancel(ship);
            _state[ship] = CivilianState.Stranded;
            _targetKind[ship] = TargetNone;
            return false;
        }

        private void Arrive(int ship)
        {
            switch (_targetKind[ship])
            {
                case TargetFacility:
                    _registry.Arrive(ship);
                    _state[ship] = _registry.IsBerthed(ship) ? CivilianState.Berthed : CivilianState.Queued;
                    break;

                case TargetAsteroid:
                    _state[ship] = CivilianState.Mining;
                    _timer[ship] = _config.MiningSeconds;
                    break;

                case TargetBay:
                    _bays.ArriveLanding(ship);
                    _state[ship] = CivilianState.LandingLine;
                    break;

                default:
                    Decide(ship);
                    break;
            }
        }

        private void ServiceDone(int ship, int node)
        {
            switch (_registry.Get(node).Def.Type)
            {
                case FacilityType.DropOff:
                    Resources += _cargo[ship];
                    _cargo[ship] = 0;
                    break;
                case FacilityType.Refuel:
                    _fuel[ship] = 1f;
                    break;
                case FacilityType.Dock:
                    _lastDock[ship] = node;
                    break;
            }

            Decide(ship);
        }

        private Vector3 NearestAsteroid(Vector3 from)
        {
            // Nearest field (by its first asteroid), then a random rock in it.
            var perField = _config.AsteroidsPerField;
            var bestField = 0;
            var best = float.PositiveInfinity;
            for (var field = 0; field < _config.AsteroidFields; field++)
            {
                var d = Vector3.DistanceSquared(from, _asteroids[field * perField]);
                if (d < best)
                {
                    best = d;
                    bestField = field;
                }
            }

            var rock = Math.Min(perField - 1, (int)(_random.NextFloat() * perField));
            return _asteroids[bestField * perField + rock];
        }

        private Vector3 RandomPoint()
        {
            var limit = 0.4f * _config.HeightBand;
            return Polar.ToWorld(new Vector3(
                _random.Range(0f, 2f * MathF.PI),
                _random.Range(_config.PointMinRadius, _config.PointMaxRadius),
                _random.Range(-limit, limit)));
        }
    }
}
