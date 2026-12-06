using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    public class WorldGeometryTests
    {
        [Test]
        public void BerthSpots_SitSideBySide_CentredOnTheBerthPoint()
        {
            var (tree, hub) = Setup(Config(start: 0), (Port, Dock()));
            hub.World.Step();
            var dock = tree.Facilities().Single();

            var spots = Enumerable.Range(0, dock.Def.Berths).Select(i => hub.World.BerthSpot(dock.Node, i)).ToArray();

            var centre = spots.Aggregate(Vector3.Zero, (sum, s) => sum + s) / spots.Length;
            Assert.That(Vector3.Distance(centre, dock.Berth.Position), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(spots[0], spots[1]), Is.EqualTo(new HubConfig().BerthSpacing).Within(1e-3f));
        }
    }
}
