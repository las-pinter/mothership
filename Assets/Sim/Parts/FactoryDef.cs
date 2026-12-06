using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>A factory a part provides: the ship roles it builds and the exit point in the part's own space,
    /// where ships too big for a bay leave.</summary>
    public sealed class FactoryDef
    {
        public FactoryDef(IReadOnlyList<ShipRole> builds, Pose exit)
        {
            if (builds == null || builds.Count == 0)
            {
                throw new ArgumentException("A factory must build at least one ship role.", nameof(builds));
            }

            Builds = builds;
            Exit = exit;
        }

        public IReadOnlyList<ShipRole> Builds { get; }
        public Pose Exit { get; }

        public bool CanBuild(ShipRole role)
        {
            for (var i = 0; i < Builds.Count; i++)
            {
                if (Builds[i] == role)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>A built factory part in a ship tree, with its exit in ship space.</summary>
    public readonly struct InstalledFactory
    {
        public InstalledFactory(int node, FactoryDef def, Pose exit)
        {
            Node = node;
            Def = def;
            Exit = exit;
        }

        public int Node { get; }
        public FactoryDef Def { get; }
        public Pose Exit { get; }
    }
}
