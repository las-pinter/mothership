using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>
    /// The lane gap (M6b): each step the ships on a lane are ordered by how far along it they are, and each may move
    /// at most up to its own gap behind the ship directly ahead (from where that ship was at the step's start), so it
    /// never closes in and goes no faster than the ship ahead; nobody overtakes. Lanes are one-way, so the opposite
    /// lane of an edge never holds a ship up.
    /// </summary>
    public static class LaneGaps
    {
        public readonly struct Entry
        {
            public Entry(int lane, float progress, float gap, int ship)
            {
                Lane = lane;
                Progress = progress;
                Gap = gap;
                Ship = ship;
            }

            public int Lane { get; }

            /// <summary>Metres along the lane from its start.</summary>
            public float Progress { get; }

            /// <summary>The room this ship keeps behind the ship ahead.</summary>
            public float Gap { get; }

            public int Ship { get; }
        }

        private sealed class Order : IComparer<Entry>
        {
            public static readonly Order Instance = new Order();

            public int Compare(Entry a, Entry b)
            {
                if (a.Lane != b.Lane) return a.Lane.CompareTo(b.Lane);
                if (a.Progress != b.Progress) return b.Progress.CompareTo(a.Progress); // the leader first
                return a.Ship.CompareTo(b.Ship);
            }
        }

        /// <summary>Sorts the first <paramref name="count"/> entries and writes, per ship, the most it may move this
        /// step: infinity for a lane's leader, else the room up to its gap (never below zero).</summary>
        public static void Limit(Entry[] entries, int count, float[] allowed)
        {
            Array.Sort(entries, 0, count, Order.Instance);
            for (var i = 0; i < count; i++)
            {
                var e = entries[i];
                allowed[e.Ship] = i > 0 && entries[i - 1].Lane == e.Lane
                    ? Math.Max(0f, entries[i - 1].Progress - e.Gap - e.Progress)
                    : float.PositiveInfinity;
            }
        }
    }
}
