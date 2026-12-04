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
        public void FasterAndSlower_Go1x2x4x_AndStopAtTheEnds()
        {
            var time = new TimeControl(Step);
            Assert.That(time.Speed, Is.EqualTo(1));
            time.Faster();
            Assert.That(time.Speed, Is.EqualTo(2));
            time.Faster();
            time.Faster();
            Assert.That(time.Speed, Is.EqualTo(4));
            time.Slower();
            time.Slower();
            time.Slower();
            Assert.That(time.Speed, Is.EqualTo(1));
        }

        [TestCase(2)]
        [TestCase(4)]
        public void AFasterSpeed_RunsThatManyTimesTheSteps(int speed)
        {
            var normal = new TimeControl(Step);
            var fast = new TimeControl(Step);
            while (fast.Speed < speed)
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
    }
}
