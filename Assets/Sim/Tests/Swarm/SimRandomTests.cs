using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class SimRandomTests
    {
        [Test]
        public void SameSeed_GivesSameSequence()
        {
            var a = new SimRandom(42);
            var b = new SimRandom(42);

            for (var i = 0; i < 1000; i++)
            {
                Assert.That(a.NextULong(), Is.EqualTo(b.NextULong()));
            }
        }

        [Test]
        public void DifferentSeeds_GiveDifferentSequences()
        {
            var a = new SimRandom(1);
            var b = new SimRandom(2);

            Assert.That(a.NextULong(), Is.Not.EqualTo(b.NextULong()));
        }

        [Test]
        public void ZeroSeed_StillProducesValues()
        {
            var random = new SimRandom(0);

            Assert.That(random.NextULong(), Is.Not.EqualTo(0UL));
        }

        [Test]
        public void Range_StaysWithinBounds()
        {
            var random = new SimRandom(7);

            for (var i = 0; i < 10000; i++)
            {
                var value = random.Range(-3f, 5f);
                Assert.That(value, Is.GreaterThanOrEqualTo(-3f).And.LessThan(5f));
            }
        }

        [Test]
        public void NextFloat_IsInUnitInterval()
        {
            var random = new SimRandom(9);

            for (var i = 0; i < 10000; i++)
            {
                Assert.That(random.NextFloat(), Is.GreaterThanOrEqualTo(0f).And.LessThan(1f));
            }
        }
    }
}
