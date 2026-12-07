using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Projectiles in flight. A shot flies straight at its weapon's speed and expires after its range. Each step it
    /// tests the segment it flew against the solid bodies (player ships and enemies outside, wrecks, player and enemy
    /// escape pods, the mothership's part boxes) and hits the first one it meets, of either side. Civilians outside are
    /// not solid: a shot damages each one it crosses before that point, once per civilian, and flies on. For its first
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
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly List<(int Body, float T)> _crossed = new List<(int Body, float T)>();
        private static readonly Comparison<(int Body, float T)> ByBody = (a, b) => a.Body.CompareTo(b.Body);

        private BodyGrid Grid => _world.Gunnery.Bodies;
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

        internal void Step()
        {
            if (_shots.Count == 0)
            {
                return;
            }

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
            _crossed.Clear();
            var finder = new FirstHit { Grid = Grid, From = from, To = to, Shooter = shielded, Best = float.PositiveInfinity, Body = -1, Civilians = _crossed };
            var r = Grid.MaxRadius;
            Grid.Query(Math.Min(from.X, to.X) - r, Math.Min(from.Z, to.Z) - r, Math.Max(from.X, to.X) + r, Math.Max(from.Z, to.Z) + r, ref finder);

            var hullT = HullHit(from, to);
            var stopT = Math.Min(finder.Best, shot.InsideHull ? float.PositiveInfinity : hullT);
            DamageCivilians(ref shot, Math.Min(stopT, 1f));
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
                var body = Grid.Ref(finder.Body);
                var destroyed = body.Kind == BodyKind.Player ? _world.Fleet.Damage(body.Index, shot.Damage)
                    : body.Kind == BodyKind.Wreck ? _world.Wrecks.Damage(body.Index, shot.Damage)
                    : body.Kind == BodyKind.Pod ? _world.Pods.Damage(body.Index, shot.Damage)
                    : _world.Enemies.Damage(body.Index, shot.Damage);
                if (destroyed)
                {
                    Grid.Kill(finder.Body); // later shots of this step fly through
                }
            }

            return true;
        }

        /// <summary>Damages the civilians the segment crosses up to the given fraction, in body order, skipping those this
        /// shot already hit (a sphere can span several pieces and steps).</summary>
        private void DamageCivilians(ref Shot shot, float until)
        {
            if (_crossed.Count == 0)
            {
                return;
            }

            _crossed.Sort(ByBody);
            foreach (var (body, t) in _crossed)
            {
                if (t > until)
                {
                    continue; // beyond the solid body or hull box that stops the shot
                }

                var civilian = Grid.Ref(body).Index;
                shot.HitCivilians ??= new List<int>(2);
                if (shot.HitCivilians.Contains(civilian))
                {
                    continue;
                }

                shot.HitCivilians.Add(civilian);
                if (_world.Hub.Damage(civilian, shot.Damage))
                {
                    Grid.Kill(body); // it is back inside: later shots of this step fly through
                }
            }
        }

        /// <summary>The fraction along the segment where it first enters a hull box (0 when it starts inside), or
        /// infinity when it misses every box.</summary>
        private float HullHit(Vector3 from, Vector3 to)
        {
            return _world.Lost ? float.PositiveInfinity : _world.Hull.FirstHit(from, to, skipStartInside: false);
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
            /// <summary>Civilians this shot already damaged (made on the first one).</summary>
            public List<int> HitCivilians;
        }

        /// <summary>The nearest solid body along a segment, by the fraction where the segment first touches its sphere;
        /// civilians it touches are listed with their fractions instead (the same query serves both).</summary>
        private struct FirstHit : IBodyVisitor
        {
            public BodyGrid Grid;
            public Vector3 From;
            public Vector3 To;
            public BodyRef Shooter;
            public float Best;
            public int Body;
            public List<(int Body, float T)> Civilians;

            private bool Listed(int body)
            {
                foreach (var civilian in Civilians)
                {
                    if (civilian.Body == body)
                    {
                        return true;
                    }
                }

                return false;
            }

            public void Visit(int body)
            {
                if (!Grid.IsAlive(body) || Grid.Ref(body).Equals(Shooter))
                {
                    return;
                }

                var t = HitGeometry.SegmentSphere(From, To, Grid.Center(body), Grid.Radius(body));
                if (Grid.Ref(body).Kind == BodyKind.Civilian)
                {
                    if (t <= 1f && !Listed(body)) // a hashed cell can list a body twice
                    {
                        Civilians.Add((body, t));
                    }

                    return;
                }

                if (t < Best || (t == Best && body < Body))
                {
                    Best = t;
                    Body = body;
                }
            }
        }
    }
}
