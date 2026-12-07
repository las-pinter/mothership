using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// What destroyed player and enemy ships leave behind (civilians and the mothership leave none). A wreck stays where
    /// the ship died, facing its last heading, with <see cref="HubConfig.WreckHpShare"/> of the ship's HP. It is solid for
    /// shots and breaks apart at zero HP. A wreck within <see cref="HubConfig.WreckClearRange"/> of the hull is cleared
    /// by the construction drones once no building site needs them. At most <see cref="HubConfig.MaxWrecks"/> exist; a
    /// ship destroyed beyond that leaves none. A gone wreck's number is reused, lowest first.
    /// </summary>
    public sealed partial class Wrecks
    {
        private readonly World _world;
        private readonly HubConfig _config;
        private readonly bool[] _nearHull;
        private readonly bool[] _alive;
        private readonly SizeClass[] _size;
        private readonly BodyKind[] _side;
        private readonly float[] _hp;
        private readonly ShipClassDef[] _class;
        private readonly float[] _workLeft;
        private readonly Vector3[] _heading;

        internal Wrecks(World world, HubConfig config)
        {
            _world = world;
            _config = config;
            var capacity = config.MaxWrecks;
            _nearHull = new bool[capacity];
            Positions = new Vector3[capacity];
            _alive = new bool[capacity];
            _size = new SizeClass[capacity];
            _side = new BodyKind[capacity];
            _hp = new float[capacity];
            _class = new ShipClassDef[capacity];
            _workLeft = new float[capacity];
            _heading = new Vector3[capacity];
        }

        /// <summary>Wreck numbers in use, gone ones included: 0..Count-1.</summary>
        public int Count { get; private set; }

        /// <summary>Wrecks that are still there.</summary>
        public int Alive { get; private set; }

        public Vector3[] Positions { get; }

        public bool IsAlive(int wreck) => _alive[wreck];
        public SizeClass SizeOf(int wreck) => _size[wreck];

        /// <summary>The side of the ship it was (<see cref="BodyKind.Player"/> or <see cref="BodyKind.Enemy"/>).</summary>
        public BodyKind SideOf(int wreck) => _side[wreck];

        /// <summary>The way the ship faced when it died.</summary>
        public Vector3 HeadingOf(int wreck) => _heading[wreck];

        /// <summary>HP left; for the look only (the player is not shown wreck HP).</summary>
        public float HpOf(int wreck) => _hp[wreck];

        /// <summary>The class of the ship it was, for the look.</summary>
        public ShipClassDef ClassOf(int wreck) => _class[wreck];

        /// <summary>The HP it started with; for the look only.</summary>
        public float MaxHpOf(int wreck) => _class[wreck].Hp * _config.WreckHpShare;

        /// <summary>Within <see cref="HubConfig.WreckClearRange"/> of the hull, so the drones clear it (kept up to date
        /// when the hull changes).</summary>
        internal bool NearHull(int wreck) => _nearHull[wreck];

        /// <summary>Drone work still needed to clear it.</summary>
        internal float WorkLeft(int wreck) => _workLeft[wreck];

        internal void Add(BodyKind side, ShipClassDef def, Vector3 position, Vector3 heading)
        {
            if (Alive >= _config.MaxWrecks)
            {
                return;
            }

            var wreck = Count;
            if (Alive < Count)
            {
                wreck = Array.IndexOf(_alive, false, 0, Count); // the lowest free number, for determinism
            }
            else
            {
                Count++;
            }

            _alive[wreck] = true;
            _side[wreck] = side;
            _size[wreck] = def.Size;
            _class[wreck] = def;
            _hp[wreck] = MaxHpOf(wreck);
            _workLeft[wreck] = def.Size == SizeClass.Small ? _config.WreckClearSmall
                : def.Size == SizeClass.Medium ? _config.WreckClearMedium : _config.WreckClearLarge;
            _heading[wreck] = heading;
            Positions[wreck] = position;
            _nearHull[wreck] = IsNearHull(position);
            Alive++;
            _cellsDirty = true;
        }

        /// <summary>The hull changed: which wrecks the drones may clear is worked out again.</summary>
        internal void HullChanged()
        {
            for (var wreck = 0; wreck < Count; wreck++)
            {
                if (_alive[wreck])
                {
                    _nearHull[wreck] = IsNearHull(Positions[wreck]);
                }
            }
        }

        private bool IsNearHull(Vector3 at) => Vector3.Distance(_world.Hull.Closest(at), at) <= _config.WreckClearRange;

        /// <summary>Damages a wreck. Returns true when this hit breaks it apart.</summary>
        public bool Damage(int wreck, float amount)
        {
            World.RequireDamage(amount);
            if (wreck < 0 || wreck >= Count) throw new ArgumentOutOfRangeException(nameof(wreck), wreck, "No such wreck.");
            if (!_alive[wreck])
            {
                return false;
            }

            _hp[wreck] = Math.Max(0f, _hp[wreck] - amount);
            if (_hp[wreck] > 0f)
            {
                return false;
            }

            Remove(wreck);
            return true;
        }

        /// <summary>Drones work on the wreck. Returns true when this work clears it.</summary>
        internal bool AddWork(int wreck, float amount)
        {
            if (!_alive[wreck])
            {
                return false;
            }

            _workLeft[wreck] -= amount;
            if (_workLeft[wreck] > 0f)
            {
                return false;
            }

            Remove(wreck);
            return true;
        }

        /// <summary>Removes every wreck at once, for testing.</summary>
        public void Clear()
        {
            Array.Clear(_alive, 0, Count);
            Count = 0;
            Alive = 0;
            _cellsDirty = true;
            _world.Construction.DropWrecks(-1);
        }

        /// <summary>Gone: its drones drop it at once, so a new wreck that takes the number is not cleared by them.</summary>
        private void Remove(int wreck)
        {
            _alive[wreck] = false;
            Alive--;
            _cellsDirty = true;
            _world.Construction.DropWrecks(wreck);
        }
    }
}
