using System.Collections.Generic;

namespace Mothership.Sim
{
    public sealed partial class ShipTree
    {
        /// <summary>The factories of all built parts, in node id order, with exits in ship space.</summary>
        public IReadOnlyList<InstalledFactory> Factories()
        {
            var list = new List<InstalledFactory>();
            foreach (var id in _ids)
            {
                var factory = _nodes[id].Part?.Factory;
                if (factory != null && _nodes[id].IsBuilt)
                {
                    list.Add(new InstalledFactory(id, factory, _nodes[id].World.Compose(factory.Exit)));
                }
            }

            return list;
        }
    }
}
