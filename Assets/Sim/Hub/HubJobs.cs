using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Job behaviour: what a miner or shuttle does next, and how each state advances a tick.</summary>
    public sealed partial class Hub
    {
        /// <summary>Picks the next step for a job ship that is free: refuel when low or when the next leg would
        /// cut into the reserve, else its job's next leg. A job ship whose facility type is gone returns to
        /// traffic (Q12). With no refuel point it flies on and may strand.</summary>
        private void Decide(int ship)
        {
            _targetKind[ship] = TargetNone;
            if (_fuel[ship] < _config.RefuelThreshold && TryGoTo(ship, FacilityType.Refuel))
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
                    target = _registry.Get(node).Berth.Position;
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

                // Another dock than the last one; with only one dock, out to a free point and back (Q14).
                node = _registry.Choose(FacilityType.Dock, Positions[ship], _speed[ship], _lastDock[ship]);
                if (node >= 0)
                {
                    target = _registry.Get(node).Berth.Position;
                    kind = TargetFacility;
                }
                else
                {
                    _lastDock[ship] = -1;
                    target = RandomTrafficPoint();
                    kind = TargetPoint;
                }
            }
            else
            {
                return;
            }

            var route = Route.Plan(Positions[ship], target, _clearance, _speed[ship]);
            var fuelAfter = _fuel[ship] - route.Length / _speed[ship] / _config.FuelSeconds;
            if (fuelAfter < _config.RefuelThreshold && _fuel[ship] < 0.999f && TryGoTo(ship, FacilityType.Refuel))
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

        private bool TryGoTo(int ship, FacilityType type)
        {
            var node = _registry.Choose(type, Positions[ship], _speed[ship]);
            if (node < 0)
            {
                return false;
            }

            _registry.Reserve(node, ship);
            _route[ship] = Route.Plan(Positions[ship], _registry.Get(node).Berth.Position, _clearance, _speed[ship]);
            _targetKind[ship] = TargetFacility;
            _state[ship] = CivilianState.Flying;
            return true;
        }

        private void StepCivilian(int ship)
        {
            switch (_state[ship])
            {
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
                        // The registry moved this ship from the queue into a freed berth.
                        _state[ship] = CivilianState.Berthed;
                        Positions[ship] = BerthPosition(ship);
                        break;
                    }

                    Positions[ship] = HoldingPosition(ship);
                    Burn(ship);
                    break;

                case CivilianState.Berthed:
                    Positions[ship] = BerthPosition(ship);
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

        /// <summary>Burns a tick of fuel while moving. Returns false when the ship ran dry and is now stranded.</summary>
        private bool Burn(int ship)
        {
            _fuel[ship] -= _dt / _config.FuelSeconds;
            if (_fuel[ship] > 0f)
            {
                return true;
            }

            _fuel[ship] = 0f;
            _registry.Cancel(ship);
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

        private Vector3 HoldingPosition(int ship)
        {
            var berth = _registry.Get(_registry.FacilityOf(ship)).Berth.Position;
            var angle = Tick * _dt * _config.HoldingSpeed / _config.HoldingRadius + _registry.QueueIndex(ship) * 0.6f;
            return berth + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * _config.HoldingRadius;
        }

        private Vector3 BerthPosition(int ship)
        {
            var facility = _registry.Get(_registry.FacilityOf(ship));
            var side = Vector3.Transform(Vector3.UnitX, facility.Berth.Rotation);
            var offset = _registry.BerthIndex(ship) - 0.5f * (facility.Def.Berths - 1);
            return facility.Berth.Position + side * offset * _config.BerthSpacing;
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

        private Vector3 RandomTrafficPoint()
        {
            var limit = 0.8f * _config.Traffic.HeightBand;
            return Polar.ToWorld(new Vector3(
                _random.Range(0f, 2f * MathF.PI),
                _random.Range(_config.Traffic.TripMinRadius, _config.Traffic.TripMaxRadius),
                _random.Range(-limit, limit)));
        }
    }
}
