using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>Construction sites: parts attached with <c>asSite</c> that drones build by adding work.</summary>
    public sealed partial class ShipTree
    {
        /// <summary>Open construction sites in placement order (node id order). A snapshot.</summary>
        public IReadOnlyList<int> Sites => _sites.ToArray();

        public int SiteCount => _sites.Count;

        /// <summary>The open site at a position in placement order; 0 is the oldest.</summary>
        public int SiteAt(int index) => _sites[index];

        /// <summary>True for the hull and every finished part; false for a construction site.</summary>
        public bool IsBuilt(int node) => Get(node).IsBuilt;

        /// <summary>Work done on a node, 0 to its part's work amount; the full amount once built.</summary>
        public float WorkDone(int node)
        {
            var n = Get(node);
            return n.IsBuilt ? n.Part?.WorkAmount ?? 0f : n.Work;
        }

        /// <summary>Share of the work done, 0 to 1; 1 once built.</summary>
        public float Progress(int node)
        {
            var n = Get(node);
            return n.IsBuilt ? 1f : n.Work / n.Part.WorkAmount;
        }

        /// <summary>True when a site may be worked on: its parent is built.</summary>
        public bool CanWork(int node)
        {
            var n = Get(node);
            return !n.IsBuilt && _nodes[n.Parent].IsBuilt;
        }

        /// <summary>Adds drone work to a site. Completes it (and bumps <see cref="Version"/>, so its facilities,
        /// bays and slots switch on) when the work reaches the part's amount. Returns true on completion.</summary>
        public bool AddWork(int node, float amount)
        {
            if (!(amount >= 0f) || float.IsInfinity(amount))
            {
                throw new ArgumentException("Work must be finite and not negative.", nameof(amount));
            }

            var n = Get(node);
            if (n.IsBuilt)
            {
                return false;
            }

            if (!_nodes[n.Parent].IsBuilt)
            {
                throw new InvalidOperationException($"Site {node} cannot be worked before its parent {n.Parent} is built.");
            }

            n.Work = MathF.Min(n.Part.WorkAmount, n.Work + amount);
            if (n.Work < n.Part.WorkAmount)
            {
                return false;
            }

            n.IsBuilt = true;
            _sites.Remove(node);
            Version++;
            return true;
        }
    }
}
