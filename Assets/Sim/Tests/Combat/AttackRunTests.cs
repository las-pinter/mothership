using System;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Attack runs: a fighter flies at its target, breaks away when close, flies out, turns and comes back. It never
    /// stops, turns no faster than its turn rate, and never flies into the mothership's outline.</summary>
    public class AttackRunTests
    {
        private const float Dt = 1f / 30f;
        private const float Speed = 120f;
        private static readonly AttackRunSettings Settings = new AttackRunSettings(100f, 500f, 120f);

        /// <summary>A square outline 200 m wide around the origin.</summary>
        private static readonly Vector2[] Square =
            { new Vector2(-100f, -100f), new Vector2(100f, -100f), new Vector2(100f, 100f), new Vector2(-100f, 100f) };

        private static readonly Vector2[] NoHull = Array.Empty<Vector2>();

        private struct Fighter
        {
            public Vector3 At;
            public Vector3 Heading;
            public RunPhase Phase;
        }

        private static Fighter Step(Fighter f, Vector3 target, Vector2[] outline)
        {
            f.At = AttackRun.Step(f.At, ref f.Heading, ref f.Phase, target, Speed, Dt, Settings, outline);
            return f;
        }

        [Test]
        public void AFighter_FliesAtItsTarget_BreaksAwayClose_AndComesBackForAnotherRun()
        {
            var target = new Vector3(2000f, 0f, 0f);
            var f = new Fighter { At = new Vector3(1500f, 0f, 0f), Heading = Vector3.UnitX, Phase = RunPhase.In };
            var closest = float.MaxValue;
            var farthestAfterBreak = 0f;
            var runs = 0;
            var lastPhase = f.Phase;
            for (var step = 0; step < 30 * 30; step++)
            {
                var before = f.At;
                f = Step(f, target, NoHull);
                Assert.That(Vector3.Distance(before, f.At), Is.EqualTo(Speed * Dt).Within(0.01f), "always at full speed");
                var d = Vector3.Distance(f.At, target);
                closest = MathF.Min(closest, d);
                if (f.Phase == RunPhase.Out)
                {
                    farthestAfterBreak = MathF.Max(farthestAfterBreak, d);
                }

                if (lastPhase == RunPhase.Out && f.Phase == RunPhase.In)
                {
                    runs++;
                }

                lastPhase = f.Phase;
            }

            Assert.That(closest, Is.LessThanOrEqualTo(Settings.BreakDistance), "it closes in");
            Assert.That(farthestAfterBreak, Is.GreaterThanOrEqualTo(Settings.RunDistance - 1f), "it flies out");
            Assert.That(runs, Is.GreaterThanOrEqualTo(3), "and comes back again and again");
        }

        [Test]
        public void AFighter_TurnsNoFasterThanItsTurnRate()
        {
            var f = new Fighter { At = Vector3.Zero, Heading = Vector3.UnitX, Phase = RunPhase.In };
            var behind = new Vector3(-1000f, 0f, 0f);
            var before = f.Heading;
            f = Step(f, behind, NoHull);
            var degrees = MathF.Acos(Math.Clamp(Vector3.Dot(before, f.Heading), -1f, 1f)) * 180f / MathF.PI;
            Assert.That(degrees, Is.EqualTo(Settings.TurnDegreesPerSecond * Dt).Within(0.01f));
            Assert.That(f.Heading.Length(), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(f.Heading.Y, Is.Zero, "level on the plane");
        }

        [Test]
        public void AFighter_ClimbsOrDivesToItsTargetsHeight()
        {
            var f = new Fighter { At = Vector3.Zero, Heading = Vector3.UnitX, Phase = RunPhase.In };
            for (var step = 0; step < 300; step++)
            {
                f = Step(f, new Vector3(3000f, 40f, 0f), NoHull);
            }

            Assert.That(f.At.Y, Is.EqualTo(40f).Within(0.01f));
        }

        [Test]
        public void ARunAtTheMothership_NeverEntersItsOutline_AndKeepsComing()
        {
            // The target is a point on the hull, inside the outline: the fighter breaks away before the outline.
            var target = new Vector3(90f, 0f, 0f);
            var f = new Fighter { At = new Vector3(600f, 0f, 30f), Heading = -Vector3.UnitX, Phase = RunPhase.In };
            var closest = float.MaxValue;
            var runs = 0;
            var lastPhase = f.Phase;
            for (var step = 0; step < 40 * 30; step++)
            {
                f = Step(f, target, Square);
                Assert.That(Footprint.Contains(Square, new Vector2(f.At.X, f.At.Z)), Is.False, $"inside at step {step}: {f.At}");
                closest = MathF.Min(closest, Vector3.Distance(f.At, target));
                if (lastPhase == RunPhase.Out && f.Phase == RunPhase.In)
                {
                    runs++;
                }

                lastPhase = f.Phase;
            }

            Assert.That(closest, Is.LessThan(200f), "it comes close to the hull");
            Assert.That(runs, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void AFighterOnALeash_TurnsBackBeforeItFliesOutTooFar()
        {
            var target = new Vector3(300f, 0f, 0f);
            var anchor = Vector3.Zero;
            var f = new Fighter { At = new Vector3(200f, 0f, 0f), Heading = Vector3.UnitX, Phase = RunPhase.In };
            var farthest = 0f;
            for (var step = 0; step < 30 * 30; step++)
            {
                f.At = AttackRun.Step(f.At, ref f.Heading, ref f.Phase, target, Speed, Dt, Settings, NoHull, anchor, 400f);
                farthest = MathF.Max(farthest, Vector3.Distance(f.At, anchor));
            }

            // It turns back at the leash; the turn itself carries it a little further.
            Assert.That(farthest, Is.LessThan(400f + 2f * Speed / (Settings.TurnDegreesPerSecond * MathF.PI / 180f)));
        }
    }
}
