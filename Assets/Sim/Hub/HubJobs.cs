using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Civilian behaviour: launching, landing, visits, jobs, and how each state advances a tick.</summary>
    public sealed partial class Hub
    {
        /// <summary>A docked civilian whose rest is over launches through the usable bay with the shortest wait.
        /// A jobless civilian launches only when there is another bay to visit.</summary>
        private void TryLaunch(int ship)
        {
            if (_role[ship] == CivilianRole.Jobless && CountUsableBays(_size[ship], false, -1) < 2)
            {
                _timer[ship] = RestTime();
                return;
            }

            var bay = _bays.ChooseLaunch(_size[ship], utility: false);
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

            if (_world.Doors.Count > 0)
            {
                // An outing (M6b): a few door stops, then a landing at any usable bay.
                var span = _config.DoorStopsMax - _config.DoorStopsMin + 1;
                _doorsLeft[ship] = (byte)(_config.DoorStopsMin + Math.Min(span - 1, (int)(_random.NextFloat() * span)));
                FlyToDoor(ship, RandomDoor());
                return;
            }

            VisitBay(ship, bay);
        }

        /// <summary>A visit: a random bay this ship may use other than <paramref name="exclude"/>, else the best one.</summary>
        private void VisitBay(int ship, int exclude)
        {
            var count = CountUsableBays(_size[ship], false, exclude);
            if (count > 0)
            {
                var pick = Math.Min(count - 1, (int)(_random.NextFloat() * count));
                foreach (var installed in _bays.Bays)
                {
                    if (installed.Id == exclude || !Fits(installed, _size[ship], false))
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

        private InstalledDoor RandomDoor()
        {
            var doors = _world.Doors;
            return doors[Math.Min(doors.Count - 1, (int)(_random.NextFloat() * doors.Count))];
        }

        /// <summary>Flies the lanes to the door's approach point, a lane distance out of the opening, then straight
        /// in.</summary>
        private void FlyToDoor(int ship, InstalledDoor door)
        {
            _registry.Cancel(ship);
            _bays.Cancel(ship);
            _door[ship] = door.Id;
            Fly(ship, door.Pose.Position + door.Outward * _config.LaneDistance);
            _flight[ship].EndAt(door.Pose.Position);
            _targetKind[ship] = TargetDoor;
            _state[ship] = CivilianState.Flying;
        }

        /// <summary>The door this ship is bound for or stopping in, or a random one when it is gone.</summary>
        private InstalledDoor DoorOf(int ship)
        {
            foreach (var door in _world.Doors)
            {
                if (door.Id == _door[ship])
                {
                    return door;
                }
            }

            return RandomDoor();
        }

        /// <summary>The stop is over: out of a random door (maybe the same one) to its approach point, then on to the
        /// next door or to a bay.</summary>
        private void LeaveDoor(int ship)
        {
            if (_world.Doors.Count == 0)
            {
                // Its door went with a removed part: out where it went in, which is open space now.
                _doorsLeft[ship] = 0;
                _state[ship] = CivilianState.Flying;
                GoLand(ship);
                return;
            }

            // Plan from the exit's approach point, then put the door in front of it and the ship in the door.
            var exit = RandomDoor();
            Positions[ship] = exit.Pose.Position + exit.Outward * _config.LaneDistance;
            if (_doorsLeft[ship] > 0)
            {
                _doorsLeft[ship]--;
            }

            if (_doorsLeft[ship] > 0)
            {
                FlyToDoor(ship, RandomDoor());
            }
            else
            {
                _state[ship] = CivilianState.Flying;
                VisitBay(ship, -1);
            }

            _flight[ship].StartFrom(exit.Pose.Position, _speed[ship]);
            Positions[ship] = PreviousPositions[ship] = exit.Pose.Position;
        }

        private void Landed(int ship)
        {
            if (_crewOnLanding[ship])
            {
                Retire(ship);
                return;
            }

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

        /// <summary>Flies to the usable bay with the shortest expected landing, giving up any facility or bay booking.
        /// With no bay the ship holds where it is and tries again next tick.</summary>
        private void GoLand(int ship)
        {
            _doorsLeft[ship] = 0;
            _registry.Cancel(ship);
            _bays.Cancel(ship);
            var bay = _bays.ChooseLanding(Positions[ship], _speed[ship], _size[ship], utility: false);
            if (bay < 0)
            {
                _flight[ship].Hold(Positions[ship]);
                _steer[ship] = Vector3.Zero; // the flight starts where the ship is, offset included
                _targetKind[ship] = TargetPoint;
                _state[ship] = CivilianState.Flying;
                return;
            }

            GoLandAt(ship, bay);
        }

        private void GoLandAt(int ship, int bay)
        {
            _doorsLeft[ship] = 0;
            _registry.Cancel(ship);
            _bays.Cancel(ship);
            _bays.ReserveLanding(bay, ship, _size[ship]);
            Fly(ship, _world.BayLineSpot(bay, 0));
            _targetKind[ship] = TargetBay;
            _state[ship] = CivilianState.Flying;
        }

        /// <summary>Plans a flight on the lane net from where the ship is; the wreck offset starts again from zero.</summary>
        private void Fly(int ship, Vector3 to)
        {
            _flight[ship].Plan(_world.Lanes, Positions[ship], to, _speed[ship], _random);
            _steer[ship] = Vector3.Zero;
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
            if (_crewOnLanding[ship])
            {
                GoLand(ship); // taken as crew: no more job legs
                return;
            }

            if (_fuel[ship] < _config.RefuelThreshold && TryRefuel(ship))
            {
                return;
            }

            var node = -1;
            Vector3 target;
            byte kind;
            if (_role[ship] == CivilianRole.Shuttle)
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
                    target = _world.FacilityLineSpot(node, 0);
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

            Fly(ship, target); // planned first for its length; a refuel below plans again
            var fuelAfter = _fuel[ship] - _flight[ship].Length / _speed[ship] / _config.FuelSeconds;
            if (fuelAfter < _config.RefuelThreshold && _fuel[ship] < 0.999f && TryRefuel(ship))
            {
                return;
            }

            if (node >= 0)
            {
                _registry.Reserve(node, ship);
            }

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
                Fly(ship, _world.FacilityLineSpot(node, 0));
                _targetKind[ship] = TargetFacility;
                _state[ship] = CivilianState.Flying;
                return true;
            }

            var bay = _bays.ChooseLanding(Positions[ship], _speed[ship], _size[ship], utility: false);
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
                    Repair(ship);
                    if (Sheltering)
                    {
                        break; // enemies near: stay in
                    }

                    _timer[ship] -= _dt;
                    if (_timer[ship] <= 0f)
                    {
                        TryLaunch(ship);
                    }

                    break;

                case CivilianState.InDoor:
                    if (Sheltering)
                    {
                        break; // enemies near: stay inside
                    }

                    _timer[ship] -= _dt;
                    if (_timer[ship] <= 0f)
                    {
                        LeaveDoor(ship);
                    }

                    break;

                case CivilianState.WaitingLaunch:
                    if (_bays.IsLaunching(ship))
                    {
                        _state[ship] = CivilianState.Launching;
                    }

                    break;

                case CivilianState.Flying:
                    Positions[ship] = _world.Wrecks.Steer(Positions[ship], _flight[ship].Advance(_dt, _allowed[ship]), CivilianRadius(_size[ship]),
                        _speed[ship], _dt, ref _steer[ship]);
                    if (Burn(ship) && _flight[ship].Done)
                    {
                        Arrive(ship);
                    }

                    break;

                case CivilianState.Queued:
                    if (_registry.IsBerthed(ship))
                    {
                        // The registry moved this ship from the line into a freed berth.
                        _state[ship] = CivilianState.Berthed;
                        Positions[ship] = _world.Glide(Positions[ship], _world.BerthPosition(ship));
                        break;
                    }

                    Positions[ship] = _world.Glide(Positions[ship], _world.FacilityLineSpot(_registry.FacilityOf(ship), _registry.QueueIndex(ship)));
                    Burn(ship);
                    break;

                case CivilianState.Berthed:
                    Positions[ship] = _world.Glide(Positions[ship], _world.BerthPosition(ship));
                    break;

                case CivilianState.LandingLine:
                    if (_bays.IsLanding(ship))
                    {
                        _state[ship] = CivilianState.Landing;
                        Positions[ship] = _world.GlideIntoBay(ship, Positions[ship], _config.MaxSpeed);
                        break;
                    }

                    Positions[ship] = _world.Glide(Positions[ship], _world.BayLineSpot(_bays.BayOf(ship), _bays.LineIndex(ship)));
                    break;

                case CivilianState.Landing:
                    Positions[ship] = _world.GlideIntoBay(ship, Positions[ship], _config.MaxSpeed);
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

                case TargetBay:
                    _bays.ArriveLanding(ship);
                    _state[ship] = CivilianState.LandingLine;
                    break;

                case TargetDoor:
                    DoorStops++;
                    _state[ship] = CivilianState.InDoor;
                    _timer[ship] = _random.Range(_config.DoorStopMinSeconds, _config.DoorStopMaxSeconds);
                    break;

                default:
                    Decide(ship);
                    break;
            }
        }

        internal void ServiceDone(int ship, int node)
        {
            switch (_registry.Get(node).Def.Type)
            {
                case FacilityType.Refuel:
                    _fuel[ship] = 1f;
                    break;
                case FacilityType.Dock:
                    _lastDock[ship] = node;
                    break;
            }

            Decide(ship);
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
