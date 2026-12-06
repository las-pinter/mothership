using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Fleet
{
    /// <summary>Where the parade's class blocks stand around the hull outline.</summary>
    public class ParadeLayoutTests
    {
        /// <summary>The base mothership's outline with the 40 m skirt margin: x -540..540, z -165..165.</summary>
        private static readonly Vector2[] Box =
        {
            new Vector2(-540f, -165f), new Vector2(540f, -165f), new Vector2(540f, 165f), new Vector2(-540f, 165f),
        };

        private static ParadeLayout Layout(Vector2[] footprint = null) => new ParadeLayout(footprint ?? Box, new HubConfig());

        private static void AssertAt(Vector3 actual, float x, float z)
        {
            Assert.That(actual.X, Is.EqualTo(x).Within(0.01f), "x");
            Assert.That(actual.Y, Is.EqualTo(0f).Within(0.01f), "on the plane");
            Assert.That(actual.Z, Is.EqualTo(z).Within(0.01f), "z");
        }

        [Test]
        public void Fighters_StandAheadOfTheBow_InRowsOfFive()
        {
            var layout = Layout();
            AssertAt(layout.Slot(ShipRole.Fighter, 0), 690f, -80f);
            AssertAt(layout.Slot(ShipRole.Fighter, 2), 690f, 0f);
            AssertAt(layout.Slot(ShipRole.Fighter, 4), 690f, 80f);
            AssertAt(layout.Slot(ShipRole.Fighter, 5), 730f, -80f);
        }

        [Test]
        public void Frigates_AlternateBetweenTheFlanks_FromTheBowAft()
        {
            var layout = Layout();
            AssertAt(layout.Slot(ShipRole.Frigate, 0), 480f, 315f);
            AssertAt(layout.Slot(ShipRole.Frigate, 1), 480f, -315f);
            AssertAt(layout.Slot(ShipRole.Frigate, 2), 360f, 315f);
            AssertAt(layout.Slot(ShipRole.Frigate, 3), 360f, -315f);
        }

        [Test]
        public void Miners_StandBehindTheStern_InRowsOfFive()
        {
            var layout = Layout();
            AssertAt(layout.Slot(ShipRole.Miner, 0), -690f, -120f);
            AssertAt(layout.Slot(ShipRole.Miner, 4), -690f, 120f);
            AssertAt(layout.Slot(ShipRole.Miner, 5), -750f, -120f);
        }

        [Test]
        public void Tankers_TakeTheRowsAfterTheMiners()
        {
            var layout = Layout();
            AssertAt(layout.Slot(ShipRole.Tanker, 0, minersInParade: 0), -690f, -120f);
            AssertAt(layout.Slot(ShipRole.Tanker, 0, minersInParade: 3), -750f, -120f);
            AssertAt(layout.Slot(ShipRole.Tanker, 6, minersInParade: 5), -810f, -60f);
        }

        [Test]
        public void ABiggerOutline_MovesTheBlocksOut()
        {
            var wide = Box.Select(p => p * 2f).ToArray();
            AssertAt(Layout(wide).Slot(ShipRole.Fighter, 2), 1230f, 0f);
            AssertAt(Layout(wide).Slot(ShipRole.Frigate, 0), 1020f, 480f);
        }

        [Test]
        public void EverySlot_IsAtLeastTheGapOutsideTheOutline()
        {
            var layout = Layout();
            var gap = new HubConfig().ParadeGap;
            foreach (var role in new[] { ShipRole.Fighter, ShipRole.Miner, ShipRole.Tanker, ShipRole.Frigate })
            {
                for (var i = 0; i < 40; i++)
                {
                    var slot = layout.Slot(role, i, minersInParade: 7);
                    var outsideX = System.Math.Max(-540f - slot.X, slot.X - 540f);
                    var outsideZ = System.Math.Max(-165f - slot.Z, slot.Z - 165f);
                    Assert.That(System.Math.Max(outsideX, outsideZ), Is.GreaterThanOrEqualTo(gap - 0.01f), $"{role} {i}");
                }
            }
        }

        [Test]
        public void TheParade_FacesTheBow()
        {
            Assert.That(ParadeLayout.Facing, Is.EqualTo(Vector3.UnitX));
        }

        [Test]
        public void TheSameInputs_GiveTheSameSlots()
        {
            for (var i = 0; i < 12; i++)
            {
                Assert.That(Layout().Slot(ShipRole.Tanker, i, 4), Is.EqualTo(Layout().Slot(ShipRole.Tanker, i, 4)));
            }
        }

        [Test]
        public void Config_RejectsANonPositiveParadeSpacing()
        {
            var config = new HubConfig { FrigateParadeSpacing = 0f };
            Assert.Throws<System.ArgumentException>(config.Validate);
        }
    }
}
