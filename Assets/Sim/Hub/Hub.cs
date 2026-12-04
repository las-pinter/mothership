using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The living hub around the mothership: a fixed population of civilian ships that only grows through
    /// <see cref="AddCivilians"/>. Each civilian flies background traffic or takes the job with the most room:
    /// miners (asteroid to drop-off) and shuttles (dock to dock). Job ships burn fuel, refuel below a threshold,
    /// and strand when empty until a maintenance ship refuels them. The hub reads the ship tree and never
    /// changes it. Fixed step; all randomness from its own seeded generator.
    /// </summary>
    public sealed partial class Hub
    {
        private const byte TargetNone = 0;
        private const byte TargetFacility = 1;
        private const byte TargetAsteroid = 2;
        private const byte TargetPoint = 3;

        private readonly HubConfig _config;
        private readonly ShipTree _tree;
        private readonly SimRandom _random;
        private readonly float _dt;
        private readonly Traffic _traffic;
        private readonly FacilityRegistry _registry;
        private readonly List<Vector3> _asteroids = new List<Vector3>();

        private readonly CivilianRole[] _role;
        private readonly CivilianState[] _state;
        private readonly float[] _speed;
        private readonly float[] _fuel;
        private readonly int[] _cargo;
        private readonly float[] _timer;
        private readonly Route[] _route;
        private readonly byte[] _targetKind;
        private readonly int[] _lastDock;
        private readonly int[] _rescuer;

        private readonly List<int> _released = new List<int>();
        private readonly List<(int Ship, int Node)> _finished = new List<(int Ship, int Node)>();
        private int _treeVersion = -1;
        private bool _needsRebalance = true;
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
            _speed = new float[capacity];
            _fuel = new float[capacity];
            _cargo = new int[capacity];
            _timer = new float[capacity];
            _route = new Route[capacity];
            _targetKind = new byte[capacity];
            _lastDock = new int[capacity];
            _rescuer = new int[capacity];

            _traffic = new Traffic(config.Traffic, capacity, new SimRandom(config.Seed ^ 0x9E3779B97F4A7C15UL));
            _registry = new FacilityRegistry(capacity);
            PlaceAsteroids();
            AddCivilians(config.StartCivilians);
        }

        public long Tick { get; private set; }
        public int Count { get; private set; }
        public int Capacity => _config.MaxCivilians;
        public long Resources { get; private set; }

        /// <summary>Civilian positions after the last step (entries 0..Count-1).</summary>
        public Vector3[] Positions { get; }

        /// <summary>Civilian positions before the last step, for interpolation.</summary>
        public Vector3[] PreviousPositions { get; }

        public IReadOnlyList<Vector3> Asteroids => _asteroids;
        public IReadOnlyList<Lane> Lanes => _traffic.Lanes;
        public FacilityRegistry Facilities => _registry;

        public CivilianRole RoleOf(int ship) => _role[ship];
        public CivilianState StateOf(int ship) => _state[ship];
        public float FuelOf(int ship) => _fuel[ship];
        public int CargoOf(int ship) => _cargo[ship];

        /// <summary>The dock a shuttle was last served at, or -1.</summary>
        public int LastDockOf(int ship) => _lastDock[ship];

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

        /// <summary>Newcomers join the colony: they arrive as traffic and take jobs with room. Returns how many
        /// joined; the population never passes the configured maximum.</summary>
        public int AddCivilians(int count)
        {
            var added = 0;
            var limit = 0.8f * _config.Traffic.HeightBand;
            while (added < count && Count < Capacity)
            {
                var ship = Count++;
                var polar = new Vector3(
                    _random.Range(0f, 2f * MathF.PI),
                    _random.Range(_config.Traffic.TripMinRadius, _config.Traffic.TripMaxRadius),
                    _random.Range(-limit, limit));
                Positions[ship] = PreviousPositions[ship] = Polar.ToWorld(polar);
                _speed[ship] = _random.Range(_config.MinSpeed, _config.MaxSpeed);
                _fuel[ship] = 1f;
                _lastDock[ship] = -1;
                _rescuer[ship] = -1;
                _role[ship] = CivilianRole.Traffic;
                _state[ship] = CivilianState.Traffic;
                _traffic.Join(ship, Positions[ship], _speed[ship]);
                added++;
            }

            if (added > 0)
            {
                _needsRebalance = true;
            }

            return added;
        }

        public void Step()
        {
            Array.Copy(Positions, PreviousPositions, Count);

            if (_tree.Version != _treeVersion)
            {
                _treeVersion = _tree.Version;
                _clearance = _tree.Extent() + _config.ClearanceMargin;
                _released.Clear();
                _registry.Sync(_tree, _released);
                SyncMaintenance();
                _needsRebalance = true;
            }

            if (_needsRebalance)
            {
                _needsRebalance = false;
                Rebalance();
            }

            foreach (var ship in _released)
            {
                if (_role[ship] != CivilianRole.Traffic && _state[ship] != CivilianState.Stranded)
                {
                    Decide(ship);
                }
            }

            _released.Clear();

            _finished.Clear();
            _registry.Step(_dt, _finished);
            foreach (var (ship, node) in _finished)
            {
                ServiceDone(ship, node);
            }

            _traffic.Step(_dt, Positions);

            for (var ship = 0; ship < Count; ship++)
            {
                StepCivilian(ship);
            }

            StepMaintenance();
            Tick++;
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

        /// <summary>Gives each civilian the job with the most room (Q10): demotes job ships beyond the room
        /// their facilities make, then promotes traffic ships while room is left. Stranded ships keep their job.</summary>
        private void Rebalance()
        {
            var room = new[] { 0, _registry.JobRoom(FacilityType.DropOff), _registry.JobRoom(FacilityType.Dock) };
            var count = new[] { 0, CountRole(CivilianRole.Miner), CountRole(CivilianRole.Shuttle) };

            for (var role = 1; role <= 2; role++)
            {
                for (var ship = Count - 1; ship >= 0 && count[role] > room[role]; ship--)
                {
                    if ((int)_role[ship] == role && _state[ship] != CivilianState.Stranded)
                    {
                        Demote(ship);
                        count[role]--;
                    }
                }
            }

            for (var ship = 0; ship < Count; ship++)
            {
                var freeMiners = room[1] - count[1];
                var freeShuttles = room[2] - count[2];
                if (freeMiners <= 0 && freeShuttles <= 0)
                {
                    break;
                }

                if (_role[ship] != CivilianRole.Traffic)
                {
                    continue;
                }

                var role = freeMiners >= freeShuttles ? CivilianRole.Miner : CivilianRole.Shuttle;
                Promote(ship, role);
                count[(int)role]++;
            }
        }

        private void Promote(int ship, CivilianRole role)
        {
            _traffic.Leave(ship);
            _role[ship] = role;
            _cargo[ship] = 0;
            _lastDock[ship] = -1;
            Decide(ship);
        }

        private void Demote(int ship)
        {
            _registry.Cancel(ship);
            _role[ship] = CivilianRole.Traffic;
            _state[ship] = CivilianState.Traffic;
            _cargo[ship] = 0;
            _targetKind[ship] = TargetNone;
            _traffic.Join(ship, Positions[ship], _speed[ship]);
        }
    }
}
