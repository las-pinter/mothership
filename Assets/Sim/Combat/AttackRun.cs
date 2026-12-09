using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Which leg of an attack run a fighter flies: at its target, or away from it after breaking off.</summary>
    public enum RunPhase : byte
    {
        In,
        Out,
    }

    /// <summary>How fighters fly attack runs (data, from <see cref="HubConfig"/>).</summary>
    public readonly struct AttackRunSettings
    {
        public AttackRunSettings(float breakDistance, float runDistance, float turnDegreesPerSecond)
        {
            BreakDistance = breakDistance;
            RunDistance = runDistance;
            TurnDegreesPerSecond = turnDegreesPerSecond;
        }

        /// <summary>A fighter breaks away this close to its target.</summary>
        public float BreakDistance { get; }

        /// <summary>It turns back for the next run this far from its target.</summary>
        public float RunDistance { get; }

        public float TurnDegreesPerSecond { get; }
    }

    /// <summary>
    /// Attack runs (Las, 2026-12-09): a fighter with a forward gun never stops while it fights. It flies at its target
    /// (its gun fires when the target is near the nose), breaks away within <see cref="AttackRunSettings.BreakDistance"/>,
    /// flies out to <see cref="AttackRunSettings.RunDistance"/> (or to the edge of its leash) and turns back. It always
    /// flies at full speed, turns no faster than its turn rate, levels off at its target's height, and turns away from
    /// the mothership's outline before it would fly into it.
    /// </summary>
    public static class AttackRun
    {
        /// <summary>Extra room ahead, beyond the turning radius, at which the outline makes a fighter turn away.</summary>
        private const float OutlineMargin = 30f;

        /// <summary>How fast a fighter climbs or dives, as a share of its speed.</summary>
        private const float ClimbShare = 0.25f;

        /// <summary>One step of a run. Returns the new position and updates the heading (level, unit length) and
        /// the phase. An optional leash: beyond <paramref name="leash"/> of <paramref name="anchor"/> an inbound
        /// fighter turns back toward the anchor (its turn carries it a little further), and an outbound one turns
        /// in once it has room to turn (break distance plus two turning radii).</summary>
        public static Vector3 Step(Vector3 from, ref Vector3 heading, ref RunPhase phase, Vector3 target, float speed,
            float dt, in AttackRunSettings settings, Vector2[] outline, Vector3? anchor = null, float leash = 0f)
        {
            var toTarget = Flat(target - from);
            var distance = toTarget.Length();
            var home = anchor.HasValue ? Flat(anchor.Value - from) : Vector3.Zero;
            var offLeash = anchor.HasValue && home.Length() > leash;
            var turnRate = settings.TurnDegreesPerSecond * MathF.PI / 180f;
            var roomToTurn = settings.BreakDistance + 2f * speed / turnRate;
            if (phase == RunPhase.In && distance <= settings.BreakDistance)
            {
                phase = RunPhase.Out;
            }
            else if (phase == RunPhase.Out && (distance >= settings.RunDistance || (offLeash && distance >= roomToTurn)))
            {
                phase = RunPhase.In; // a leash cuts the run short, but leaves room to turn and line up
            }

            heading = Flat(heading);
            heading = heading.LengthSquared() > 1e-6f ? Vector3.Normalize(heading) : Vector3.UnitX;
            var desired = distance > 1e-3f ? toTarget / distance : heading;
            if (phase == RunPhase.Out)
            {
                desired = -desired;
            }
            else if (offLeash)
            {
                desired = Vector3.Normalize(home); // back within the leash before the next run
            }

            var ahead = from + heading * (speed / turnRate + OutlineMargin);
            if (Footprint.Contains(outline, new Vector2(ahead.X, ahead.Z)))
            {
                var outward = Flat(from);
                desired = outward.LengthSquared() > 1e-6f ? Vector3.Normalize(outward) : -heading;
                phase = RunPhase.Out;
            }

            heading = Turn(heading, desired, turnRate * dt);
            var next = from + heading * (speed * dt);
            var climb = target.Y - from.Y;
            next.Y = from.Y + Math.Clamp(climb, -ClimbShare * speed * dt, ClimbShare * speed * dt);
            if (Footprint.Contains(outline, new Vector2(next.X, next.Z)))
            {
                var exit = Footprint.Exit(outline, new Vector2(next.X, next.Z));
                next.X = exit.X;
                next.Z = exit.Y;
            }

            return next;
        }

        /// <summary>Turns a level unit heading toward a level unit direction by at most <paramref name="maxRadians"/>;
        /// a direction straight behind is turned toward on the left.</summary>
        private static Vector3 Turn(Vector3 heading, Vector3 desired, float maxRadians)
        {
            var cross = heading.X * desired.Z - heading.Z * desired.X;
            var dot = Vector3.Dot(heading, desired);
            var angle = MathF.Atan2(MathF.Abs(cross), dot);
            if (angle <= maxRadians)
            {
                return desired;
            }

            var a = cross >= 0f ? maxRadians : -maxRadians;
            var sin = MathF.Sin(a);
            var cos = MathF.Cos(a);
            return Vector3.Normalize(new Vector3(heading.X * cos - heading.Z * sin, 0f, heading.X * sin + heading.Z * cos));
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z);
    }
}
