using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>The lane gap (M6b): a ship keeps 3 of its own lengths behind the ship ahead in its lane and goes no
    /// faster than it; ships in other lanes, the opposite one included, do not hold it up.</summary>
    public class LaneGapTests
    {
        private static float[] Limits(params LaneGaps.Entry[] entries)
        {
            var allowed = new float[10];
            LaneGaps.Limit(entries, entries.Length, allowed);
            return allowed;
        }

        [Test]
        public void TheShipBehind_MayCloseUpToItsGap_TheLeaderIsFree()
        {
            var allowed = Limits(new LaneGaps.Entry(lane: 4, progress: 100f, gap: 30f, ship: 0), new LaneGaps.Entry(4, 50f, 30f, 1));
            Assert.That(allowed[0], Is.EqualTo(float.PositiveInfinity));
            Assert.That(allowed[1], Is.EqualTo(20f), "100 - 30 - 50");
        }

        [Test]
        public void AShipTooClose_Waits()
        {
            var allowed = Limits(new LaneGaps.Entry(4, 100f, 30f, 0), new LaneGaps.Entry(4, 90f, 30f, 1));
            Assert.That(allowed[1], Is.Zero);
        }

        [Test]
        public void EachShip_KeepsItsOwnGap_BehindTheOneDirectlyAhead()
        {
            var allowed = Limits(new LaneGaps.Entry(4, 0f, 18f, 2), new LaneGaps.Entry(4, 200f, 48f, 0), new LaneGaps.Entry(4, 100f, 30f, 1));
            Assert.That(allowed[1], Is.EqualTo(70f), "200 - 30 - 100: its own gap, not the leader's");
            Assert.That(allowed[2], Is.EqualTo(82f), "100 - 18 - 0");
        }

        [Test]
        public void ShipsInOtherLanes_DoNotHoldEachOtherUp()
        {
            var allowed = Limits(new LaneGaps.Entry(4, 100f, 30f, 0), new LaneGaps.Entry(5, 95f, 30f, 1), new LaneGaps.Entry(6, 99f, 30f, 2));
            Assert.That(allowed.Take(3), Has.All.EqualTo(float.PositiveInfinity), "4 and 5 run opposite ways on one edge");
        }

        [Test]
        public void InTraffic_AShipAtItsGap_NeverClosesIn()
        {
            var (_, hub) = Setup(Config(start: 400));
            var checks = 0;
            var closed = 0;
            var last = new Dictionary<int, (int Lane, int Ahead, float Gap)>();
            Run(hub, 120f, h =>
            {
                var now = new Dictionary<int, (int Lane, int Ahead, float Gap)>();
                var byLane = Enumerable.Range(0, h.Count)
                    .Where(s => h.StateOf(s) == CivilianState.Flying && h.FlightOf(s).Lane >= 0)
                    .GroupBy(s => h.FlightOf(s).Lane);
                foreach (var lane in byLane)
                {
                    var l = h.World.Lanes.Lane(lane.Key);
                    var dir = Vector3.Normalize(l.To - l.From);
                    var order = lane.OrderByDescending(s => Vector3.Dot(h.FlightOf(s).At - l.From, dir)).ToArray();
                    for (var i = 1; i < order.Length; i++)
                    {
                        var gap = Vector3.Dot(h.FlightOf(order[i - 1]).At - h.FlightOf(order[i]).At, dir);
                        now[order[i]] = (lane.Key, order[i - 1], gap);
                    }
                }

                foreach (var pair in now)
                {
                    var need = new HubConfig().LaneGapLengths * Mothership.Sim.Hub.CivilianLength(h.SizeOf(pair.Key));
                    if (last.TryGetValue(pair.Key, out var before) && before.Lane == pair.Value.Lane && before.Ahead == pair.Value.Ahead
                        && before.Gap >= need)
                    {
                        checks++;
                        closed += pair.Value.Gap < need - 0.01f ? 1 : 0;
                    }
                }

                last = now;
            });

            Assert.That(checks, Is.GreaterThan(1000), "ship-steps following another in a lane");
            Assert.That(closed, Is.Zero);
        }
    }
}
