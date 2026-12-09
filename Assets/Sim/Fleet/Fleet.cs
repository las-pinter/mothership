using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The player's ships. They are added docked inside the mothership and launch and land only through
    /// military/utility bays. Orders are queued and applied at the start of the next step, also while the game is
    /// paused. Moving burns fuel; at zero a ship stops and waits for a rescue. Docking refuels. Ships are numbered
    /// 0..Count-1; in the shared registries they use the world's player id range.
    /// </summary>
    public sealed partial class Fleet
    {
        private readonly World _world;
        private readonly HubConfig _config;
        private readonly float _dt;
        private readonly ShipClassDef[] _class;
        private readonly PlayerShipState[] _state;
        private readonly float[] _fuel;
        private readonly FlightPath[] _route;
        private readonly Vector3[] _goal;
        private readonly bool[] _hasGoal;
        private readonly bool[] _wantsDock;
        private readonly FormationKind[] _formation;
        private readonly Vector3[] _avoid;
        private readonly Vector3[] _steer;
        private readonly Vector3[] _push;
        private readonly List<int> _active = new List<int>();
        private readonly List<PendingOrder> _orders = new List<PendingOrder>();

        internal Fleet(World world, HubConfig config)
        {
            _world = world;
            _config = config;
            _dt = config.StepSeconds;
            var capacity = config.MaxPlayerShips;
            Positions = new Vector3[capacity];
            PreviousPositions = new Vector3[capacity];
            _class = new ShipClassDef[capacity];
            _state = new PlayerShipState[capacity];
            _fuel = new float[capacity];
            _hp = new float[capacity];
            _heading = new Vector3[capacity];
            _route = new FlightPath[capacity];
            _goal = new Vector3[capacity];
            _hasGoal = new bool[capacity];
            _wantsDock = new bool[capacity];
            _formation = new FormationKind[capacity];
            _avoid = new Vector3[capacity];
            _steer = new Vector3[capacity];
            _push = new Vector3[capacity];
            _mission = new ShipMission[capacity];
            _waypoints = new Vector3[capacity][];
            _waypoint = new int[capacity];
            _target = new int[capacity];
            _offset = new Vector3[capacity];
            _angle = new float[capacity];
            _angularSpeed = new float[capacity];
            _rock = new Vector3[capacity];
            _cargo = new int[capacity];
            _fuelCargo = new float[capacity];
            _timer = new float[capacity];
            _trip = new byte[capacity];
            _routeGoal = new Vector3[capacity];
            _rescuer = new int[capacity];
            Array.Fill(_rescuer, -1);
            _stance = new Stance[capacity];
            _engaged = new int[capacity];
            Array.Fill(_engaged, -1);
            _ordered = new bool[capacity];
            _anchor = new Vector3[capacity];
            _run = new RunPhase[capacity];
        }

        public int Count { get; private set; }
        public int Capacity => _config.MaxPlayerShips;

        /// <summary>Positions after the last step (meaningful while visible).</summary>
        public Vector3[] Positions { get; }

        /// <summary>Positions before the last step, for interpolation.</summary>
        public Vector3[] PreviousPositions { get; }

        public ShipClassDef ClassOf(int ship) => _class[ship];
        public PlayerShipState StateOf(int ship) => _state[ship];
        public float FuelOf(int ship) => _fuel[ship];
        public FormationKind FormationOf(int ship) => _formation[ship];

        /// <summary>Whether the ship is on its way into a bay: inbound, in the landing line, or landing.</summary>
        private bool IsDocking(int ship) =>
            _state[ship] == PlayerShipState.Inbound || _state[ship] == PlayerShipState.LandingLine || _state[ship] == PlayerShipState.Landing;

        /// <summary>Whether the ship is outside and should be drawn.</summary>
        public bool IsVisible(int ship) => _state[ship] >= PlayerShipState.Idle;

        /// <summary>The ship's id in the world's shared registries.</summary>
        public int RegistryId(int ship) => _world.PlayerBase + ship;

        /// <summary>A ship of this class can be added: below the cap, a military/utility bay fits it, and the population
        /// has its crew.</summary>
        public bool CanSpawn(ShipClassDef def) =>
            def != null && (IsCapital(def) ? Alive < Capacity : CanSpawnBuilt(def)) && _world.Hub.Population >= def.Crew;

        /// <summary>Adds a ship docked inside, taking its crew from the population; it launches at once. Returns its
        /// number, or -1 when it cannot be added.</summary>
        public int Spawn(ShipClassDef def)
        {
            if (!CanSpawn(def) || !_world.Hub.TakeCrew(def.Crew))
            {
                return -1;
            }

            return IsCapital(def) ? SpawnOutside(def, CapitalSpawnPoint(def)) : SpawnBuilt(def);
        }

        /// <summary>A finished ship (its crew already taken) can join: below the cap, and a military/utility bay fits it.</summary>
        internal bool CanSpawnBuilt(ShipClassDef def) => Alive < Capacity && _world.Bays.Any(def.Size, utility: true);

        /// <summary>Adds a finished ship docked inside, crew already taken; it launches at once. -1 when it cannot join.</summary>
        internal int SpawnBuilt(ShipClassDef def)
        {
            if (!CanSpawnBuilt(def))
            {
                return -1;
            }

            var ship = NewShip(def);
            _state[ship] = PlayerShipState.Docked;
            RequestLaunch(ship);
            return ship;
        }

        /// <summary>Queues a move, dock, launch, parade, guard or mine order for the given ships; it applies at the start of the
        /// next step. A move sends the group to the slots of its formation (the first ship's) around the point, facing
        /// the way it travels. Formation, patrol and on-ship orders have their own methods.</summary>
        public void Order(OrderKind kind, IReadOnlyList<int> ships, Vector3 point = default)
        {
            if (kind == OrderKind.Formation || kind == OrderKind.Patrol || kind == OrderKind.OnShip
                || kind == OrderKind.Stance || kind == OrderKind.Attack || kind == OrderKind.Collect)
            {
                throw new ArgumentException($"{kind} needs its own method (SetFormation, Patrol, OrderOnShip, SetStance, Attack, Collect).", nameof(kind));
            }

            Queue(new PendingOrder { Kind = kind, Point = point }, ships);
        }

        /// <summary>Queues a formation change for the given ships.</summary>
        public void SetFormation(IReadOnlyList<int> ships, FormationKind formation)
        {
            Queue(new PendingOrder { Kind = OrderKind.Formation, Formation = formation }, ships);
        }

        /// <summary>Queues a patrol. One waypoint patrols between each ship's spot and the point; more loop through
        /// them, the last back to the first. Each ship keeps its formation offset.</summary>
        public void Patrol(IReadOnlyList<int> ships, IReadOnlyList<Vector3> waypoints)
        {
            if (waypoints == null || waypoints.Count == 0)
            {
                throw new ArgumentException("A patrol needs at least one waypoint.", nameof(waypoints));
            }

            Queue(new PendingOrder { Kind = OrderKind.Patrol, Points = new List<Vector3>(waypoints).ToArray() }, ships);
        }

        /// <summary>Queues the context order for a right click on an own ship: tankers refuel it, others escort it.</summary>
        public void OrderOnShip(IReadOnlyList<int> ships, int target)
        {
            if (target < 0 || target >= Count)
            {
                throw new ArgumentOutOfRangeException(nameof(target), target, "No such ship.");
            }

            Queue(new PendingOrder { Kind = OrderKind.OnShip, Target = target }, ships);
        }

        private void Queue(PendingOrder order, IReadOnlyList<int> ships)
        {
            if (ships == null)
            {
                throw new ArgumentNullException(nameof(ships));
            }

            var copy = new int[ships.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                if (ships[i] < 0 || ships[i] >= Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(ships), ships[i], "No such ship.");
                }

                copy[i] = ships[i];
            }

            order.Ships = copy;
            _orders.Add(order);
        }

        public int CountState(PlayerShipState state)
        {
            var n = 0;
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == state)
                {
                    n++;
                }
            }

            return n;
        }

        internal void BeginStep()
        {
            Array.Copy(Positions, PreviousPositions, Count);
            foreach (var order in _orders)
            {
                switch (order.Kind)
                {
                    case OrderKind.Move:
                        MoveGroup(order.Ships, order.Point);
                        break;
                    case OrderKind.Formation:
                        foreach (var ship in order.Ships)
                        {
                            _formation[ship] = order.Formation;
                        }

                        break;
                    case OrderKind.Patrol:
                    case OrderKind.OnShip:
                    case OrderKind.Guard:
                    case OrderKind.Mine:
                        ApplyMission(order);
                        break;
                    case OrderKind.Stance:
                        foreach (var ship in order.Ships)
                        {
                            ApplyStance(ship, order.Stance);
                        }

                        break;
                    case OrderKind.Attack:
                        foreach (var ship in order.Ships)
                        {
                            ApplyAttack(ship, order.Target);
                        }

                        break;
                    case OrderKind.Collect:
                        foreach (var ship in order.Ships)
                        {
                            ApplyCollect(ship, order.Target);
                        }

                        break;
                    default:
                        foreach (var ship in order.Ships)
                        {
                            Apply(order.Kind, ship, order.Point);
                        }

                        break;
                }
            }

            _orders.Clear();
        }

        internal void HandleReleased(List<int> releasedOutside, List<int> releasedInside)
        {
            foreach (var id in releasedOutside)
            {
                if (id >= _world.PlayerBase && CanTakeOrders(id - _world.PlayerBase))
                {
                    TryDock(id - _world.PlayerBase); // its bay is gone: another one, or hold
                }
            }

            foreach (var id in releasedInside)
            {
                if (id >= _world.PlayerBase && _state[id - _world.PlayerBase] != PlayerShipState.Destroyed)
                {
                    var ship = id - _world.PlayerBase;
                    _state[ship] = PlayerShipState.Docked;
                    if (_hasGoal[ship] || _mission[ship] != ShipMission.None)
                    {
                        RequestLaunch(ship); // another bay, if any
                    }
                }
            }
        }

        internal void OnLaunched(int id, int bay)
        {
            var ship = id - _world.PlayerBase;
            var launch = _world.Bays.Get(bay).Launch.Position;
            Positions[ship] = PreviousPositions[ship] = launch;
            if (_hasGoal[ship])
            {
                _hasGoal[ship] = false;
                FlyTo(ship, _goal[ship]);
                return;
            }

            if (_mission[ship] != ShipMission.None)
            {
                StartMission(ship);
                return;
            }

            // No order: to the ship's parade slot.
            _state[ship] = PlayerShipState.Idle;
            JoinParade(ship);
        }

        internal void OnLanded(int id)
        {
            var ship = id - _world.PlayerBase;
            _state[ship] = PlayerShipState.Docked;
            _fuel[ship] = 1f; // docking refuels, and refills a tanker's cargo
            _fuelCargo[ship] = _class[ship].FuelCargoTanks;
            if (_hasGoal[ship] || _mission[ship] != ShipMission.None || InParade(ship))
            {
                RequestLaunch(ship); // ordered out while landing, or a miner back to work
            }
        }

        internal void StepShips()
        {
            SyncParade();
            AutoAssist();
            LookForEnemies();
            for (var ship = 0; ship < Count; ship++)
            {
                Repair(ship);
                StepShip(ship);
            }

            Separate();
            UpdateHeadings();
        }

        private void Apply(OrderKind kind, int ship, Vector3 point)
        {
            if (!CanTakeOrders(ship))
            {
                return;
            }

            switch (kind)
            {
                case OrderKind.Move:
                    ClearMission(ship);
                    _wantsDock[ship] = false;
                    if (!IsVisible(ship) || _state[ship] == PlayerShipState.Landing)
                    {
                        // Inside, or already in a bay slot: finish landing or launching, then fly to the point.
                        _goal[ship] = point;
                        _hasGoal[ship] = true;
                        if (_state[ship] == PlayerShipState.Docked)
                        {
                            RequestLaunch(ship);
                        }

                        return;
                    }

                    _world.Bays.Cancel(RegistryId(ship));
                    FlyTo(ship, point);
                    break;

                case OrderKind.Dock:
                    ClearMission(ship);
                    _hasGoal[ship] = false;
                    if (_state[ship] == PlayerShipState.WaitingLaunch)
                    {
                        _world.Bays.Cancel(RegistryId(ship));
                        _state[ship] = PlayerShipState.Docked;
                    }
                    else if (IsVisible(ship) && !IsDocking(ship))
                    {
                        TryDock(ship);
                    }

                    break;

                case OrderKind.Launch:
                    if (_state[ship] == PlayerShipState.Docked)
                    {
                        RequestLaunch(ship);
                    }

                    break;

                case OrderKind.Parade:
                    DropFight(ship);
                    JoinParade(ship);
                    break;
            }
        }

        private void RequestLaunch(int ship)
        {
            var bay = _world.Bays.ChooseLaunch(_class[ship].Size, utility: true);
            if (bay < 0)
            {
                return; // no Launch Bay: stays docked
            }

            _world.Bays.RequestLaunch(bay, RegistryId(ship), _class[ship].Size);
            _state[ship] = PlayerShipState.WaitingLaunch;
        }

        /// <summary>Flies to the military/utility bay with the shortest landing; with none it holds in place and
        /// tries again each step.</summary>
        private void TryDock(int ship)
        {
            if (IsCapital(_class[ship]))
            {
                TryBerth(ship);
                return;
            }

            var id = RegistryId(ship);
            var bay = _world.Bays.ChooseLanding(Positions[ship], _class[ship].Speed, _class[ship].Size, utility: true);
            if (bay < 0)
            {
                _wantsDock[ship] = true;
                _state[ship] = PlayerShipState.Idle;
                return;
            }

            _wantsDock[ship] = false;
            _avoid[ship] = _steer[ship] = Vector3.Zero; // the route starts where the ship is, offset included
            _world.Bays.Cancel(id);
            _world.Bays.ReserveLanding(bay, id, _class[ship].Size);
            _route[ship] = FlightPath.Plan(Positions[ship], _world.BayLineSpot(bay, 0), _world.Footprint, _class[ship].Speed,
                _world.BayOutward(bay));
            _state[ship] = PlayerShipState.Inbound;
        }

        private void FlyTo(int ship, Vector3 point)
        {
            _avoid[ship] = _steer[ship] = Vector3.Zero;
            _routeGoal[ship] = point;
            _route[ship] = FlightPath.Plan(Positions[ship], point, _world.Footprint, _class[ship].Speed);
            _state[ship] = PlayerShipState.Moving;
        }

        private struct PendingOrder
        {
            public OrderKind Kind;
            public int[] Ships;
            public Vector3 Point;
            public FormationKind Formation;
            public int Target;
            public Vector3[] Points;
            public Stance Stance;
        }

        private void StepShip(int ship)
        {
            var id = RegistryId(ship);
            switch (_state[ship])
            {
                case PlayerShipState.WaitingLaunch:
                    if (_world.Bays.IsLaunching(id))
                    {
                        _state[ship] = PlayerShipState.Launching;
                    }

                    break;

                case PlayerShipState.Idle:
                    if (_wantsDock[ship])
                    {
                        TryDock(ship);
                    }
                    else if (InParade(ship))
                    {
                        HoldParadeSlot(ship);
                    }
                    else if (_mission[ship] != ShipMission.None)
                    {
                        // A mission on hold (a miner with nowhere to unload) tries again once a second.
                        _timer[ship] -= _dt;
                        if (_timer[ship] <= 0f)
                        {
                            StartMission(ship);
                        }
                    }

                    break;

                case PlayerShipState.Moving:
                case PlayerShipState.Inbound:
                    // Only a ship flying to a point keeps a separation offset. Both steer around wrecks; a docking ship
                    // that arrives with a wreck offset left glides from there onto its landing line spot.
                    Positions[ship] = Steer(ship, Positions[ship],
                        _route[ship].Advance(_dt) + (_state[ship] == PlayerShipState.Moving ? _avoid[ship] : Vector3.Zero));
                    if (!Burn(ship) || !_route[ship].Done)
                    {
                        break;
                    }

                    if (_state[ship] == PlayerShipState.Moving)
                    {
                        _state[ship] = PlayerShipState.Idle;
                        _avoid[ship] = _steer[ship] = Vector3.Zero; // the offset is now part of the held position
                        if (_mission[ship] != ShipMission.None || _trip[ship] != TripNone)
                        {
                            MissionArrived(ship);
                        }
                    }
                    else
                    {
                        _steer[ship] = Vector3.Zero;
                        _world.Bays.ArriveLanding(id);
                        _state[ship] = PlayerShipState.LandingLine;
                    }

                    break;

                case PlayerShipState.LandingLine:
                    if (_world.Bays.IsLanding(id))
                    {
                        _state[ship] = PlayerShipState.Landing;
                        Positions[ship] = _world.GlideIntoBay(id, Positions[ship], _class[ship].Speed);
                        break;
                    }

                    Positions[ship] = _world.Glide(Positions[ship], _world.BayLineSpot(_world.Bays.BayOf(id), _world.Bays.LineIndex(id)));
                    Burn(ship);
                    break;

                case PlayerShipState.Landing:
                    Positions[ship] = _world.GlideIntoBay(id, Positions[ship], _class[ship].Speed);
                    break;

                case PlayerShipState.Engaging:
                    StepFight(ship);
                    break;

                default:
                    StepMission(ship);
                    break;
            }
        }

        /// <summary>Burns one tick of fuel. Returns false when the ship ran dry: it stops where it is.</summary>
        private bool Burn(int ship)
        {
            _fuel[ship] -= _dt / _class[ship].FuelSeconds;
            if (_fuel[ship] > 0f)
            {
                return true;
            }

            _fuel[ship] = 0f;
            _avoid[ship] = _steer[ship] = Vector3.Zero;
            ClearMission(ship);
            _world.Bays.Cancel(RegistryId(ship));
            _wantsDock[ship] = false;
            _hasGoal[ship] = false;
            _rescuer[ship] = -1; // a fresh strand: any earlier rescue was for another spot
            _state[ship] = PlayerShipState.Stranded;
            return false;
        }
    }
}
