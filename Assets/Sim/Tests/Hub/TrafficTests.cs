using System;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class TrafficTests
    {
        private const float Dt = 1f / 30f;

        private static Traffic NewTraffic(int capacity, ulong seed = 1)
        {
            return new Traffic(new TrafficConfig(), capacity, new SimRandom(seed));
        }

        private static void JoinAll(Traffic traffic, int count, SimRandom random)
        {
            for (var ship = 0; ship < count; ship++)
            {
                var angle = random.Range(0f, 2f * MathF.PI);
                var position = new Vector3(MathF.Cos(angle) * 2000f, 0f, MathF.Sin(angle) * 2000f);
                traffic.Join(ship, position, random.Range(40f, 80f));
            }
        }

        [Test]
        public void JoinedShips_MergeIntoLanes_UpToTheLaneShare()
        {
            var traffic = NewTraffic(1000);
            JoinAll(traffic, 1000, new SimRandom(5));
            Assert.That(traffic.LaneShipCount, Is.EqualTo(0), "everyone starts on a trip");

            var positions = new Vector3[1000];
            for (var i = 0; i < 30 * 600; i++)
            {
                traffic.Step(Dt, positions);
            }

            Assert.That(traffic.LaneShipCount, Is.GreaterThan(500));
            Assert.That(traffic.LaneShipCount, Is.LessThanOrEqualTo((int)(1000 * new TrafficConfig().LaneShare) + 1));
        }

        [Test]
        public void LaneGap_HoldsWhileShipsJoinAndLeave()
        {
            var traffic = NewTraffic(800);
            var random = new SimRandom(9);
            JoinAll(traffic, 800, random);
            var positions = new Vector3[800];
            var config = new TrafficConfig();

            for (var i = 0; i < 30 * 400; i++)
            {
                traffic.Step(Dt, positions);
                if (i % 30 == 0)
                {
                    var ship = (int)(random.NextFloat() * 800);
                    if (traffic.Contains(ship))
                    {
                        traffic.Leave(ship);
                    }
                    else
                    {
                        traffic.Join(ship, positions[ship], 60f);
                    }
                }

                Assert.That(traffic.MinLaneGap(), Is.GreaterThanOrEqualTo(config.MinGap - 0.01f), "tick " + i);
            }
        }

        [Test]
        public void Leave_StopsMovingTheShip()
        {
            var traffic = NewTraffic(10);
            JoinAll(traffic, 10, new SimRandom(3));
            var positions = new Vector3[10];
            traffic.Step(Dt, positions);
            traffic.Leave(4);
            var parked = positions[4] = new Vector3(1f, 2f, 3f);
            for (var i = 0; i < 30; i++)
            {
                traffic.Step(Dt, positions);
            }

            Assert.That(traffic.Contains(4), Is.False);
            Assert.That(traffic.Count, Is.EqualTo(9));
            Assert.That(positions[4], Is.EqualTo(parked));
        }

        [Test]
        public void Traffic_StaysOutsideTheShipAndInsideTheBand()
        {
            var traffic = NewTraffic(500);
            JoinAll(traffic, 500, new SimRandom(11));
            var positions = new Vector3[500];
            var config = new TrafficConfig();
            for (var i = 0; i < 30 * 300; i++)
            {
                traffic.Step(Dt, positions);
                foreach (var p in positions)
                {
                    Assert.That(new Vector2(p.X, p.Z).Length(), Is.GreaterThan(1100f));
                    Assert.That(MathF.Abs(p.Y), Is.LessThanOrEqualTo(config.HeightBand));
                }
            }
        }

        [Test]
        public void SameSeedAndJoins_GiveTheSameMotion()
        {
            Vector3[] Run()
            {
                var traffic = NewTraffic(300, seed: 21);
                JoinAll(traffic, 300, new SimRandom(4));
                var positions = new Vector3[300];
                for (var i = 0; i < 30 * 120; i++)
                {
                    traffic.Step(Dt, positions);
                }

                return positions;
            }

            Assert.That(Run(), Is.EqualTo(Run()));
        }
    }
}
