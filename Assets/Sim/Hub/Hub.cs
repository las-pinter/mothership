using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The living hub around the mothership. Civilians live docked inside and launch through bays. The
    /// population is fixed and grows only through <see cref="AddCivilians"/>: newcomers fly in and dock.
    /// Jobless civilians rest and visit from bay to bay; others take the shuttle job (dock to dock) while docks have
    /// room. Civilians do not mine; they are the crew pool for built ships (<see cref="TakeCrew"/>).
    /// Job ships burn fuel, refuel at depots or by docking, and strand when empty until a maintenance ship
    /// refuels them. The hub lives in a <see cref="World"/>, which owns the registries and the step order; it
    /// never changes the ship tree. Own seeded generator.
    /// </summary>
    public sealed partial class Hub
    {
        private const byte TargetNone = 0;
        private const byte TargetFacility = 1;
        private const byte TargetPoint = 3;
        private const byte TargetBay = 4;
        private const byte TargetDoor = 5;

        private readonly World _world;
        private readonly HubConfig _config;
        private readonly SimRandom _random;
        private readonly float _dt;
        private readonly FacilityRegistry _registry;
        private readonly BayRegistry _bays;

        private readonly CivilianRole[] _role;
        private readonly CivilianState[] _state;
        private readonly SizeClass[] _size;
        private readonly float[] _speed;
        private readonly float[] _fuel;
        private readonly float[] _timer;
        private readonly LaneFlight[] _flight;
        private readonly Vector3[] _steer;
        private readonly byte[] _targetKind;
        private readonly int[] _lastDock;
        private readonly int[] _rescuer;
        private readonly bool[] _crewOnLanding;
        private readonly byte[] _doorsLeft;
        private readonly int[] _door;
        private readonly float[] _allowed;
        private readonly LaneGaps.Entry[] _gapEntries;

        private bool _needsRebalance = true;
        private bool _maintenanceOutOfDate;
        private int _lanesVersion;

        internal Hub(World world, HubConfig config)
        {
            _world = world;
            _config = config;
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
            _hp = new float[capacity];
            _timer = new float[capacity];
            _flight = new LaneFlight[capacity];
            for (var i = 0; i < capacity; i++)
            {
                _flight[i] = new LaneFlight();
            }

            _steer = new Vector3[capacity];
            _targetKind = new byte[capacity];
            _lastDock = new int[capacity];
            _rescuer = new int[capacity];
            _crewOnLanding = new bool[capacity];
            _doorsLeft = new byte[capacity];
            _door = new int[capacity];
            _allowed = new float[capacity];
            _gapEntries = new LaneGaps.Entry[capacity];

            _registry = world.Facilities;
            _bays = world.Bays;
            _maintenanceSlotFree = new bool[config.MaxMaintenanceShips];
            for (var i = 0; i < _maintenanceSlotFree.Length; i++)
            {
                _maintenanceSlotFree[i] = true;
            }

            for (var i = 0; i < config.StartCivilians; i++)
            {
                var ship = NewCivilian();
                _state[ship] = CivilianState.Docked;
                _timer[ship] = _random.Range(0f, config.RestMaxSeconds); // the first launches start at once
            }
        }

        public World World => _world;
        public long Tick => _world.Tick;
        public int Count { get; private set; }
        public int Capacity => _config.MaxCivilians;
        public long Resources => _world.Resources;

        /// <summary>Civilian positions after the last step (entries 0..Count-1; meaningful while visible).</summary>
        public Vector3[] Positions { get; }

        /// <summary>Civilian positions before the last step, for interpolation.</summary>
        public Vector3[] PreviousPositions { get; }

        public IReadOnlyList<Vector3> Asteroids => _world.Asteroids;
        public FacilityRegistry Facilities => _registry;
        public BayRegistry Bays => _bays;

        public CivilianRole RoleOf(int ship) => _role[ship];
        public CivilianState StateOf(int ship) => _state[ship];
        public SizeClass SizeOf(int ship) => _size[ship];
        public float FuelOf(int ship) => _fuel[ship];

        /// <summary>A civilian's length: half a fleet ship's of its size (M6b). Bays, slot times and tunnels still
        /// use the fleet lengths.</summary>
        public static float CivilianLength(SizeClass size) => 0.5f * Formation.ShipLength(size);

        /// <summary>A civilian's body radius for shots and wreck steering.</summary>
        public static float CivilianRadius(SizeClass size) => 0.5f * CivilianLength(size);

        /// <summary>The civilian's cruise speed in metres per second.</summary>
        public float SpeedOf(int ship) => _speed[ship];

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
                if (!IsVisible(ship) && _state[ship] != CivilianState.Retired)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Newcomers join the colony: they fly in from the edge of the area and dock. Returns how many
        /// joined; ships in use (population plus civilians flying home as crew) never pass the configured maximum.</summary>
        public int AddCivilians(int count)
        {
            var added = 0;
            while (added < count && CanAddCivilians)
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

        internal void BeginStep() => Array.Copy(Positions, PreviousPositions, Count);

        /// <summary>The tree changed: maintenance ships follow their docks after the released ships are handled
        /// (so no slot id is reused early), and jobs are rebalanced.</summary>
        internal void TreeChanged()
        {
            _maintenanceOutOfDate = true;
            _needsRebalance = true;
            if (_world.LanesVersion != _lanesVersion)
            {
                _lanesVersion = _world.LanesVersion;
                Replan();
            }
        }

        /// <summary>The lane net changed: every civilian on its way flies on from where it is to the same goal.</summary>
        private void Replan()
        {
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == CivilianState.Flying && !_flight[ship].Done)
                {
                    if (_targetKind[ship] == TargetDoor && _world.Doors.Count == 0)
                    {
                        GoLand(ship); // its door went with a removed part, and no door is left
                    }
                    else if (_targetKind[ship] == TargetDoor)
                    {
                        FlyToDoor(ship, DoorOf(ship)); // by its approach point; a removed door gives way to another
                    }
                    else
                    {
                        Fly(ship, _flight[ship].Destination);
                    }
                }
            }
        }

        /// <summary>Works out how far each civilian on a lane may fly this step, keeping its gap (M6b).</summary>
        private void LimitToLaneGaps()
        {
            var n = 0;
            for (var ship = 0; ship < Count; ship++)
            {
                _allowed[ship] = float.PositiveInfinity;
                var key = _flight[ship].Lane;
                if (_state[ship] != CivilianState.Flying || key < 0)
                {
                    continue;
                }

                var lane = _world.Lanes.Lane(key);
                var along = Vector3.Normalize(lane.To - lane.From);
                _gapEntries[n++] = new LaneGaps.Entry(key, Vector3.Dot(_flight[ship].At - lane.From, along),
                    _config.LaneGapLengths * CivilianLength(_size[ship]), ship);
            }

            LaneGaps.Limit(_gapEntries, n, _allowed);
        }

        /// <summary>Door stops begun since the start (M6b), for the showcase checks.</summary>
        public int DoorStops { get; private set; }

        /// <summary>The planned flight of a civilian, for drawing and tests.</summary>
        public LaneFlight FlightOf(int ship) => _flight[ship];

        internal void AfterSync(List<int> releasedFacility, List<int> releasedOutside, List<int> releasedInside)
        {
            if (_needsRebalance)
            {
                _needsRebalance = false;
                Rebalance();
            }

            HandleReleased(releasedFacility, releasedOutside, releasedInside);
            if (_maintenanceOutOfDate)
            {
                _maintenanceOutOfDate = false;
                SyncMaintenance();
            }
        }

        internal void OnLaunched(int ship, int bay)
        {
            if (ship >= Capacity) { MaintenanceLaunched(ship, bay); } else { Launched(ship, bay); }
        }

        internal void OnLanded(int ship)
        {
            if (ship >= Capacity) { MaintenanceLanded(ship); } else { Landed(ship); }
        }

        internal void StepShips()
        {
            UpdateShelter();
            LimitToLaneGaps();
            for (var ship = 0; ship < Count; ship++)
            {
                FleeIfThreatened(ship);
                StepCivilian(ship);
            }

            StepMaintenance();
        }

        /// <summary>A new civilian takes a retired civilian's slot first, so the population can always refill.</summary>
        private int NewCivilian()
        {
            var ship = _retired > 0 ? TakeRetiredSlot() : Count++;
            var pick = _random.NextFloat();
            _size[ship] = pick < _config.SmallShare ? SizeClass.Small
                : pick < _config.SmallShare + _config.MediumShare ? SizeClass.Medium
                : SizeClass.Large;
            _speed[ship] = _random.Range(_config.MinSpeed, _config.MaxSpeed);
            _fuel[ship] = 1f;
            _hp[ship] = MaxHp(_size[ship]);
            _lastDock[ship] = -1;
            _rescuer[ship] = -1;
            _role[ship] = CivilianRole.Jobless;
            return ship;
        }

        private void HandleReleased(List<int> releasedFacility, List<int> releasedOutside, List<int> releasedInside)
        {
            foreach (var ship in releasedFacility)
            {
                if (ship < Capacity && _role[ship] != CivilianRole.Jobless && _state[ship] != CivilianState.Stranded)
                {
                    Decide(ship);
                }
            }

            foreach (var ship in releasedOutside)
            {
                if (ship >= _world.PlayerBase)
                {
                    continue;
                }

                if (ship >= Capacity)
                {
                    MaintenanceGoLand(ship);
                }
                else if (_state[ship] != CivilianState.Stranded)
                {
                    GoLand(ship);
                }
            }

            foreach (var ship in releasedInside)
            {
                if (ship >= _world.PlayerBase)
                {
                    continue;
                }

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
        }

        /// <summary>Shuttle room for a ship of this size: dock room, and a bay that fits it.</summary>
        private int ShuttleRoom(SizeClass size) => _bays.Any(size, utility: false) ? _registry.JobRoom(FacilityType.Dock) : 0;

        /// <summary>Gives shuttle jobs while docks have room: demotes shuttles beyond the room, then promotes resting
        /// civilians while room is left. Stranded ships keep their job until rescued.</summary>
        private void Rebalance()
        {
            var shuttleRoom = _registry.JobRoom(FacilityType.Dock);
            var shuttles = CountRole(CivilianRole.Shuttle);

            for (var ship = Count - 1; ship >= 0; ship--)
            {
                if (_state[ship] == CivilianState.Stranded)
                {
                    continue;
                }

                if (_role[ship] == CivilianRole.Shuttle && (shuttles > shuttleRoom || !_bays.Any(_size[ship], utility: false)))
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

                if (ShuttleRoom(_size[ship]) - shuttles <= 0)
                {
                    if (shuttleRoom - shuttles <= 0)
                    {
                        break; // no room for anyone
                    }

                    continue; // no room for this ship's size
                }

                _role[ship] = CivilianRole.Shuttle;
                shuttles++;
                _lastDock[ship] = -1;
            }
        }

        /// <summary>A job ends: inside, the ship simply rests; outside, it flies to a bay and docks.</summary>
        private void Demote(int ship)
        {
            _role[ship] = CivilianRole.Jobless;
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
