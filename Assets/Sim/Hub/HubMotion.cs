using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Short moves near the ship: glides along waiting lines, into berths and into bays, and where the
    /// line spots lie.</summary>
    public sealed partial class Hub
    {
        /// <summary>Moves at most one tick of the given speed towards a point.</summary>
        private void Glide(int ship, Vector3 to, float speed)
        {
            Positions[ship] = MoveTowards(Positions[ship], to, speed * _dt);
        }

        /// <summary>A landing ship heads into the bay so that it arrives as its slot time ends, no faster than its
        /// own top speed range allows.</summary>
        private void GlideIntoBay(int ship)
        {
            var to = _bays.Get(_bays.BayOf(ship)).Launch.Position;
            var left = Math.Max(_bays.SlotTimeLeft(ship), _dt);
            var speed = Math.Clamp(Vector3.Distance(Positions[ship], to) / left, _config.GlideSpeed, _config.MaxSpeed);
            Glide(ship, to, speed);
        }

        private static Vector3 MoveTowards(Vector3 from, Vector3 to, float step)
        {
            var delta = to - from;
            var distance = delta.Length();
            return distance <= step ? to : from + delta * (step / distance);
        }

        /// <summary>The n-th spot of a facility's waiting line: in front of the berth, away from the ship.</summary>
        private Vector3 FacilityLineSpot(int node, int index)
        {
            var berth = _registry.Get(node).Berth.Position;
            return berth + Outward(berth) * (_config.ApproachDistance + index * _config.LineSpacing);
        }

        /// <summary>The n-th spot of a bay's landing line, along the bay's outward facing.</summary>
        private Vector3 BayLineSpot(int bay, int index)
        {
            var launch = _bays.Get(bay).Launch;
            var outward = Vector3.Transform(Vector3.UnitZ, launch.Rotation);
            return launch.Position + outward * (_config.ApproachDistance + index * _config.LineSpacing);
        }

        /// <summary>Away from the ship's centre on the plane; +Z for a point at the centre.</summary>
        private static Vector3 Outward(Vector3 point)
        {
            var flat = new Vector3(point.X, 0f, point.Z);
            var length = flat.Length();
            return length > 1e-3f ? flat / length : Vector3.UnitZ;
        }

        private Vector3 BerthPosition(int ship)
        {
            var facility = _registry.Get(_registry.FacilityOf(ship));
            var side = Vector3.Transform(Vector3.UnitX, facility.Berth.Rotation);
            var offset = _registry.BerthIndex(ship) - 0.5f * (facility.Def.Berths - 1);
            return facility.Berth.Position + side * offset * _config.BerthSpacing;
        }
    }
}
