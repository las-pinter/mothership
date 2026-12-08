using Mothership.Game.Sandbox;
using NUnit.Framework;

namespace Mothership.Game.Tests
{
    public class TimeControlTests
    {
        private const float Step = 1f / 30f;

        private static int StepsOver(TimeControl time, int frames, float frameSeconds)
        {
            var steps = 0;
            for (var i = 0; i < frames; i++)
            {
                steps += time.StepsFor(frameSeconds);
            }

            return steps;
        }

        [Test]
        public void At1x_ThirtyStepsPerSecond()
        {
            var time = new TimeControl(Step);
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.EqualTo(30).Within(1));
        }

        [Test]
        public void Paused_RunsNoSteps_AndResumesWhereItWas()
        {
            var time = new TimeControl(Step);
            time.StepsFor(Step * 0.5f);
            var alpha = time.Alpha;
            time.TogglePause();
            Assert.That(time.Paused, Is.True);
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.Zero);
            Assert.That(time.Alpha, Is.EqualTo(alpha), "the picture holds still");

            time.TogglePause();
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.EqualTo(30).Within(1));
        }

        [Test]
        public void FasterAndSlower_WalkAllTenSpeeds_AndStopAtTheEnds()
        {
            var time = new TimeControl(Step);
            Assert.That(time.Speed, Is.EqualTo(1f), "starts at 1x");
            time.Faster();
            Assert.That(time.Speed, Is.EqualTo(2f));
            for (var i = 0; i < 5; i++)
            {
                time.Faster();
            }

            Assert.That(time.Speed, Is.EqualTo(32f), "stops at 32x");

            var seen = new System.Collections.Generic.List<float> { time.Speed };
            for (var i = 0; i < 11; i++)
            {
                time.Slower();
                seen.Add(time.Speed);
            }

            Assert.That(seen, Is.EqualTo(new[] { 32f, 16f, 8f, 4f, 2f, 1f, 0.5f, 0.25f, 0.1f, 0.05f, 0.05f, 0.05f }), "stops at 0.05x");
        }

        [TestCase(0.5f, 0, 60)]
        [TestCase(0.25f, 1, 30)]
        [TestCase(0.1f, 2, 12)]
        [TestCase(0.05f, 3, 20)]
        public void ASlowerSpeed_RunsThatFractionOfTheSteps(float speed, int extraSlower, int seconds)
        {
            var time = new TimeControl(Step);
            for (var i = 0; i <= extraSlower; i++)
            {
                time.Slower();
            }

            Assert.That(time.Speed, Is.EqualTo(speed));
            var expected = 30f * speed * seconds;
            Assert.That(StepsOver(time, 60 * seconds, 1f / 60f), Is.EqualTo((int)System.Math.Round(expected)).Within(1));
        }

        [Test]
        public void At01x_TenSecondsGiveThirtySteps_AndTheAlphaMovesEveryFrame()
        {
            var time = new TimeControl(Step);
            for (var i = 0; i < 3; i++)
            {
                time.Slower();
            }

            var before = time.Alpha;
            time.StepsFor(1f / 60f);
            Assert.That(time.Alpha, Is.GreaterThan(before), "the picture keeps moving between slow steps");
            Assert.That(StepsOver(time, 600, 1f / 60f), Is.EqualTo(30).Within(1));
        }

        [Test]
        public void AtASlowSpeed_ASlowFrame_StillRunsAtLeastOneStep()
        {
            var time = new TimeControl(Step);
            for (var i = 0; i < 3; i++)
            {
                time.Slower();
            }

            Assert.That(time.StepsFor(2f), Is.EqualTo(1), "the cap never drops below one step");
            Assert.That(time.Alpha, Is.Zero, "no backlog spiral");
        }

        [TestCase(2)]
        [TestCase(4)]
        public void AFasterSpeed_RunsThatManyTimesTheSteps(int speed)
        {
            var normal = new TimeControl(Step);
            var fast = new TimeControl(Step);
            while (fast.Speed < (float)speed)
            {
                fast.Faster();
            }

            Assert.That(StepsOver(fast, 120, 1f / 60f), Is.EqualTo(speed * StepsOver(normal, 120, 1f / 60f)).Within(speed));
        }

        [Test]
        public void ASlowFrame_IsCapped_AndTheBacklogDropped()
        {
            var time = new TimeControl(Step);
            Assert.That(time.StepsFor(2f), Is.EqualTo(TimeControl.MaxStepsPerFramePerSpeed));
            Assert.That(time.Alpha, Is.Zero, "no backlog spiral");
        }

        [Test]
        public void TheCap_GrowsWithTheSpeed()
        {
            var time = new TimeControl(Step);
            time.Faster();
            time.Faster();
            Assert.That(time.StepsFor(2f), Is.EqualTo(4 * TimeControl.MaxStepsPerFramePerSpeed));
        }

        [Test]
        public void At32x_ASixtiethOfASecond_RunsAboutSixteenSteps()
        {
            var time = new TimeControl(Step);
            time.SetSpeed(32f);
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.EqualTo(30 * 32).Within(1), "one real second is 32 sim seconds");
        }

        [TestCase(0.3f, 0.25f)]
        [TestCase(100f, 32f)]
        [TestCase(10f, 8f)]
        [TestCase(0.01f, 0.05f)]
        [TestCase(0.07f, 0.05f)]
        [TestCase(1f, 1f)]
        public void SetSpeed_TakesTheNearestStep(float asked, float expected)
        {
            var time = new TimeControl(Step);
            time.SetSpeed(asked);
            Assert.That(time.Speed, Is.EqualTo(expected));
        }

        [Test]
        public void SetPaused_PausesAndResumes()
        {
            var time = new TimeControl(Step);
            time.SetPaused(true);
            Assert.That(time.Paused, Is.True);
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.Zero);
            time.SetPaused(false);
            Assert.That(StepsOver(time, 60, 1f / 60f), Is.EqualTo(30).Within(1));
        }
    }
}
