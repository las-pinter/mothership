using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Every hittable ship of one step as a sphere, sorted into a hashed grid on the plane (cells of
    /// <see cref="CellSize"/>), so a short segment only meets the bodies in a few cells. Rebuilt each step without
    /// allocating; cells that share a hash bucket only add candidates, which the exact test drops.
    /// </summary>
    internal sealed class BodyGrid
    {
        public const float CellSize = 100f;
        private const int Buckets = 4096; // a power of two

        private readonly int[] _start = new int[Buckets + 1];
        private readonly int[] _fill = new int[Buckets];
        private BodyRef[] _ref = new BodyRef[256];
        private Vector3[] _center = new Vector3[256];
        private float[] _radius = new float[256];
        private bool[] _alive = new bool[256];
        private int[] _bucketOf = new int[256];
        private int[] _sorted = new int[256];

        public int Count { get; private set; }

        /// <summary>The largest radius added since the last <see cref="Clear"/>.</summary>
        public float MaxRadius { get; private set; }

        public BodyRef Ref(int body) => _ref[body];
        public Vector3 Center(int body) => _center[body];
        public float Radius(int body) => _radius[body];
        public bool IsAlive(int body) => _alive[body];

        /// <summary>The body was destroyed during this step: later queries skip it.</summary>
        public void Kill(int body) => _alive[body] = false;

        /// <summary>Takes every hittable ship of the world: player ships and enemies outside, civilians outside.</summary>
        public void Fill(World world)
        {
            Clear();
            var fleet = world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (fleet.IsVisible(ship))
                {
                    Add(new BodyRef(BodyKind.Player, ship), fleet.Positions[ship], Shots.Radius(fleet.ClassOf(ship).Size));
                }
            }

            var enemies = world.Enemies;
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                if (enemies.IsVisible(ship))
                {
                    Add(new BodyRef(BodyKind.Enemy, ship), enemies.Positions[ship], Shots.Radius(enemies.ClassOf(ship).Size));
                }
            }

            var wrecks = world.Wrecks;
            for (var wreck = 0; wreck < wrecks.Count; wreck++)
            {
                if (wrecks.IsAlive(wreck))
                {
                    Add(new BodyRef(BodyKind.Wreck, wreck), wrecks.Positions[wreck], Shots.Radius(wrecks.SizeOf(wreck)));
                }
            }

            var pods = world.Pods;
            for (var pod = 0; pod < pods.Count; pod++)
            {
                if (pods.IsVisible(pod) && pods.SideOf(pod) != PodSide.Civilian)
                {
                    Add(new BodyRef(BodyKind.Pod, pod), pods.Positions[pod], Pods.Radius);
                }
            }

            var hub = world.Hub;
            for (var ship = 0; ship < hub.Count; ship++)
            {
                if (hub.IsVisible(ship))
                {
                    Add(new BodyRef(BodyKind.Civilian, ship), hub.Positions[ship], Hub.CivilianRadius(hub.SizeOf(ship)));
                }
            }

            Build();
        }


        public void Clear()
        {
            Count = 0;
            MaxRadius = 0f;
        }

        public void Add(BodyRef body, Vector3 center, float radius)
        {
            if (Count == _ref.Length)
            {
                var size = Count * 2;
                Array.Resize(ref _ref, size);
                Array.Resize(ref _center, size);
                Array.Resize(ref _radius, size);
                Array.Resize(ref _alive, size);
                Array.Resize(ref _bucketOf, size);
                Array.Resize(ref _sorted, size);
            }

            _ref[Count] = body;
            _center[Count] = center;
            _radius[Count] = radius;
            _alive[Count] = true;
            _bucketOf[Count] = Bucket(Cell(center.X), Cell(center.Z));
            MaxRadius = Math.Max(MaxRadius, radius);
            Count++;
        }

        /// <summary>Sorts the bodies by bucket (counting sort, stable by the order they were added).</summary>
        public void Build()
        {
            Array.Clear(_start, 0, _start.Length);
            for (var i = 0; i < Count; i++)
            {
                _start[_bucketOf[i] + 1]++;
            }

            for (var b = 0; b < Buckets; b++)
            {
                _start[b + 1] += _start[b];
            }

            Array.Copy(_start, _fill, Buckets);
            for (var i = 0; i < Count; i++)
            {
                _sorted[_fill[_bucketOf[i]]++] = i;
            }
        }

        /// <summary>Calls <paramref name="visit"/> for every body in the cells that the box from (minX, minZ) to
        /// (maxX, maxZ) touches. A body may be visited more than once when two of those cells share a bucket.</summary>
        public void Query<T>(float minX, float minZ, float maxX, float maxZ, ref T visit) where T : struct, IBodyVisitor
        {
            int x0 = Cell(minX), x1 = Cell(maxX), z0 = Cell(minZ), z1 = Cell(maxZ);
            for (var x = x0; x <= x1; x++)
            {
                for (var z = z0; z <= z1; z++)
                {
                    var bucket = Bucket(x, z);
                    for (var k = _start[bucket]; k < _start[bucket + 1]; k++)
                    {
                        visit.Visit(_sorted[k]);
                    }
                }
            }
        }

        private static int Cell(float v) => (int)MathF.Floor(v / CellSize);

        private static int Bucket(int x, int z) => (int)(((uint)(x * 73856093) ^ (uint)(z * 19349663)) & (Buckets - 1));
    }

    internal interface IBodyVisitor
    {
        void Visit(int body);
    }
}
