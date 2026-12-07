using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Projectiles in flight. A shot flies straight at its weapon's speed and expires after its range. Each step it
    /// tests the segment it flew against every hittable body (player ships and enemies outside, civilians outside, the
    /// mothership's part boxes) and hits the first one it meets, of either side. For its first
    /// <see cref="ShooterClearance"/> metres it cannot hit its own shooter (it starts on it; by then it has outrun it, and
    /// a later ship that takes the shooter's number is not shielded). A shot fired from the mothership ignores the
    /// hull until it has left it.
    /// </summary>
    public sealed class Shots
    {
        /// <summary>Metres a shot flies before it can hit the ship that fired it.</summary>
        public const float ShooterClearance = 40f;

        private const float MaxPiece = 0.5f * BodyGrid.CellSize;

        private readonly World _world;
        private readonly float _dt;
        private readonly BodyGrid _grid = new BodyGrid();
        private readonly List<Shot> _shots = new List<Shot>();
        private OrientedBox[] _hull = Array.Empty<OrientedBox>();
        private Vector3 _hullCentre;
        private float _hullRadius;
        private Vector3[] _positions = new Vector3[64];
        private Vector3[] _previous = new Vector3[64];

        internal Shots(World world, HubConfig config)
        {
            _world = world;
            _dt = config.StepSeconds;
        }

        public int Count => _shots.Count;

        /// <summary>Where each shot is after the last step (index order matches <see cref="Count"/>).</summary>
        public Vector3[] Positions => _positions;

        /// <summary>Where each shot was before the last step, for drawing a streak.</summary>
        public Vector3[] PreviousPositions => _previous;

        public BodyRef ShooterOf(int shot) => _shots[shot].Shooter;

        /// <summary>Fires one shot from a point along a direction.</summary>
        public void Fire(BodyRef shooter, Vector3 from, Vector3 direction, WeaponDef weapon)
        {
            if (weapon == null) throw new ArgumentNullException(nameof(weapon));
            var length = direction.Length();
            if (!(length > 1e-6f) || float.IsInfinity(length)) throw new ArgumentException("A shot needs a finite direction.", nameof(direction));
            if (!Finite(from)) throw new ArgumentException("A shot needs a finite start.", nameof(from));

            _shots.Add(new Shot
            {
                Shooter = shooter,
                Position = from,
                Previous = from,
                Velocity = direction / length * weapon.ShotSpeed,
                Left = weapon.Range,
                Damage = weapon.Damage,
                InsideHull = shooter.Kind == BodyKind.Mothership,
            });
            Mirror();
        }

        private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

        /// <summary>The tree changed: the hull's boxes are taken again.</summary>
        internal void HullChanged(ShipTree tree)
        {
            var boxes = new List<OrientedBox>();
            foreach (var node in tree.NodeIds)
            {
                boxes.AddRange(tree.WorldBoxes(node));
            }

            _hull = boxes.ToArray();
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            foreach (var box in _hull)
            {
                var reach = new Vector3(box.HalfExtents.Length());
                min = Vector3.Min(min, box.Center - reach);
                max = Vector3.Max(max, box.Center + reach);
            }

            _hullCentre = _hull.Length > 0 ? 0.5f * (min + max) : Vector3.Zero;
            _hullRadius = _hull.Length > 0 ? 0.5f * Vector3.Distance(min, max) : 0f;
        }

        internal void Step()
        {
            if (_shots.Count == 0)
            {
                return;
            }

            BuildGrid();
            var kept = 0;
            for (var i = 0; i < _shots.Count; i++)
            {
                var shot = _shots[i];
                var start = shot.Position;
                var direction = Vector3.Normalize(shot.Velocity);
                var travel = Math.Min(_dt * shot.Velocity.Length(), shot.Left);
                var hit = false;
                while (travel > 0f && !hit)
                {
                    // Pieces no longer than half a grid cell, so a fast shot never skips a body, a cell or the hull.
                    var piece = Math.Min(travel, MaxPiece);
                    var to = shot.Position + direction * piece;
                    hit = Resolve(ref shot, shot.Position, to);
                    shot.Position = to;
                    shot.Left -= piece;
                    shot.Flown += piece;
                    travel -= piece;
                }

                shot.Previous = start;
                if (!hit && shot.Left > 1e-3f)
                {
                    _shots[kept++] = shot;
                }
            }

            _shots.RemoveRange(kept, _shots.Count - kept);
            Mirror();
        }

        /// <summary>Finds the first body the segment meets and damages it. Returns true when the shot hit.</summary>
        private bool Resolve(ref Shot shot, Vector3 from, Vector3 to)
        {
            var shielded = shot.Flown < ShooterClearance ? shot.Shooter : BodyRef.None;
            var finder = new FirstHit { Grid = _grid, From = from, To = to, Shooter = shielded, Best = float.PositiveInfinity, Body = -1 };
            var r = _grid.MaxRadius;
            _grid.Query(Math.Min(from.X, to.X) - r, Math.Min(from.Z, to.Z) - r, Math.Max(from.X, to.X) + r, Math.Max(from.Z, to.Z) + r, ref finder);

            var hullT = HullHit(from, to);
            if (shot.InsideHull)
            {
                hullT = float.PositiveInfinity; // still on its way out of the hull that fired it
                shot.InsideHull = HullHit(to, to) <= 0f;
            }

            if (finder.Body < 0 && float.IsPositiveInfinity(hullT))
            {
                return false;
            }

            if (hullT <= finder.Best)
            {
                _world.DamageMothership(shot.Damage);
            }
            else
            {
                var body = _grid.Ref(finder.Body);
                var destroyed = body.Kind == BodyKind.Player ? _world.Fleet.Damage(body.Index, shot.Damage)
                    : body.Kind == BodyKind.Enemy ? _world.Enemies.Damage(body.Index, shot.Damage)
                    : _world.Hub.Damage(body.Index, shot.Damage);
                if (destroyed)
                {
                    _grid.Kill(finder.Body); // later shots of this step fly through
                }
            }

            return true;
        }

        /// <summary>The fraction along the segment where it first enters a hull box (0 when it starts inside), or
        /// infinity when it misses every box.</summary>
        private float HullHit(Vector3 from, Vector3 to)
        {
            if (_world.Lost || _hull.Length == 0)
            {
                return float.PositiveInfinity;
            }

            var reach = _hullRadius + Vector3.Distance(from, to);
            if (Vector3.DistanceSquared(from, _hullCentre) > reach * reach)
            {
                return float.PositiveInfinity; // far from the whole hull
            }

            var best = float.PositiveInfinity;
            foreach (var box in _hull)
            {
                var inverse = Quaternion.Conjugate(box.Rotation);
                var a = Vector3.Transform(from - box.Center, inverse);
                var b = Vector3.Transform(to - box.Center, inverse);
                var t = SegmentBox(a, b, box.HalfExtents);
                best = Math.Min(best, t);
            }

            return best;
        }

        /// <summary>Slab test of a segment from a to b against a box centred at the origin.</summary>
        private static float SegmentBox(Vector3 a, Vector3 b, Vector3 half)
        {
            var d = b - a;
            float enter = 0f, exit = 1f;
            for (var axis = 0; axis < 3; axis++)
            {
                var start = axis == 0 ? a.X : axis == 1 ? a.Y : a.Z;
                var delta = axis == 0 ? d.X : axis == 1 ? d.Y : d.Z;
                var h = axis == 0 ? half.X : axis == 1 ? half.Y : half.Z;
                if (MathF.Abs(delta) < 1e-9f)
                {
                    if (start < -h || start > h)
                    {
                        return float.PositiveInfinity;
                    }

                    continue;
                }

                var t1 = (-h - start) / delta;
                var t2 = (h - start) / delta;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                }

                enter = Math.Max(enter, t1);
                exit = Math.Min(exit, t2);
                if (enter > exit)
                {
                    return float.PositiveInfinity;
                }
            }

            return enter;
        }

        private void BuildGrid()
        {
            _grid.Clear();
            var fleet = _world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (fleet.IsVisible(ship))
                {
                    _grid.Add(new BodyRef(BodyKind.Player, ship), fleet.Positions[ship], Radius(fleet.ClassOf(ship).Size));
                }
            }

            var enemies = _world.Enemies;
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                if (enemies.IsVisible(ship))
                {
                    _grid.Add(new BodyRef(BodyKind.Enemy, ship), enemies.Positions[ship], Radius(enemies.ClassOf(ship).Size));
                }
            }

            var hub = _world.Hub;
            for (var ship = 0; ship < hub.Count; ship++)
            {
                if (hub.IsVisible(ship))
                {
                    _grid.Add(new BodyRef(BodyKind.Civilian, ship), hub.Positions[ship], Radius(hub.SizeOf(ship)));
                }
            }

            _grid.Build();
        }

        /// <summary>A body's hit sphere: half its ship length.</summary>
        internal static float Radius(SizeClass size) => 0.5f * Formation.ShipLength(size);

        private void Mirror()
        {
            if (_positions.Length < _shots.Count)
            {
                var size = Math.Max(_shots.Count, _positions.Length * 2);
                Array.Resize(ref _positions, size);
                Array.Resize(ref _previous, size);
            }

            for (var i = 0; i < _shots.Count; i++)
            {
                _positions[i] = _shots[i].Position;
                _previous[i] = _shots[i].Previous;
            }
        }

        private struct Shot
        {
            public BodyRef Shooter;
            public Vector3 Position;
            public Vector3 Previous;
            public Vector3 Velocity;
            public float Left;
            public float Flown;
            public float Damage;
            public bool InsideHull;
        }

        /// <summary>The nearest body along a segment, by the fraction where the segment first touches its sphere.</summary>
        private struct FirstHit : IBodyVisitor
        {
            public BodyGrid Grid;
            public Vector3 From;
            public Vector3 To;
            public BodyRef Shooter;
            public float Best;
            public int Body;

            public void Visit(int body)
            {
                if (!Grid.IsAlive(body) || Grid.Ref(body).Equals(Shooter))
                {
                    return;
                }

                var t = SegmentSphere(From, To, Grid.Center(body), Grid.Radius(body));
                if (t < Best || (t == Best && body < Body))
                {
                    Best = t;
                    Body = body;
                }
            }

            private static float SegmentSphere(Vector3 a, Vector3 b, Vector3 center, float radius)
            {
                var d = b - a;
                var f = a - center;
                var c = Vector3.Dot(f, f) - radius * radius;
                if (c <= 0f)
                {
                    return 0f; // starts inside
                }

                var dd = Vector3.Dot(d, d);
                var bb = Vector3.Dot(f, d);
                if (dd < 1e-12f || bb >= 0f)
                {
                    return float.PositiveInfinity; // moving away
                }

                var disc = bb * bb - dd * c;
                if (disc < 0f)
                {
                    return float.PositiveInfinity;
                }

                var t = (-bb - MathF.Sqrt(disc)) / dd;
                return t <= 1f ? t : float.PositiveInfinity;
            }
        }
    }
}
