using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The enemies' simple AI. An armed enemy that holds, fights or is stranded picks the nearest target: a player ship
    /// outside or the nearest point of the mothership's hull about every
    /// <see cref="HubConfig.RetargetSeconds"/>, and at once when its target is gone. A holding enemy with a target starts
    /// to fight (<see cref="EnemyState.Engaging"/>): it closes to <see cref="HubConfig.StandoffShare"/> of its shortest
    /// weapon range at the target's height, and one with a forward gun faces it. A stranded enemy keeps picking
    /// targets for its guns but cannot move or turn. Unarmed enemies do nothing. Ties go to the lower kind, then number.
    /// </summary>
    public sealed partial class Enemies
    {
        /// <summary>Beyond this distance a chasing enemy flies a route around the hull instead of straight.</summary>
        private const float DirectRange = 200f;

        private readonly BodyRef[] _target;
        private readonly float[] _retarget;
        private readonly Vector3[] _chaseGoal;
        private readonly RunPhase[] _run;

        /// <summary>The body the enemy goes for, or <see cref="BodyRef.None"/>.</summary>
        public BodyRef TargetOf(int ship) => _target[ship];

        private void Think(int ship)
        {
            var state = _state[ship];
            if (!_class[ship].Armed || (state != EnemyState.Idle && state != EnemyState.Engaging && state != EnemyState.Stranded))
            {
                return;
            }

            _retarget[ship] -= _dt;
            if (_retarget[ship] <= 0f || !IsAlive(_target[ship]))
            {
                _retarget[ship] = _config.RetargetSeconds;
                _target[ship] = Nearest(ship);
            }

            var hasTarget = _target[ship].Index >= 0;
            if (state == EnemyState.Idle && hasTarget)
            {
                _state[ship] = EnemyState.Engaging;
                _chaseGoal[ship] = new Vector3(float.NaN); // no chase route yet
                _run[ship] = RunPhase.In;
            }
            else if (state == EnemyState.Engaging && !hasTarget)
            {
                _state[ship] = EnemyState.Idle;
            }
        }

        private BodyRef Nearest(int ship)
        {
            var from = Positions[ship];
            var best = BodyRef.None;
            var bestDistance = float.PositiveInfinity;
            var fleet = _world.Fleet;
            for (var other = 0; other < fleet.Count; other++)
            {
                if (fleet.IsVisible(other))
                {
                    Consider(new BodyRef(BodyKind.Player, other), fleet.Positions[other]);
                }
            }

            if (!_world.Lost)
            {
                Consider(new BodyRef(BodyKind.Mothership, 0), _world.Hull.Closest(from));
            }

            return best;

            void Consider(BodyRef body, Vector3 at)
            {
                var d = Vector3.DistanceSquared(from, at);
                if (d < bestDistance)
                {
                    best = body;
                    bestDistance = d;
                }
            }
        }

        /// <summary>Whether a target can still be hit (no position needed, so no hull search).</summary>
        private bool IsAlive(BodyRef target)
        {
            switch (target.Kind)
            {
                case BodyKind.Player: return target.Index >= 0 && _world.Fleet.IsVisible(target.Index);
                case BodyKind.Mothership: return !_world.Lost;
                default: return false;
            }
        }

        /// <summary>Where a target is now (the hull's nearest point for the mothership), while it can still be hit.</summary>
        private bool TryLocate(BodyRef target, Vector3 from, out Vector3 at)
        {
            at = default;
            if (target.Index < 0)
            {
                return false;
            }

            switch (target.Kind)
            {
                case BodyKind.Player:
                    if (!_world.Fleet.IsVisible(target.Index)) return false;
                    at = _world.Fleet.Positions[target.Index];
                    return true;
                case BodyKind.Mothership:
                    if (_world.Lost) return false;
                    at = _world.Hull.Closest(from);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>An engaging enemy with a forward gun flies attack runs once its target is within half again the run
        /// distance; further out it closes in like any ship.</summary>
        private bool FliesRuns(int ship, Vector3 target) =>
            _state[ship] == EnemyState.Engaging && _class[ship].AimsWithHull
            && Vector3.Distance(Positions[ship], target) <= 1.5f * _config.AttackRunDistance;

        /// <summary>Closes on the target: straight when near, else along a route around the hull that is planned again
        /// when the goal moves away from it. Holds once within the standoff distance.</summary>
        private void Chase(int ship)
        {
            var before = Positions[ship];
            if (!TryLocate(_target[ship], before, out var target))
            {
                return;
            }

            if (FliesRuns(ship, target))
            {
                Positions[ship] = _world.Wrecks.PushOut(AttackRun.Step(before, ref _heading[ship], ref _run[ship], target,
                    _class[ship].Speed, _dt, _config.AttackRun, _world.Footprint), Shots.Radius(_class[ship].Size));
                _chaseGoal[ship] = new Vector3(float.NaN); // a route planned later starts where the run left it
                Burn(ship);
                return;
            }

            var standoff = _config.StandoffShare * _class[ship].ShortestRange;
            if (Vector3.Distance(before, target) <= standoff)
            {
                return;
            }

            var away = before - target;
            away.Y = 0f;
            var goal = target + (away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitX) * standoff;
            if (Vector3.Distance(before, goal) <= DirectRange)
            {
                Positions[ship] = _world.Wrecks.PushOut(World.MoveTowards(before, goal, _class[ship].Speed * _dt), Shots.Radius(_class[ship].Size));
                _chaseGoal[ship] = new Vector3(float.NaN); // the old route no longer starts here
            }
            else
            {
                if (float.IsNaN(_chaseGoal[ship].X) || Vector3.Distance(_chaseGoal[ship], goal) > 50f)
                {
                    _route[ship] = FlightPath.Plan(before, goal, _world.Footprint, _class[ship].Speed);
                    _chaseGoal[ship] = goal;
                    _steer[ship] = Vector3.Zero; // the route starts where the ship is, offset included
                }

                Positions[ship] = Steer(ship, before, _route[ship].Advance(_dt));
            }

            if (Positions[ship] != before)
            {
                Burn(ship);
            }
        }
    }
}
