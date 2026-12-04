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
        private readonly Route[] _route;
        private readonly Vector3[] _goal;
        private readonly bool[] _hasGoal;
        private readonly bool[] _wantsDock;
        private readonly FormationKind[] _formation;
        private readonly Vector3[] _avoid;
        private readonly Vector3[] _push;
        private readonly List<int> _active = new List<int>();
        private readonly List<(OrderKind Kind, int[] Ships, Vector3 Point, FormationKind Formation)> _orders =
            new List<(OrderKind, int[], Vector3, FormationKind)>();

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
            _route = new Route[capacity];
            _goal = new Vector3[capacity];
            _hasGoal = new bool[capacity];
            _wantsDock = new bool[capacity];
            _formation = new FormationKind[capacity];
            _avoid = new Vector3[capacity];
            _push = new Vector3[capacity];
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

        /// <summary>A ship of this class can be added: below the cap, and a military/utility bay fits it.</summary>
        public bool CanSpawn(ShipClassDef def) =>
            def != null && Count < Capacity && _world.Bays.Any(def.Size, utility: true);

        /// <summary>Adds a ship docked inside; it launches at once. Returns its number, or -1 when it cannot be added.</summary>
        public int Spawn(ShipClassDef def)
        {
            if (!CanSpawn(def))
            {
                return -1;
            }

            var ship = Count++;
            _class[ship] = def;
            _fuel[ship] = 1f;
            _state[ship] = PlayerShipState.Docked;
            RequestLaunch(ship);
            return ship;
        }

        /// <summary>Queues an order for the given ships; it applies at the start of the next step. A move sends the
        /// group to the slots of its formation (the first ship's) around the point, facing the way it travels.</summary>
        public void Order(OrderKind kind, IReadOnlyList<int> ships, Vector3 point = default)
        {
            Queue(kind, ships, point, default);
        }

        /// <summary>Queues a formation change for the given ships.</summary>
        public void SetFormation(IReadOnlyList<int> ships, FormationKind formation)
        {
            Queue(OrderKind.Formation, ships, default, formation);
        }

        private void Queue(OrderKind kind, IReadOnlyList<int> ships, Vector3 point, FormationKind formation)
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

            _orders.Add((kind, copy, point, formation));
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
            foreach (var (kind, ships, point, formation) in _orders)
            {
                if (kind == OrderKind.Move)
                {
                    MoveGroup(ships, point);
                    continue;
                }

                foreach (var ship in ships)
                {
                    if (kind == OrderKind.Formation)
                    {
                        _formation[ship] = formation;
                    }
                    else
                    {
                        Apply(kind, ship, point);
                    }
                }
            }

            _orders.Clear();
        }

        internal void HandleReleased(List<int> releasedOutside, List<int> releasedInside)
        {
            foreach (var id in releasedOutside)
            {
                if (id >= _world.PlayerBase && _state[id - _world.PlayerBase] != PlayerShipState.Stranded)
                {
                    TryDock(id - _world.PlayerBase); // its bay is gone: another one, or hold
                }
            }

            foreach (var id in releasedInside)
            {
                if (id >= _world.PlayerBase)
                {
                    var ship = id - _world.PlayerBase;
                    _state[ship] = PlayerShipState.Docked;
                    if (_hasGoal[ship])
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

            // Straight out of the bay to a spot just in front of it, then hold.
            var exit = launch + _world.BayOutward(bay) * (_config.ApproachDistance + 2f * _config.LineSpacing);
            _route[ship] = Route.Plan(launch, exit, 0f, _class[ship].Speed);
            _state[ship] = PlayerShipState.Moving;
        }

        internal void OnLanded(int id)
        {
            var ship = id - _world.PlayerBase;
            _state[ship] = PlayerShipState.Docked;
            _fuel[ship] = 1f; // docking refuels
            if (_hasGoal[ship])
            {
                RequestLaunch(ship); // it was ordered out while landing
            }
        }

        internal void StepShips()
        {
            for (var ship = 0; ship < Count; ship++)
            {
                StepShip(ship);
            }

            Separate();
        }

        private void Apply(OrderKind kind, int ship, Vector3 point)
        {
            if (_state[ship] == PlayerShipState.Stranded)
            {
                return; // it cannot move until refuelled
            }

            switch (kind)
            {
                case OrderKind.Move:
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
            var id = RegistryId(ship);
            var bay = _world.Bays.ChooseLanding(Positions[ship], _class[ship].Speed, _class[ship].Size, utility: true);
            if (bay < 0)
            {
                _wantsDock[ship] = true;
                _state[ship] = PlayerShipState.Idle;
                return;
            }

            _wantsDock[ship] = false;
            _avoid[ship] = Vector3.Zero; // the route starts where the ship is, offset included
            _world.Bays.Cancel(id);
            _world.Bays.ReserveLanding(bay, id, _class[ship].Size);
            _route[ship] = Route.Plan(Positions[ship], _world.BayLineSpot(bay, 0), _world.Clearance, _class[ship].Speed);
            _state[ship] = PlayerShipState.Inbound;
        }

        private void FlyTo(int ship, Vector3 point)
        {
            _avoid[ship] = Vector3.Zero;
            _route[ship] = Route.Plan(Positions[ship], point, _world.Clearance, _class[ship].Speed);
            _state[ship] = PlayerShipState.Moving;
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

                    break;

                case PlayerShipState.Moving:
                case PlayerShipState.Inbound:
                    // Only a ship flying to a point keeps a separation offset; docking ships follow their route exactly.
                    Positions[ship] = _route[ship].Advance(_dt) + (_state[ship] == PlayerShipState.Moving ? _avoid[ship] : Vector3.Zero);
                    if (!Burn(ship) || !_route[ship].Done)
                    {
                        break;
                    }

                    if (_state[ship] == PlayerShipState.Moving)
                    {
                        _state[ship] = PlayerShipState.Idle;
                        _avoid[ship] = Vector3.Zero; // the offset is now part of the held position
                    }
                    else
                    {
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
            _avoid[ship] = Vector3.Zero;
            _world.Bays.Cancel(RegistryId(ship));
            _wantsDock[ship] = false;
            _hasGoal[ship] = false;
            _state[ship] = PlayerShipState.Stranded;
            return false;
        }
    }
}
