using System.Collections.Generic;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Command
{
    /// <summary>Picking by screen position: ships and asteroids by their projected centre, the mothership by a ray
    /// on the builder's part colliders, and the plane by a ray on the y = 0 plane. No colliders on ships.</summary>
    public static class ScreenPicker
    {
        /// <summary>The nearest visible player ship within <paramref name="maxPixels"/> of the screen point, or -1.</summary>
        public static int NearestShip(UnityEngine.Camera view, Fleet fleet, Vector2 screen, float maxPixels) =>
            Nearest(view, fleet.Count, fleet.IsVisible, i => fleet.Positions[i], screen, maxPixels);

        /// <summary>The nearest visible enemy within <paramref name="maxPixels"/> of the screen point, or -1.</summary>
        public static int NearestEnemy(UnityEngine.Camera view, Enemies enemies, Vector2 screen, float maxPixels) =>
            Nearest(view, enemies.Count, enemies.IsVisible, i => enemies.Positions[i], screen, maxPixels);

        /// <summary>The nearest dry player or enemy pod within <paramref name="maxPixels"/> of the screen point, or -1.</summary>
        public static int NearestDryPod(UnityEngine.Camera view, Pods pods, Vector2 screen, float maxPixels) =>
            Nearest(view, pods.Count, i => pods.StateOf(i) == PodState.Stranded && pods.SideOf(i) != PodSide.Civilian,
                i => pods.Positions[i], screen, maxPixels);

        private static int Nearest(UnityEngine.Camera view, int count, System.Func<int, bool> include,
            System.Func<int, System.Numerics.Vector3> position, Vector2 screen, float maxPixels)
        {
            var best = -1;
            var bestDistance = maxPixels * maxPixels;
            for (var i = 0; i < count; i++)
            {
                if (!include(i) || !OnScreen(view, PartConverter.ToUnity(position(i)), out var point))
                {
                    continue;
                }

                var d = (point - screen).sqrMagnitude;
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>The visible player ships whose projected centre lies in the screen rectangle, in id order.</summary>
        public static List<int> ShipsInRect(UnityEngine.Camera view, Fleet fleet, Rect rect)
        {
            var ships = new List<int>();
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (fleet.IsVisible(ship) && OnScreen(view, PartConverter.ToUnity(fleet.Positions[ship]), out var point)
                    && rect.Contains(point))
                {
                    ships.Add(ship);
                }
            }

            return ships;
        }

        /// <summary>The index of the nearest asteroid within <paramref name="maxPixels"/> of the screen point, or -1.</summary>
        public static int NearestAsteroid(UnityEngine.Camera view, IReadOnlyList<System.Numerics.Vector3> asteroids, Vector2 screen,
            float maxPixels)
        {
            var best = -1;
            var bestDistance = maxPixels * maxPixels;
            for (var i = 0; i < asteroids.Count; i++)
            {
                if (!OnScreen(view, PartConverter.ToUnity(asteroids[i]), out var point))
                {
                    continue;
                }

                var d = (point - screen).sqrMagnitude;
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Whether the screen point is on the mothership (its hull or a part).</summary>
        public static bool HitsMothership(UnityEngine.Camera view, Vector2 screen) =>
            Physics.Raycast(view.ScreenPointToRay(screen), out var hit) && hit.collider.TryGetComponent<PartMarker>(out _);

        /// <summary>Where the screen point meets the y = 0 plane; false when the view ray misses it.</summary>
        public static bool PlanePoint(UnityEngine.Camera view, Vector2 screen, out Vector3 point)
        {
            var ray = view.ScreenPointToRay(screen);
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out var distance))
            {
                point = ray.GetPoint(distance);
                return true;
            }

            point = default;
            return false;
        }

        private static bool OnScreen(UnityEngine.Camera view, Vector3 world, out Vector2 point)
        {
            var p = view.WorldToScreenPoint(world);
            point = new Vector2(p.x, p.y);
            return p.z > 0f;
        }
    }
}
