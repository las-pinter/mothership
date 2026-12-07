using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Target choice for <see cref="Gunnery"/>: the nearest hostile within range, inside the hardpoint's arc,
    /// and for turrets with a clear line.</summary>
    public sealed partial class Gunnery
    {
        /// <summary>The nearest valid target, or <see cref="BodyRef.None"/>.</summary>
        private BodyRef Pick(BodyRef shooter, Hardpoint hardpoint, Vector3 origin, Vector3 forward, out Vector3 aim)
        {
            var best = BodyRef.None;
            var bestDistance = float.PositiveInfinity;
            var bestAim = default(Vector3);
            var range = hardpoint.Weapon.Range;
            if (shooter.Kind == BodyKind.Enemy)
            {
                var fleet = _world.Fleet;
                for (var ship = 0; ship < fleet.Count; ship++)
                {
                    if (fleet.IsVisible(ship))
                    {
                        Consider(new BodyRef(BodyKind.Player, ship), fleet.Positions[ship]);
                    }
                }

                var hub = _world.Hub;
                for (var ship = 0; ship < hub.Count; ship++)
                {
                    if (hub.IsVisible(ship))
                    {
                        Consider(new BodyRef(BodyKind.Civilian, ship), hub.Positions[ship]);
                    }
                }

                if (!_world.Lost)
                {
                    Consider(new BodyRef(BodyKind.Mothership, 0), _world.Hull.Closest(origin));
                }
            }
            else
            {
                var enemies = _world.Enemies;
                for (var ship = 0; ship < enemies.Count; ship++)
                {
                    if (enemies.IsVisible(ship))
                    {
                        Consider(new BodyRef(BodyKind.Enemy, ship), enemies.Positions[ship]);
                    }
                }
            }

            aim = bestAim;
            return best;

            void Consider(BodyRef target, Vector3 at)
            {
                var d = Vector3.DistanceSquared(origin, at);
                if (d > range * range || d >= bestDistance || !InArc(hardpoint, origin, forward, at)
                    || (hardpoint.ChecksLine && !LineClear(shooter, origin, at, target)))
                {
                    return;
                }

                best = target;
                bestDistance = d;
                bestAim = at;
            }
        }

        /// <summary>Whether a kept target can still be shot, and where to aim.</summary>
        private bool Valid(BodyRef shooter, Hardpoint hardpoint, Vector3 origin, Vector3 forward, BodyRef target, out Vector3 aim)
        {
            aim = default;
            if (target.Index < 0)
            {
                return false;
            }

            if (!TryLocate(target, origin, out aim))
            {
                return false;
            }

            var range = hardpoint.Weapon.Range;
            return Vector3.DistanceSquared(origin, aim) <= range * range && InArc(hardpoint, origin, forward, aim)
                && (!hardpoint.ChecksLine || LineClear(shooter, origin, aim, target));
        }

        /// <summary>Where to aim at a body (the hull's nearest point for the mothership), when it can still be hit.</summary>
        private bool TryLocate(BodyRef target, Vector3 origin, out Vector3 aim)
        {
            aim = default;
            switch (target.Kind)
            {
                case BodyKind.Player:
                    if (!_world.Fleet.IsVisible(target.Index)) return false;
                    aim = _world.Fleet.Positions[target.Index];
                    return true;
                case BodyKind.Enemy:
                    if (!_world.Enemies.IsVisible(target.Index)) return false;
                    aim = _world.Enemies.Positions[target.Index];
                    return true;
                case BodyKind.Civilian:
                    if (!_world.Hub.IsVisible(target.Index)) return false;
                    aim = _world.Hub.Positions[target.Index];
                    return true;
                case BodyKind.Mothership:
                    if (_world.Lost) return false;
                    aim = _world.Hull.Closest(origin);
                    return true;
                default:
                    return false;
            }
        }

        private static bool InArc(Hardpoint hardpoint, Vector3 origin, Vector3 forward, Vector3 at)
        {
            var to = at - origin;
            var length = to.Length();
            return length > 1e-3f && Vector3.Dot(forward, to / length) >= hardpoint.CosHalfAngle;
        }

        /// <summary>No hull box (a player-side turret's own box aside) and no ship of the shooter's side or civilian
        /// lies between the muzzle and the target. Enemy turrets check only other enemies.</summary>
        private bool LineClear(BodyRef shooter, Vector3 origin, Vector3 at, BodyRef target)
        {
            var playerSide = shooter.Kind != BodyKind.Enemy;
            if (playerSide && _world.Hull.FirstHit(origin, at, skipStartInside: true) <= 1f)
            {
                return false;
            }

            var check = new LineCheck { Grid = Bodies, From = origin, To = at, Shooter = shooter, Target = target, PlayerSide = playerSide };
            var r = Bodies.MaxRadius;
            Bodies.Query(Math.Min(origin.X, at.X) - r, Math.Min(origin.Z, at.Z) - r, Math.Max(origin.X, at.X) + r, Math.Max(origin.Z, at.Z) + r, ref check);
            return !check.Blocked;
        }

        private struct LineCheck : IBodyVisitor
        {
            public BodyGrid Grid;
            public Vector3 From;
            public Vector3 To;
            public BodyRef Shooter;
            public BodyRef Target;
            public bool PlayerSide;
            public bool Blocked;

            public void Visit(int body)
            {
                if (Blocked || !Grid.IsAlive(body))
                {
                    return;
                }

                var who = Grid.Ref(body);
                var friendly = PlayerSide ? who.Kind == BodyKind.Player || who.Kind == BodyKind.Civilian : who.Kind == BodyKind.Enemy;
                if (!friendly || who.Equals(Shooter) || who.Equals(Target))
                {
                    return;
                }

                Blocked = HitGeometry.SegmentSphere(From, To, Grid.Center(body), Grid.Radius(body)) <= 1f;
            }
        }
    }
}
