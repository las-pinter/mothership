using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Standing orders: patrol, escort, guard, mining, tanker refuelling and pod collection (details of the
    /// last three in FleetMining.cs and FleetTanker.cs). A ship keeps its mission until a move or dock order, or until it strands.
    /// A mission given to a ship inside starts after launch.</summary>
    public sealed partial class Fleet
    {
        private const byte TripNone = 0;
        private const byte TripRock = 1;
        private const byte TripFacility = 2;

        /// <summary>Beyond this distance a following ship flies a route around the hull instead of straight.</summary>
        private const float DirectRange = 200f;

        private readonly ShipMission[] _mission;
        private readonly Vector3[][] _waypoints;
        private readonly int[] _waypoint;
        private readonly int[] _target;
        private readonly Vector3[] _offset;
        private readonly float[] _angle;
        private readonly float[] _angularSpeed;
        private readonly Vector3[] _rock;
        private readonly int[] _cargo;
        private readonly float[] _fuelCargo;
        private readonly float[] _timer;
        private readonly byte[] _trip;
        private readonly Vector3[] _routeGoal;

        public ShipMission MissionOf(int ship) => _mission[ship];

        /// <summary>The ship an escort or tanker works for, or -1.</summary>
        public int TargetOf(int ship) =>
            _mission[ship] == ShipMission.Escort || _mission[ship] == ShipMission.Refuel ? _target[ship] : -1;

        /// <summary>The pod a tanker is on its way to collect, or -1.</summary>
        public int PodTargetOf(int ship) => _mission[ship] == ShipMission.Collect ? _target[ship] : -1;

        public int CargoOf(int ship) => _cargo[ship];

        /// <summary>Full tanks of fuel a tanker still carries to give away.</summary>
        public float FuelCargoOf(int ship) => _fuelCargo[ship];

        /// <summary>Radius of the guard circle around the mothership.</summary>
        public float GuardRadius => _world.Clearance + 200f;

        internal void OnServed(int id, int node)
        {
            var ship = id - _world.PlayerBase;
            switch (_world.Facilities.Get(node).Def.Type)
            {
                case FacilityType.DropOff:
                    _world.AddResources(_cargo[ship]);
                    _cargo[ship] = 0;
                    break;
                case FacilityType.Refuel:
                    _fuel[ship] = 1f;
                    _fuelCargo[ship] = _class[ship].FuelCargoTanks;
                    break;
                case FacilityType.Dock:
                case FacilityType.Platform:
                    _fuel[ship] = 1f; // a capital ship docked at a berth
                    break;
            }

            _trip[ship] = TripNone;
            _state[ship] = PlayerShipState.Idle;
            if (_mission[ship] != ShipMission.None)
            {
                StartMission(ship);
            }
        }

        /// <summary>Ships of a removed facility look for the next step.</summary>
        internal void OnFacilityReleased(List<int> released)
        {
            foreach (var id in released)
            {
                if (id < _world.PlayerBase)
                {
                    continue;
                }

                var ship = id - _world.PlayerBase;
                if (!CanTakeOrders(ship))
                {
                    continue;
                }

                _trip[ship] = TripNone;
                _state[ship] = PlayerShipState.Idle;
                if (_mission[ship] != ShipMission.None)
                {
                    StartMission(ship);
                }
            }
        }

        private void ApplyMission(PendingOrder order)
        {
            var group = new List<int>();
            foreach (var ship in order.Ships)
            {
                if (CanTakeOrders(ship) && !group.Contains(ship))
                {
                    group.Add(ship);
                }
            }

            switch (order.Kind)
            {
                case OrderKind.Patrol:
                    AssignPatrol(group, order.Points);
                    break;
                case OrderKind.OnShip:
                    AssignOnShip(group, order.Target);
                    break;
                case OrderKind.Guard:
                    AssignGuard(group);
                    break;
                case OrderKind.Mine:
                    AssignMine(group, order.Point);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(order), order.Kind, "not a mission order");
            }
        }

        private void AssignPatrol(List<int> group, Vector3[] points)
        {
            if (group.Count == 0)
            {
                return;
            }

            var offsets = GroupOffsets(group, points[0]);
            for (var i = 0; i < group.Count; i++)
            {
                var ship = group[i];
                var path = new List<Vector3>();
                if (points.Length == 1 && IsVisible(ship))
                {
                    path.Add(Positions[ship]); // one click: between here and there
                }

                foreach (var point in points)
                {
                    path.Add(point + offsets[i]);
                }

                BeginMission(ship, ShipMission.Patrol);
                _waypoints[ship] = path.ToArray();
                _waypoint[ship] = path.Count > 1 && points.Length == 1 && IsVisible(ship) ? 1 : 0;
                Launch(ship);
            }
        }

        private void AssignOnShip(List<int> group, int target)
        {
            group.Remove(target);
            var escorts = new List<int>();
            foreach (var ship in group)
            {
                if (_class[ship].Role == ShipRole.Tanker)
                {
                    BeginMission(ship, ShipMission.Refuel);
                    _target[ship] = target;
                    Launch(ship);
                }
                else
                {
                    escorts.Add(ship);
                }
            }

            // Escorts stand in a loose ring around the ship they follow.
            var spacing = Formation.Spacing(SizeClass.Medium);
            for (var i = 0; i < escorts.Count; i++)
            {
                var ship = escorts[i];
                var angle = 2f * MathF.PI * i / escorts.Count;
                BeginMission(ship, ShipMission.Escort);
                _target[ship] = target;
                _offset[ship] = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (spacing * (1f + escorts.Count / 8f));
                Launch(ship);
            }
        }

        private void AssignGuard(List<int> group)
        {
            if (group.Count == 0)
            {
                return;
            }

            var centroid = Vector3.Zero;
            var slowest = float.PositiveInfinity;
            foreach (var ship in group)
            {
                centroid += Positions[ship];
                slowest = Math.Min(slowest, _class[ship].Speed);
            }

            var start = Polar.FromWorld(centroid / group.Count).X;
            for (var i = 0; i < group.Count; i++)
            {
                var ship = group[i];
                BeginMission(ship, ShipMission.Guard);
                _angle[ship] = start + 2f * MathF.PI * i / group.Count;
                _angularSpeed[ship] = 0.5f * slowest / GuardRadius; // all circle together at half the slowest speed
                Launch(ship);
            }
        }

        private void AssignMine(List<int> group, Vector3 point)
        {
            var others = new List<int>();
            var rock = NearestRock(point);
            foreach (var ship in group)
            {
                if (_class[ship].Role != ShipRole.Miner || _world.Asteroids.Count == 0) // no rock: a plain move
                {
                    others.Add(ship);
                    continue;
                }

                BeginMission(ship, ShipMission.Mine);
                _rock[ship] = rock;
                Launch(ship);
            }

            if (others.Count > 0)
            {
                MoveGroup(others.ToArray(), point);
            }
        }

        /// <summary>Formation offsets of a group around a point, in the group's order.</summary>
        private Vector3[] GroupOffsets(List<int> group, Vector3 point)
        {
            var centroid = Vector3.Zero;
            var largest = SizeClass.Small;
            foreach (var ship in group)
            {
                centroid += Positions[ship];
                largest = _class[ship].Size > largest ? _class[ship].Size : largest;
            }

            var slots = Formation.Slots(_formation[group[0]], group.Count, point, point - centroid / group.Count,
                Formation.Spacing(largest), _config.HeightBand);
            var offsets = new Vector3[group.Count];
            for (var i = 0; i < offsets.Length; i++)
            {
                offsets[i] = slots[i] - point;
            }

            return offsets;
        }

        private void BeginMission(int ship, ShipMission mission)
        {
            ClearMission(ship);
            _hasGoal[ship] = false;
            _wantsDock[ship] = false;
            _mission[ship] = mission;
        }

        /// <summary>Starts the mission now when the ship is outside and free; a ship inside launches first, and a
        /// ship landing finishes landing and launches again.</summary>
        private void Launch(int ship)
        {
            if (_state[ship] == PlayerShipState.Docked)
            {
                RequestLaunch(ship);
            }
            else if (IsVisible(ship) && _state[ship] != PlayerShipState.Landing)
            {
                _world.Bays.Cancel(RegistryId(ship));
                StartMission(ship);
            }
        }

        private void ClearMission(int ship)
        {
            LeaveParade(ship); // any order, mission or running dry takes a ship out of the parade
            DropFight(ship);

            if (_trip[ship] == TripFacility)
            {
                _world.Facilities.Cancel(RegistryId(ship));
            }

            if (_mission[ship] == ShipMission.Collect)
            {
                _world.Pods.ClearCollector(_target[ship], ship);
            }

            _mission[ship] = ShipMission.None;
            _trip[ship] = TripNone;
            if (_state[ship] == PlayerShipState.Following || _state[ship] == PlayerShipState.Pumping
                || _state[ship] == PlayerShipState.Mining || _state[ship] == PlayerShipState.Queued
                || _state[ship] == PlayerShipState.Berthed)
            {
                _state[ship] = PlayerShipState.Idle;
            }
        }

        /// <summary>The next step of the ship's mission, from wherever it is outside.</summary>
        private void StartMission(int ship)
        {
            switch (_mission[ship])
            {
                case ShipMission.Patrol:
                    if (_waypoints[ship].Length == 1)
                    {
                        // A one-point patrol given while inside: between where it now is and the point.
                        _waypoints[ship] = new[] { Positions[ship], _waypoints[ship][0] };
                        _waypoint[ship] = 1;
                    }

                    FlyTo(ship, _waypoints[ship][_waypoint[ship]]);
                    break;
                case ShipMission.Escort:
                case ShipMission.Refuel:
                case ShipMission.Collect:
                    _state[ship] = PlayerShipState.Following;
                    _routeGoal[ship] = new Vector3(float.NaN);
                    break;
                case ShipMission.Guard:
                    FlyTo(ship, GuardPoint(ship));
                    break;
                case ShipMission.Mine:
                    NextMiningLeg(ship);
                    break;
            }
        }

        /// <summary>A mission's route ended.</summary>
        private void MissionArrived(int ship)
        {
            if (_trip[ship] == TripFacility)
            {
                var id = RegistryId(ship);
                _world.Facilities.Arrive(id);
                _state[ship] = _world.Facilities.IsBerthed(id) ? PlayerShipState.Berthed : PlayerShipState.Queued;
                return;
            }

            switch (_mission[ship])
            {
                case ShipMission.Patrol:
                    _waypoint[ship] = (_waypoint[ship] + 1) % _waypoints[ship].Length;
                    if (_waypoints[ship].Length > 1)
                    {
                        FlyTo(ship, _waypoints[ship][_waypoint[ship]]);
                    }

                    break;
                case ShipMission.Guard:
                    _state[ship] = PlayerShipState.Following;
                    break;
                case ShipMission.Mine:
                    if (_trip[ship] == TripRock)
                    {
                        _state[ship] = PlayerShipState.Mining;
                        _timer[ship] = _config.MiningSeconds;
                    }

                    break;
            }
        }

        private void StepMission(int ship)
        {
            var id = RegistryId(ship);
            switch (_state[ship])
            {
                case PlayerShipState.Following:
                    StepFollowing(ship);
                    break;

                case PlayerShipState.Pumping:
                    Pump(ship);
                    break;

                case PlayerShipState.Mining:
                    _timer[ship] -= _dt;
                    if (_timer[ship] <= 0f)
                    {
                        _cargo[ship] = _class[ship].Cargo;
                        NextMiningLeg(ship);
                    }

                    break;

                case PlayerShipState.Queued:
                    if (_world.Facilities.IsBerthed(id))
                    {
                        _state[ship] = PlayerShipState.Berthed;
                        Positions[ship] = _world.Glide(Positions[ship], _world.BerthPosition(id));
                        break;
                    }

                    Positions[ship] = _world.Glide(Positions[ship],
                        _world.FacilityLineSpot(_world.Facilities.FacilityOf(id), _world.Facilities.QueueIndex(id)));
                    Burn(ship);
                    break;

                case PlayerShipState.Berthed:
                    Positions[ship] = _world.Glide(Positions[ship], _world.BerthPosition(id));
                    break;
            }
        }

        private void StepFollowing(int ship)
        {
            switch (_mission[ship])
            {
                case ShipMission.Guard:
                    _angle[ship] += _angularSpeed[ship] * _dt;
                    Pursue(ship, GuardPoint(ship));
                    break;

                case ShipMission.Collect:
                    StepCollect(ship);
                    break;

                case ShipMission.Escort:
                case ShipMission.Refuel:
                {
                    var target = _target[ship];
                    if (!IsVisible(target))
                    {
                        if (_mission[ship] == ShipMission.Refuel)
                        {
                            FinishRefuel(ship); // it docked: docking refuels it
                        }

                        break; // an escort waits where it is until its ship comes out again
                    }

                    if (_mission[ship] == ShipMission.Escort)
                    {
                        Pursue(ship, Positions[target] + _offset[ship]);
                        break;
                    }

                    var toward = Positions[ship] - Positions[target];
                    var side = toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) : Vector3.UnitX;
                    Pursue(ship, Positions[target] + side * (0.5f * PumpRange));
                    if (Vector3.Distance(Positions[ship], Positions[target]) <= PumpRange)
                    {
                        _state[ship] = PlayerShipState.Pumping;
                    }

                    break;
                }
            }
        }

        /// <summary>Heads for a goal that may move: straight when near, else along a route around the hull that is
        /// planned again when the goal has moved away from it.</summary>
        private void Pursue(int ship, Vector3 goal)
        {
            var before = Positions[ship];
            if (Vector3.Distance(before, goal) <= DirectRange)
            {
                Positions[ship] = OutOfWrecks(ship, World.MoveTowards(before, goal, _class[ship].Speed * _dt));
                _routeGoal[ship] = new Vector3(float.NaN); // the old route no longer starts here
            }
            else
            {
                if (float.IsNaN(_routeGoal[ship].X) || Vector3.Distance(_routeGoal[ship], goal) > 50f)
                {
                    _route[ship] = FlightPath.Plan(before, goal, _world.Footprint, _class[ship].Speed);
                    _routeGoal[ship] = goal;
                    _steer[ship] = Vector3.Zero; // the route starts where the ship is, offset included
                }

                Positions[ship] = Steer(ship, before, _route[ship].Advance(_dt));
            }

            if (Positions[ship] != before)
            {
                Burn(ship);
            }
        }

        /// <summary>A route follower's step around wrecks: the push is kept as the ship's wreck offset.</summary>
        private Vector3 Steer(int ship, Vector3 from, Vector3 planned) =>
            _world.Wrecks.Steer(from, planned, Shots.Radius(_class[ship].Size), _class[ship].Speed, _dt, ref _steer[ship]);

        /// <summary>A straight step to a nearby point: only pushed out of wrecks, sliding along their edge.</summary>
        private Vector3 OutOfWrecks(int ship, Vector3 at) => _world.Wrecks.PushOut(at, Shots.Radius(_class[ship].Size));

        private Vector3 GuardPoint(int ship) => Polar.ToWorld(new Vector3(_angle[ship], GuardRadius, 0f));
    }
}
