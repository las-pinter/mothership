using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Where waiting lines, berths and bays lie, and short moves towards them. Shared by every ship in
    /// the world; ships are given by their registry id.</summary>
    public sealed partial class World
    {
        /// <summary>The n-th spot of a facility's waiting line: in front of the berth, away from the ship.</summary>
        public Vector3 FacilityLineSpot(int node, int index)
        {
            var berth = Facilities.Get(node).Berth.Position;
            return berth + Outward(berth) * (_config.ApproachDistance + index * _config.LineSpacing);
        }

        /// <summary>The n-th spot of a bay's landing line, along the bay's outward facing.</summary>
        public Vector3 BayLineSpot(int bay, int index)
        {
            var launch = Bays.Get(bay).Launch;
            return launch.Position + BayOutward(bay) * (_config.ApproachDistance + index * _config.LineSpacing);
        }

        public Vector3 BayOutward(int bay) => Vector3.Transform(Vector3.UnitZ, Bays.Get(bay).Launch.Rotation);

        /// <summary>The berth spot of a berthed ship.</summary>
        public Vector3 BerthPosition(int ship) => BerthSpot(Facilities.FacilityOf(ship), Facilities.BerthIndex(ship));

        /// <summary>The n-th berth of a facility: berths sit side by side across the berth point.</summary>
        public Vector3 BerthSpot(int node, int index)
        {
            var facility = Facilities.Get(node);
            var side = Vector3.Transform(Vector3.UnitX, facility.Berth.Rotation);
            var offset = index - 0.5f * (facility.Def.Berths - 1);
            return facility.Berth.Position + side * offset * _config.BerthSpacing;
        }

        /// <summary>One tick of a landing ship heading into its bay, timed to arrive as its slot time ends, at
        /// least at the glide speed and at most at <paramref name="maxSpeed"/>.</summary>
        public Vector3 GlideIntoBay(int ship, Vector3 from, float maxSpeed)
        {
            var to = Bays.Get(Bays.BayOf(ship)).Launch.Position;
            var left = Math.Max(Bays.SlotTimeLeft(ship), StepSeconds);
            var speed = Math.Clamp(Vector3.Distance(from, to) / left, _config.GlideSpeed, Math.Max(maxSpeed, _config.GlideSpeed));
            return MoveTowards(from, to, speed * StepSeconds);
        }

        /// <summary>One tick of a glide along a line or into a berth.</summary>
        public Vector3 Glide(Vector3 from, Vector3 to) => MoveTowards(from, to, _config.GlideSpeed * StepSeconds);

        public static Vector3 MoveTowards(Vector3 from, Vector3 to, float step)
        {
            var delta = to - from;
            var distance = delta.Length();
            return distance <= step ? to : from + delta * (step / distance);
        }

        /// <summary>Away from the ship's centre on the plane; +Z for a point at the centre.</summary>
        public static Vector3 Outward(Vector3 point)
        {
            var flat = new Vector3(point.X, 0f, point.Z);
            var length = flat.Length();
            return length > 1e-3f ? flat / length : Vector3.UnitZ;
        }
    }
}
