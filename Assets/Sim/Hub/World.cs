using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Everything around one ship tree that the autonomous hub and the player fleet share: the facility and bay
    /// registries, the asteroid fields, the resource counter and the step order. It holds the <see cref="Hub"/> and the
    /// player <see cref="Fleet"/>. Ship ids in the registries come
    /// in fixed ranges: civilians from 0, then maintenance ships, then player ships.
    /// </summary>
    public sealed partial class World
    {
        private readonly HubConfig _config;
        private readonly SimRandom _random;
        private readonly List<Vector3> _asteroids = new List<Vector3>();
        private readonly List<int> _releasedFacility = new List<int>();
        private readonly List<int> _releasedOutside = new List<int>();
        private readonly List<int> _releasedInside = new List<int>();
        private readonly List<(int Ship, int Node)> _served = new List<(int Ship, int Node)>();
        private readonly List<(int Ship, int Bay)> _launched = new List<(int Ship, int Bay)>();
        private readonly List<(int Ship, int Bay)> _landed = new List<(int Ship, int Bay)>();
        private int _treeVersion = -1;

        public World(HubConfig config, ShipTree tree)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            Tree = tree ?? throw new ArgumentNullException(nameof(tree));
            config.Validate();
            _random = new SimRandom(config.Seed ^ 0x9E3779B97F4A7C15UL);
            StepSeconds = config.StepSeconds;
            MothershipHp = config.MothershipHp;
            MaintenanceBase = config.MaxCivilians;
            PlayerBase = MaintenanceBase + config.MaxMaintenanceShips;
            var ids = PlayerBase + config.MaxPlayerShips;
            Facilities = new FacilityRegistry(ids);
            Bays = new BayRegistry(ids);
            PlaceAsteroids();
            Hub = new Hub(this, config);
            Fleet = new Fleet(this, config);
            Enemies = new Enemies(this, config);
            Wrecks = new Wrecks(this, config);
            PodBase = PlayerBase + config.MaxPlayerShips;
            Pods = new Pods(this, config);
            Construction = new Construction(tree, config) { World = this };
            Production = new Production(this);
            Shots = new Shots(this, config);
            Gunnery = new Gunnery(this, config);
            SyncTree(); // bays and facilities are known before the first step
        }

        public ShipTree Tree { get; }
        public FacilityRegistry Facilities { get; }
        public BayRegistry Bays { get; }
        public Hub Hub { get; }
        public Fleet Fleet { get; }
        public Enemies Enemies { get; }
        public Shots Shots { get; }
        public Gunnery Gunnery { get; }
        public Wrecks Wrecks { get; }
        public Pods Pods { get; }

        /// <summary>First maintenance-target id of the escape pods (they use no registry; only rescue needs an id).</summary>
        public int PodBase { get; }

        /// <summary>The mothership's part boxes, for hits and lines of fire.</summary>
        internal HullShape Hull { get; } = new HullShape();
        public Construction Construction { get; }
        public Production Production { get; }
        public long Tick { get; private set; }
        public long Resources { get; private set; }
        public float StepSeconds { get; }
        public IReadOnlyList<Vector3> Asteroids => _asteroids;

        /// <summary>Routes stay this far from the centre until their final straight approach.</summary>
        public float Clearance { get; private set; }

        /// <summary>The mothership's outline on the plane, grown by the skirt margin; player ships fly around it.</summary>
        public System.Numerics.Vector2[] Footprint { get; private set; } = System.Array.Empty<System.Numerics.Vector2>();

        /// <summary>The civilian doors (M6b) of the hull and its built parts.</summary>
        public IReadOnlyList<InstalledDoor> Doors { get; private set; } = System.Array.Empty<InstalledDoor>();

        /// <summary>The civilian lane net (M6b) of the finished hull and parts.</summary>
        public LaneNet Lanes { get; private set; }

        /// <summary>Counts the times the lane net changed; flying civilians re-plan when it moves on.</summary>
        public int LanesVersion { get; private set; }

        /// <summary>First registry id of the maintenance ships; civilians use 0 up to here.</summary>
        public int MaintenanceBase { get; }

        /// <summary>First registry id of the player ships.</summary>
        public int PlayerBase { get; }

        internal void AddResources(int amount) => Resources += amount;

        public void Step()
        {
            _destroyed.Clear();
            Hub.BeginStep();
            Fleet.BeginStep(); // queued orders apply now
            Enemies.BeginStep();
            Pods.BeginStep();
            SyncTree();
            Hub.AfterSync(_releasedFacility, _releasedOutside, _releasedInside);
            Fleet.HandleReleased(_releasedOutside, _releasedInside);
            Fleet.OnFacilityReleased(_releasedFacility);
            _releasedFacility.Clear();
            _releasedOutside.Clear();
            _releasedInside.Clear();

            _served.Clear();
            Facilities.Step(StepSeconds, _served);
            foreach (var (ship, node) in _served)
            {
                if (ship < PlayerBase)
                {
                    Hub.ServiceDone(ship, node);
                }
                else
                {
                    Fleet.OnServed(ship, node);
                }
            }

            _launched.Clear();
            _landed.Clear();
            Bays.Step(StepSeconds, _launched, _landed);
            foreach (var (ship, bay) in _launched)
            {
                if (ship < PlayerBase)
                {
                    Hub.OnLaunched(ship, bay);
                }
                else
                {
                    Fleet.OnLaunched(ship, bay);
                }
            }

            foreach (var (ship, _) in _landed)
            {
                if (ship < PlayerBase)
                {
                    Hub.OnLanded(ship);
                }
                else
                {
                    Fleet.OnLanded(ship);
                }
            }

            Hub.StepShips();
            Fleet.StepShips();
            Enemies.Step();
            Pods.Step();
            Gunnery.Step(); // bodies are sorted for the step, weapons fire
            Shots.Step();
            Construction.Step(StepSeconds); // a site built now switches on at the next step's sync
            Production.Step(StepSeconds);
            Tick++;
        }

        private void SyncTree()
        {
            if (Tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = Tree.Version;
            Clearance = Tree.Extent() + _config.ClearanceMargin;
            Footprint = Mothership.Sim.Footprint.Of(Tree, _config.SkirtMargin);
            Doors = Tree.Doors();
            var lanes = LaneNet.Build(Tree, _config.LaneDistance, _config.LaneSpacing);
            if (!lanes.SameAs(Lanes))
            {
                Lanes = lanes; // a placed construction site leaves the net as it is
                LanesVersion++;
            }
            Hull.Take(Tree);
            Gunnery?.HullChanged();
            Wrecks?.HullChanged();
            Facilities.Sync(Tree, _releasedFacility);
            Bays.Sync(Tree, _releasedOutside, _releasedInside);
            Hub.TreeChanged();
        }

        /// <summary>A random rock in the field nearest to a point (by the field's first rock).</summary>
        internal Vector3 NearestAsteroid(Vector3 from, SimRandom random)
        {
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

            var rock = Math.Min(perField - 1, (int)(random.NextFloat() * perField));
            return _asteroids[bestField * perField + rock];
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
    }
}
