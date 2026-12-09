using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    public enum EnemyState : byte
    {
        /// <summary>Destroyed or cleared; its number is reused by a later enemy.</summary>
        Destroyed,

        /// <summary>Holding position.</summary>
        Idle,

        /// <summary>Flying to a point.</summary>
        Moving,

        /// <summary>Out of fuel: it cannot move again (enemies cannot refuel), but it still fires.</summary>
        Stranded,

        /// <summary>Closing on its target (see EnemyAi.cs).</summary>
        Engaging,
    }

    /// <summary>
    /// The enemy ships, placed on demand from the player's ship classes. They never use bays, docks or crew. They fly
    /// straight, around the mothership's outline, and burn fuel like player ships; at zero they stop for good. At most
    /// <see cref="HubConfig.MaxEnemies"/> live at once; a destroyed enemy's number is reused. Armed enemies pick their
    /// own targets (EnemyAi.cs).
    /// </summary>
    public sealed partial class Enemies
    {
        private readonly World _world;
        private readonly HubConfig _config;
        private readonly float _dt;
        private readonly ShipClassDef[] _class;
        private readonly EnemyState[] _state;
        private readonly float[] _hp;
        private readonly float[] _fuel;
        private readonly FlightPath[] _route;
        private readonly Vector3[] _avoid;
        private readonly Vector3[] _steer;
        private readonly Vector3[] _heading;
        private readonly Vector3[] _push;
        private readonly List<int> _active = new List<int>();
        private int _destroyedCount;

        internal Enemies(World world, HubConfig config)
        {
            _world = world;
            _config = config;
            _dt = config.StepSeconds;
            var capacity = config.MaxEnemies;
            Positions = new Vector3[capacity];
            PreviousPositions = new Vector3[capacity];
            _class = new ShipClassDef[capacity];
            _state = new EnemyState[capacity];
            _hp = new float[capacity];
            _fuel = new float[capacity];
            _route = new FlightPath[capacity];
            _avoid = new Vector3[capacity];
            _steer = new Vector3[capacity];
            _heading = new Vector3[capacity];
            _push = new Vector3[capacity];
            _target = new BodyRef[capacity];
            _retarget = new float[capacity];
            _chaseGoal = new Vector3[capacity];
            _run = new RunPhase[capacity];
        }

        /// <summary>Enemy numbers in use, destroyed ones included: 0..Count-1.</summary>
        public int Count { get; private set; }

        public int Capacity => _config.MaxEnemies;

        /// <summary>Enemies that are not destroyed.</summary>
        public int Alive => Count - _destroyedCount;

        public bool CanSpawn => Alive < Capacity;

        public Vector3[] Positions { get; }
        public Vector3[] PreviousPositions { get; }

        public ShipClassDef ClassOf(int ship) => _class[ship];
        public EnemyState StateOf(int ship) => _state[ship];
        public float HpOf(int ship) => _hp[ship];
        public float FuelOf(int ship) => _fuel[ship];
        public bool IsVisible(int ship) => _state[ship] != EnemyState.Destroyed;

        /// <summary>The way the ship faces on the plane: where it last moved (+X when placed).</summary>
        public Vector3 HeadingOf(int ship) => _heading[ship];

        /// <summary>Places up to <paramref name="count"/> ships of a class in a cluster around the point, full of HP and
        /// fuel, holding. Returns their numbers; fewer, or none, when the cap is reached.</summary>
        public int[] Spawn(ShipClassDef def, int count, Vector3 point)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), count, "Count must not be negative.");

            count = Math.Min(count, Capacity - Alive);
            var spots = Formation.Slots(FormationKind.Cluster, count, point, Vector3.UnitX, Formation.Spacing(def.Size), _config.HeightBand);
            var ships = new int[count];
            for (var i = 0; i < count; i++)
            {
                var ship = NewShip();
                _class[ship] = def;
                _hp[ship] = def.Hp;
                _fuel[ship] = 1f;
                _route[ship] = default;
                _avoid[ship] = _steer[ship] = Vector3.Zero;
                _heading[ship] = Vector3.UnitX;
                _state[ship] = EnemyState.Idle;
                _target[ship] = BodyRef.None;
                _retarget[ship] = 0f; // looks for a target at the next step
                _world.Gunnery.Reset(new BodyRef(BodyKind.Enemy, ship));
                Positions[ship] = PreviousPositions[ship] = spots[i];
                ships[i] = ship;
            }

            return ships;
        }

        /// <summary>Sends ships to the point, each keeping its place relative to the group's centre; a fighting ship
        /// drops its target and picks again once it arrives. Destroyed and stranded ships stay where they are.</summary>
        public void Move(IReadOnlyList<int> ships, Vector3 point)
        {
            var group = new List<int>();
            var centre = Vector3.Zero;
            foreach (var ship in ships)
            {
                if (ship < 0 || ship >= Count) throw new ArgumentOutOfRangeException(nameof(ships), ship, "No such enemy.");
                if ((_state[ship] == EnemyState.Idle || _state[ship] == EnemyState.Moving || _state[ship] == EnemyState.Engaging)
                    && !group.Contains(ship))
                {
                    group.Add(ship);
                    centre += Positions[ship];
                }
            }

            if (group.Count == 0)
            {
                return;
            }

            centre /= group.Count;
            foreach (var ship in group)
            {
                var goal = point + (Positions[ship] - centre);
                _route[ship] = FlightPath.Plan(Positions[ship], goal, _world.Footprint, _class[ship].Speed);
                _avoid[ship] = _steer[ship] = Vector3.Zero;
                _target[ship] = BodyRef.None;
                _state[ship] = EnemyState.Moving;
            }
        }

        /// <summary>Damages an enemy. Returns true when this hit destroys it.</summary>
        public bool Damage(int ship, float amount)
        {
            World.RequireDamage(amount);
            if (ship < 0 || ship >= Count) throw new ArgumentOutOfRangeException(nameof(ship), ship, "No such enemy.");
            if (!IsVisible(ship))
            {
                return false;
            }

            _hp[ship] = Math.Max(0f, _hp[ship] - amount);
            if (_hp[ship] > 0f)
            {
                return false;
            }

            _state[ship] = EnemyState.Destroyed;
            _destroyedCount++;
            _world.ReportDestroyed(new Destruction(BodyKind.Enemy, ship, Positions[ship]));
            return true;
        }

        /// <summary>Removes every enemy at once, for testing: no destructions are reported.</summary>
        public void Clear()
        {
            Array.Clear(_state, 0, Count);
            Count = 0;
            _destroyedCount = 0;
        }

        internal void BeginStep() => Array.Copy(Positions, PreviousPositions, Count);

        internal void Step()
        {
            for (var ship = 0; ship < Count; ship++)
            {
                Think(ship);
                if (_state[ship] == EnemyState.Engaging)
                {
                    Chase(ship);
                    continue;
                }

                if (_state[ship] != EnemyState.Moving)
                {
                    continue;
                }

                Positions[ship] = Steer(ship, Positions[ship], _route[ship].Advance(_dt) + _avoid[ship]);
                if (!Burn(ship))
                {
                    continue;
                }

                if (_route[ship].Done)
                {
                    _state[ship] = EnemyState.Idle;
                    _avoid[ship] = _steer[ship] = Vector3.Zero; // the offset is now part of the held position
                }
            }

            Separate();
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == EnemyState.Engaging && _class[ship].AimsWithHull && TryLocate(_target[ship], Positions[ship], out var aim))
                {
                    if (!FliesRuns(ship, aim)) // a run already turned it
                    {
                        Headings.Face(ref _heading[ship], Positions[ship], aim);
                    }
                }
                else if (IsVisible(ship))
                {
                    Headings.Follow(ref _heading[ship], PreviousPositions[ship], Positions[ship]);
                }
            }
        }

        /// <summary>A route follower's step around wrecks: the push is kept as the ship's wreck offset.</summary>
        private Vector3 Steer(int ship, Vector3 from, Vector3 planned) =>
            _world.Wrecks.Steer(from, planned, Shots.Radius(_class[ship].Size), _class[ship].Speed, _dt, ref _steer[ship]);

        /// <summary>Burns one tick of fuel. Returns false when the ship ran dry: it stops for good.</summary>
        private bool Burn(int ship)
        {
            _fuel[ship] -= _dt / _class[ship].FuelSeconds;
            if (_fuel[ship] > 0f)
            {
                return true;
            }

            _fuel[ship] = 0f;
            _avoid[ship] = _steer[ship] = Vector3.Zero;
            _state[ship] = EnemyState.Stranded;
            return false;
        }

        /// <summary>The player fleet's separation rule among enemies: holding or flying enemies closer than two ship
        /// lengths (of the bigger one) push apart, at most half their speed per step; a flying one keeps the push as a
        /// fading offset from its route.</summary>
        private void Separate()
        {
            _active.Clear();
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == EnemyState.Idle || _state[ship] == EnemyState.Moving || _state[ship] == EnemyState.Engaging)
                {
                    _active.Add(ship);
                    _push[ship] = Vector3.Zero;
                }
            }

            for (var a = 0; a < _active.Count; a++)
            {
                var i = _active[a];
                for (var b = a + 1; b < _active.Count; b++)
                {
                    var j = _active[b];
                    var safe = 2f * Math.Max(Formation.ShipLength(_class[i].Size), Formation.ShipLength(_class[j].Size));
                    var delta = Positions[i] - Positions[j];
                    var distance = delta.Length();
                    if (distance >= safe)
                    {
                        continue;
                    }

                    var away = distance > 1e-3f ? delta / distance : new Vector3(MathF.Cos(i * 2.4f + j), 0f, MathF.Sin(i * 2.4f + j));
                    var push = away * (0.5f * (safe - distance));
                    _push[i] += push;
                    _push[j] -= push;
                }
            }

            foreach (var ship in _active)
            {
                var limit = 0.5f * _class[ship].Speed * _dt;
                var push = _push[ship];
                if (push.LengthSquared() > limit * limit)
                {
                    push = Vector3.Normalize(push) * limit;
                }

                Positions[ship] += push;
                if (_state[ship] == EnemyState.Idle)
                {
                    Positions[ship] = _world.Wrecks.PushOut(Positions[ship], Shots.Radius(_class[ship].Size)); // never left inside a wreck
                }

                if (_state[ship] == EnemyState.Moving)
                {
                    _avoid[ship] = push.LengthSquared() > 0f ? _avoid[ship] + push : World.MoveTowards(_avoid[ship], Vector3.Zero, 0.25f * _class[ship].Speed * _dt);
                }
            }
        }

        private int NewShip()
        {
            if (_destroyedCount == 0)
            {
                return Count++;
            }

            _destroyedCount--;
            return Array.IndexOf(_state, EnemyState.Destroyed, 0, Count); // the lowest free number, for determinism
        }
    }
}
