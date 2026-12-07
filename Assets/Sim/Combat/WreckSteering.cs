using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Wrecks as obstacles: local steering, not path planning. A flying ship looks ahead along its way; a wreck it
    /// would pass closer than the keep-out distance (the wreck's radius plus its own, plus a margin) pushes it sideways.
    /// The sideways push per step is at most what the ship flies in a step and comes on top of its forward step (like
    /// the separation push), so a ship steering around a wreck briefly covers up to about 1.4 times its speed; fuel is
    /// burnt per step, not per metre. A route follower keeps the push as an offset from its route that fades once no
    /// wreck is beside it. Last, a ship is never left inside a keep-out circle: it is pushed out to the edge, so a goal
    /// inside a wreck is held at its edge. A ship that steers straight for a nearby point (a short chase, a parade
    /// glide) gets only that push-out, no lookahead: it slides along a wreck's edge and rests at the edge nearest its
    /// goal. Steering works on the plane and counts a wreck only within the keep-out distance in height.
    /// </summary>
    public sealed partial class Wrecks
    {
        /// <summary>Extra room kept between a ship and a wreck, in metres.</summary>
        public const float Margin = 4f;

        /// <summary>How far ahead a ship looks for wrecks, in seconds of flight.</summary>
        public const float LookSeconds = 1.5f;

        /// <summary>A ship this much beyond the keep-out distance still counts as passing the wreck: its offset does
        /// not fade yet.</summary>
        private const float BesideMargin = 10f;

        private const float CellSize = 250f;

        private readonly Dictionary<(int, int), List<int>> _cells = new Dictionary<(int, int), List<int>>();
        private readonly List<int> _near = new List<int>();
        private bool _cellsDirty;

        /// <summary>
        /// One step of a flying ship. <paramref name="planned"/> is where it would be without wrecks (its route point
        /// plus any other offset); <paramref name="offset"/> is its wreck offset, kept between steps by a route follower
        /// (pass a fresh zero for a ship that steers from where it is). Returns the position to take.
        /// </summary>
        internal Vector3 Steer(Vector3 from, Vector3 planned, float radius, float speed, float dt, ref Vector3 offset)
        {
            var fade = 0.25f * speed * dt;
            if (Alive == 0)
            {
                offset = World.MoveTowards(offset, Vector3.Zero, fade);
                return planned + offset;
            }

            var at = planned + offset;
            var way = Flat(at - from);
            var length = way.Length();
            var lookahead = speed * LookSeconds;
            var shift = Vector3.Zero;
            var beside = false;
            if (length > 1e-4f)
            {
                var dir = way / length;
                Near(at, MaxKeepOut(radius) + BesideMargin + lookahead);
                foreach (var wreck in _near)
                {
                    var keep = KeepOut(wreck, radius);
                    var rel = Positions[wreck] - at;
                    if (Math.Abs(rel.Y) >= keep)
                    {
                        continue;
                    }

                    rel = Flat(rel);
                    var along = Vector3.Dot(rel, dir);
                    if (along < -keep || along > keep + lookahead)
                    {
                        continue;
                    }

                    var lateral = rel - dir * along;
                    var lat = lateral.Length();
                    if (lat >= keep + BesideMargin)
                    {
                        continue;
                    }

                    beside = true;
                    if (lat < keep)
                    {
                        // Away from the wreck's side; a wreck dead ahead is passed on the right.
                        var side = lat > 1e-3f ? -lateral / lat : new Vector3(-dir.Z, 0f, dir.X);
                        shift += side * (keep - lat);
                    }
                }
            }

            var limit = speed * dt;
            if (shift.LengthSquared() > limit * limit)
            {
                shift = Vector3.Normalize(shift) * limit;
            }

            if (shift.LengthSquared() > 0f)
            {
                offset += shift;
            }
            else if (!beside)
            {
                offset = World.MoveTowards(offset, Vector3.Zero, fade);
            }

            at = planned + offset;
            var pushed = PushOut(at, radius);
            offset += pushed - at;
            return pushed;
        }

        /// <summary>The point moved out of every wreck's keep-out circle it is inside, on the plane; else unchanged. The
        /// jump is at most the keep-out distance, and only a ship a wreck appeared on, or one pushed in by separation, is
        /// ever that deep.</summary>
        internal Vector3 PushOut(Vector3 at, float radius)
        {
            if (Alive == 0)
            {
                return at;
            }

            Near(at, MaxKeepOut(radius));
            foreach (var wreck in _near)
            {
                var keep = KeepOut(wreck, radius);
                var rel = at - Positions[wreck];
                if (Math.Abs(rel.Y) >= keep)
                {
                    continue;
                }

                rel = Flat(rel);
                var distance = rel.Length();
                if (distance >= keep)
                {
                    continue;
                }

                var away = distance > 1e-3f ? rel / distance : Vector3.UnitX;
                at += away * (keep - distance);
            }

            return at;
        }

        /// <summary>The keep-out distance between this wreck and a ship of the given radius.</summary>
        private float KeepOut(int wreck, float radius) => Shots.Radius(_size[wreck]) + radius + Margin;

        private static float MaxKeepOut(float radius) => Shots.Radius(SizeClass.Large) + radius + Margin;

        private static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z);

        /// <summary>Fills <see cref="_near"/> with the living wrecks in the cells within reach of the point, in a
        /// fixed order.</summary>
        private void Near(Vector3 at, float reach)
        {
            if (_cellsDirty)
            {
                RebuildCells();
            }

            _near.Clear();
            var x0 = Cell(at.X - reach);
            var x1 = Cell(at.X + reach);
            var z0 = Cell(at.Z - reach);
            var z1 = Cell(at.Z + reach);
            for (var x = x0; x <= x1; x++)
            {
                for (var z = z0; z <= z1; z++)
                {
                    if (_cells.TryGetValue((x, z), out var list))
                    {
                        _near.AddRange(list);
                    }
                }
            }
        }

        private void RebuildCells()
        {
            _cells.Clear();
            for (var wreck = 0; wreck < Count; wreck++)
            {
                if (!_alive[wreck])
                {
                    continue;
                }

                var key = (Cell(Positions[wreck].X), Cell(Positions[wreck].Z));
                if (!_cells.TryGetValue(key, out var list))
                {
                    list = new List<int>();
                    _cells.Add(key, list);
                }

                list.Add(wreck);
            }

            _cellsDirty = false;
        }

        private static int Cell(float v) => (int)MathF.Floor(v / CellSize);
    }
}
