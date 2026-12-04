using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The living hub around the mothership. Civilians live docked inside and launch through bays. The
    /// population is fixed and grows only through <see cref="AddCivilians"/>: newcomers fly in and dock.
    /// Jobless civilians rest and visit from bay to bay; others take the job with the most room: miners
    /// (stand-ins until built miners exist; they use military/utility bays) and shuttles (dock to dock).
    /// Job ships burn fuel, refuel at depots or by docking, and strand when empty until a maintenance ship
    /// refuels them. The hub reads the ship tree and never changes it. Fixed step, own seeded generator.
    /// </summary>
    public sealed partial class Hub
    {
        private const byte TargetNone = 0;
        private const byte TargetFacility = 1;
        private const byte TargetAsteroid = 2;
        private const byte TargetPoint = 3;
        private const byte TargetBay = 4;

        private readonly HubConfig _config;
        private readonly ShipTree _tree;
        private readonly SimRandom _random;
        private readonly float _dt;
        private readonly FacilityRegistry _registry;
        private readonly BayRegistry _bays;
        private readonly List<Vector3> _asteroids = new List<Vector3>();

        private readonly CivilianRole[] _role;
        private readonly CivilianState[] _state;
        private readonly SizeClass[] _size;
        private readonly float[] _speed;
        private readonly float[] _fuel;
        private readonly int[] _cargo;
        private readonly float[] _timer;
        private readonly Route[] _route;
        private readonly byte[] _targetKind;
        private readonly int[] _lastDock;
        private readonly int[] _rescuer;

        private readonly List<int> _releasedFacility = new List<int>();
        private readonly List<int> _releasedOutside = new List<int>();
        private readonly List<int> _releasedInside = new List<int>();
        private readonly List<(int Ship, int Node)> _served = new List<(int Ship, int Node)>();
        private readonly List<(int Ship, int Bay)> _launched = new List<(int Ship, int Bay)>();
        private readonly List<(int Ship, int Bay)> _landed = new List<(int Ship, int Bay)>();
        private int _treeVersion = -1;
        private bool _needsRebalance = true;
        private bool _maintenanceOutOfDate;
        private float _clearance;

        public Hub(HubConfig config, ShipTree tree)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _tree = tree ?? throw new ArgumentNullException(nameof(tree));
            config.Validate();
            _random = new SimRandom(config.Seed);
            _dt = config.StepSeconds;

            var capacity = config.MaxCivilians;
            Positions = new Vector3[capacity];
            PreviousPositions = new Vector3[capacity];
            _role = new CivilianRole[capacity];
            _state = new CivilianState[capacity];
            _size = new SizeClass[capacity];
            _speed = new float[capacity];
            _fuel = new float[capacity];
            _cargo = new int[capacity];
            _timer = new float[capacity];
            _route = new Route[capacity];
            _targetKind = new byte[capacity];
            _lastDock = new int[capacity];
            _rescuer = new int[capacity];

            _registry = new FacilityRegistry(capacity);
            _bays = new BayRegistry(capacity + config.MaxMaintenanceShips);
            _maintenanceSlotFree = new bool[config.MaxMaintenanceShips];
            for (var i = 0; i < _maintenanceSlotFree.Length; i++)
            {
                _maintenanceSlotFree[i] = true;
            }

            PlaceAsteroids();
            for (var i = 0; i < config.StartCivilians; i++)
            {
                var ship = NewCivilian();
                _state[ship] = CivilianState.Docked;
                _timer[ship] = _random.Range(0f, config.RestMaxSeconds); // the first launches start at once
            }
        }

        public long Tick { get; private set; }
        public int Count { get; private set; }
        public int Capacity => _config.MaxCivilians;
        public long Resources { get; private set; }

        /// <summary>Civilian positions after the last step (entries 0..Count-1; meaningful while visible).</summary>
        public Vector3[] Positions { get; }

        /// <summary>Civilian positions before the last step, for interpolation.</summary>
        public Vector3[] PreviousPositions { get; }

        public IReadOnlyList<Vector3> Asteroids => _asteroids;
        public FacilityRegistry Facilities => _registry;
        public BayRegistry Bays => _bays;

        public CivilianRole RoleOf(int ship) => _role[ship];
        public CivilianState StateOf(int ship) => _state[ship];
        public SizeClass SizeOf(int ship) => _size[ship];
        public float FuelOf(int ship) => _fuel[ship];
        public int CargoOf(int ship) => _cargo[ship];

        /// <summary>The dock a shuttle was last served at, or -1.</summary>
        public int LastDockOf(int ship) => _lastDock[ship];

        /// <summary>Whether the civilian is outside the mothership and should be drawn.</summary>
        public bool IsVisible(int ship) => _state[ship] >= CivilianState.Flying;

        public int CountRole(CivilianRole role)
        {
            var n = 0;
            for (var ship = 0; ship < Count; ship++)
            {
                if (_role[ship] == role)
                {
                    n++;
                }
            }

            return n;
        }

        public int CountState(CivilianState state)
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

        /// <summary>Civilians inside the mothership (docked, waiting to launch, or launching).</summary>
        public int CountInside()
        {
            var n = 0;
            for (var ship = 0; ship < Count; ship++)
            {
                if (!IsVisible(ship))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Newcomers join the colony: they fly in from the edge of the area and dock. Returns how many
        /// joined; the population never passes the configured maximum.</summary>
        public int AddCivilians(int count)
        {
            var added = 0;
            while (added < count && Count < Capacity)
            {
                var ship = NewCivilian();
                var angle = _random.Range(0f, 2f * MathF.PI);
                var height = _random.Range(-0.5f, 0.5f) * _config.HeightBand;
                Positions[ship] = PreviousPositions[ship] = Polar.ToWorld(new Vector3(angle, _config.ArrivalRadius, height));
                _state[ship] = CivilianState.Flying;
                GoLand(ship);
                added++;
            }

            return added;
        }

        public void Step()
        {
            Array.Copy(Positions, PreviousPositions, Count);
            SyncWithTree();

            if (_needsRebalance)
            {
                _needsRebalance = false;
                Rebalance();
            }

            HandleReleased();
            if (_maintenanceOutOfDate)
            {
                _maintenanceOutOfDate = false;
                SyncMaintenance();
            }

            _served.Clear();
            _registry.Step(_dt, _served);
            foreach (var (ship, node) in _served)
            {
                ServiceDone(ship, node);
            }

            _launched.Clear();
            _landed.Clear();
            _bays.Step(_dt, _launched, _landed);
            foreach (var (ship, bay) in _launched)
            {
                if (ship >= Capacity) { MaintenanceLaunched(ship, bay); } else { Launched(ship, bay); }
            }

            foreach (var (ship, _) in _landed)
            {
                if (ship >= Capacity) { MaintenanceLanded(ship); } else { Landed(ship); }
            }

            for (var ship = 0; ship < Count; ship++)
            {
                StepCivilian(ship);
            }

            StepMaintenance();
            Tick++;
        }

        private int NewCivilian()
        {
            var ship = Count++;
            var pick = _random.NextFloat();
            _size[ship] = pick < _config.SmallShare ? SizeClass.Small
                : pick < _config.SmallShare + _config.MediumShare ? SizeClass.Medium
                : SizeClass.Large;
            _speed[ship] = _random.Range(_config.MinSpeed, _config.MaxSpeed);
            _fuel[ship] = 1f;
            _lastDock[ship] = -1;
            _rescuer[ship] = -1;
            _role[ship] = CivilianRole.Jobless;
            return ship;
        }

        private void SyncWithTree()
        {
            if (_tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = _tree.Version;
            _clearance = _tree.Extent() + _config.ClearanceMargin;
            _registry.Sync(_tree, _releasedFacility);
            _bays.Sync(_tree, _releasedOutside, _releasedInside);
            _maintenanceOutOfDate = true; // synced after the released ships are handled, so no slot id is reused early
            _needsRebalance = true;
        }

        private void HandleReleased()
        {
            foreach (var ship in _releasedFacility)
            {
                if (_role[ship] != CivilianRole.Jobless && _state[ship] != CivilianState.Stranded)
                {
                    Decide(ship);
                }
            }

            foreach (var ship in _releasedOutside)
            {
                if (ship >= Capacity)
                {
                    MaintenanceGoLand(ship);
                }
                else if (_state[ship] != CivilianState.Stranded)
                {
                    GoLand(ship);
                }
            }

            foreach (var ship in _releasedInside)
            {
                if (ship >= Capacity)
                {
                    MaintenanceReleasedInside(ship);
                }
                else
                {
                    _state[ship] = CivilianState.Docked; // asks for another bay on its next tick
                    _timer[ship] = 0f;
                }
            }

            _releasedFacility.Clear();
            _releasedOutside.Clear();
            _releasedInside.Clear();
        }

        private void PlaceAsteroids()
        {
            for (var field = 0; field < _config.AsteroidFields; field++)
            {
                var angle = 2f * MathF.PI * (field + _random.Range(0f, 0.5f)) / _config.AsteroidFields;
                var radius = _random.Range(_config.FieldMinRadius, _config.FieldMaxRadius);
                var centre = Polar.ToWorld(new Vector3(angle, radius, 0f));
                for (var i = 0; i < _config.AsteroidsPerField; i++)
                {
                    var offset = new Vector3(
                        _random.Range(-1f, 1f) * _config.FieldSpread,
                        _random.Range(-0.5f, 0.5f) * _config.FieldSpread,
                        _random.Range(-1f, 1f) * _config.FieldSpread);
                    _asteroids.Add(centre + offset);
                }
            }
        }

        /// <summary>Job room per role for a ship of this size: miners need drop-off room and a military/utility bay
        /// that fits them, shuttles dock room and any bay that fits them.</summary>
        private int Room(CivilianRole role, SizeClass size)
        {
            switch (role)
            {
                case CivilianRole.Miner:
                    return _bays.Any(size, utility: true) ? _registry.JobRoom(FacilityType.DropOff) : 0;
                case CivilianRole.Shuttle:
                    return _bays.Any(size, utility: false) ? _registry.JobRoom(FacilityType.Dock) : 0;
                default:
                    return 0;
            }
        }

        /// <summary>Gives civilians the job with the most room: demotes job ships beyond the room, then
        /// promotes resting civilians while room is left. Stranded ships keep their job until rescued.</summary>
        private void Rebalance()
        {
            var minerRoom = _registry.JobRoom(FacilityType.DropOff);
            var shuttleRoom = _registry.JobRoom(FacilityType.Dock);
            var miners = CountRole(CivilianRole.Miner);
            var shuttles = CountRole(CivilianRole.Shuttle);

            for (var ship = Count - 1; ship >= 0; ship--)
            {
                if (_state[ship] == CivilianState.Stranded)
                {
                    continue;
                }

                if (_role[ship] == CivilianRole.Miner && (miners > minerRoom || !_bays.Any(_size[ship], utility: true)))
                {
                    Demote(ship);
                    miners--;
                }
                else if (_role[ship] == CivilianRole.Shuttle && (shuttles > shuttleRoom || !_bays.Any(_size[ship], utility: false)))
                {
                    Demote(ship);
                    shuttles--;
                }
            }

            for (var ship = 0; ship < Count; ship++)
            {
                if (_role[ship] != CivilianRole.Jobless || _state[ship] != CivilianState.Docked)
                {
                    continue;
                }

                var freeMiners = Room(CivilianRole.Miner, _size[ship]) - miners;
                var freeShuttles = Room(CivilianRole.Shuttle, _size[ship]) - shuttles;
                if (freeMiners <= 0 && freeShuttles <= 0)
                {
                    if (minerRoom - miners <= 0 && shuttleRoom - shuttles <= 0)
                    {
                        break; // no room for anyone
                    }

                    continue; // no room for this ship's size
                }

                if (freeMiners >= freeShuttles)
                {
                    _role[ship] = CivilianRole.Miner;
                    miners++;
                }
                else
                {
                    _role[ship] = CivilianRole.Shuttle;
                    shuttles++;
                }

                _cargo[ship] = 0;
                _lastDock[ship] = -1;
            }
        }

        /// <summary>A job ends: inside, the ship simply rests; outside, it flies to a bay and docks.</summary>
        private void Demote(int ship)
        {
            _role[ship] = CivilianRole.Jobless;
            _cargo[ship] = 0;
            _registry.Cancel(ship);
            switch (_state[ship])
            {
                case CivilianState.Docked:
                    _timer[ship] = RestTime();
                    break;
                case CivilianState.WaitingLaunch:
                case CivilianState.Launching:
                    break; // it launches as a visitor
                case CivilianState.LandingLine:
                case CivilianState.Landing:
                    break; // already landing
                default:
                    if (_targetKind[ship] != TargetBay)
                    {
                        GoLand(ship);
                    }

                    break;
            }
        }

        private float RestTime() => _random.Range(_config.RestMinSeconds, _config.RestMaxSeconds);
    }
}
