using System.Collections.Generic;
using UnityEngine;

namespace Mothership.Game.Builder
{
    /// <summary>
    /// Cuts box-shaped holes out of a box, for drawing: bay tunnels in the hull. Everything is in the box's own frame,
    /// with the holes aligned to its axes. The box is split into at most six pieces per hole that touches it (two
    /// slabs along each axis around the hole); the pieces never overlap.
    /// </summary>
    public static class BoxCarver
    {
        public static List<Bounds> Carve(Bounds box, IReadOnlyList<Bounds> holes)
        {
            var pieces = new List<Bounds> { box };
            foreach (var hole in holes)
            {
                var next = new List<Bounds>();
                foreach (var piece in pieces)
                {
                    Subtract(piece, hole, next);
                }

                pieces = next;
            }

            return pieces;
        }

        private static void Subtract(Bounds piece, Bounds hole, List<Bounds> into)
        {
            if (!Overlaps(piece, hole))
            {
                into.Add(piece);
                return;
            }

            var min = piece.min;
            var max = piece.max;
            for (var axis = 0; axis < 3; axis++)
            {
                if (hole.min[axis] > min[axis])
                {
                    into.Add(Slab(min, max, axis, min[axis], hole.min[axis]));
                    min[axis] = hole.min[axis];
                }

                if (hole.max[axis] < max[axis])
                {
                    into.Add(Slab(min, max, axis, hole.max[axis], max[axis]));
                    max[axis] = hole.max[axis];
                }
            }

            // What is left between min and max lies inside the hole: dropped.
        }

        /// <summary>The part of [min, max] between <paramref name="from"/> and <paramref name="to"/> along one axis.</summary>
        private static Bounds Slab(Vector3 min, Vector3 max, int axis, float from, float to)
        {
            min[axis] = from;
            max[axis] = to;
            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            return bounds;
        }

        private static bool Overlaps(Bounds a, Bounds b) =>
            a.min.x < b.max.x && b.min.x < a.max.x && a.min.y < b.max.y && b.min.y < a.max.y && a.min.z < b.max.z && b.min.z < a.max.z;
    }
}
