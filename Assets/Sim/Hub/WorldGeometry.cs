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

        /// <summary>The inner end of a bay's tunnel: straight in from the door, <see cref="BayDef.TunnelDepth"/> deep.</summary>
        public Vector3 TunnelEnd(int bay) => Bays.Get(bay).Launch.Position - BayOutward(bay) * Bays.Get(bay).Def.TunnelDepth;

        /// <summary>
        /// Where a ship in a bay slot is, for drawing: a launching ship moves from the tunnel's end to the door over
        /// its slot time, a landing ship that reached the door moves on to the end. The ship passes the door at its
        /// <see cref="DoorSpeed"/> and speeds up or slows down evenly inside, so it never stops at the door.
        /// <paramref name="previous"/> is the spot one step earlier; for a landing ship that crossed the door in
        /// this step it lies outside, on the straight glide in. False for any other ship (the sim's own position
        /// applies). Read-only: the sim's rules and timings do not use it. <paramref name="id"/> is the bay
        /// registry id.
        /// </summary>
        public bool TryGetTunnel(int id, out Vector3 previous, out Vector3 current)
        {
            previous = current = default;
            var launching = Bays.IsLaunching(id);
            if (!launching && !Bays.IsAtDoor(id))
            {
                return false;
            }

            var bay = Bays.BayOf(id);
            var door = Bays.Get(bay).Launch.Position;
            var end = TunnelEnd(bay);
            var depth = Bays.Get(bay).Def.TunnelDepth;
            var slot = BayRegistry.SlotSeconds(Bays.SizeOf(id));
            var elapsed = Math.Clamp(slot - Bays.SlotTimeLeft(id), 0f, slot);
            var before = launching ? Math.Max(0f, elapsed - StepSeconds) : elapsed - StepSeconds;

            // A launch is a landing run backwards: it reaches the door at the speed it flies on with.
            var startSpeed = launching ? 2f * depth / slot - CruiseSpeed(id) : LandingSpeed(id);
            var from = launching ? end : door;
            var to = launching ? door : end;
            previous = Vector3.Lerp(from, to, TunnelDistance(depth, slot, startSpeed, before) / depth);
            current = Vector3.Lerp(from, to, TunnelDistance(depth, slot, startSpeed, elapsed) / depth);
            return true;
        }

        private bool IsMaintenance(int id) => id >= MaintenanceBase && id < PlayerBase;

        /// <summary>How fast a landing ship passes its bay door: maintenance ships fly in at their own speed, every
        /// other ship glides in (<see cref="GlideIntoBay"/> ends at the glide speed).</summary>
        private float LandingSpeed(int id) => IsMaintenance(id) ? _config.MaintenanceSpeed : _config.GlideSpeed;

        /// <summary>How fast a ship flies once launched: its own cruise speed.</summary>
        private float CruiseSpeed(int id) =>
            IsMaintenance(id) ? _config.MaintenanceSpeed
            : id >= PlayerBase ? Fleet.ClassOf(id - PlayerBase).Speed
            : Hub.SpeedOf(id);

        /// <summary>Metres covered after <paramref name="t"/> seconds of a tunnel trip <paramref name="depth"/> long
        /// that takes <paramref name="seconds"/> and starts at <paramref name="startSpeed"/>: even acceleration. The
        /// start speed is capped so the ship never stops or turns back before the end. Before the start
        /// (<paramref name="t"/> below 0) the ship is still outside, coming in at the start speed.</summary>
        private static float TunnelDistance(float depth, float seconds, float startSpeed, float t)
        {
            var start = Math.Clamp(startSpeed, 0f, 2f * depth / seconds);
            if (t < 0f)
            {
                return start * t;
            }

            var acceleration = 2f * (depth - start * seconds) / (seconds * seconds);
            return start * t + 0.5f * acceleration * t * t;
        }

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

        /// <summary>One tick of a landing ship heading into its bay: as fast as covering the rest in one slot time,
        /// but at least at the glide speed and at most at <paramref name="maxSpeed"/> (in practice small ships come
        /// in at their top speed, large ones at the glide speed). At the door it tells the bays, and the slot time
        /// starts.</summary>
        public Vector3 GlideIntoBay(int ship, Vector3 from, float maxSpeed)
        {
            var to = Bays.Get(Bays.BayOf(ship)).Launch.Position;
            var slot = BayRegistry.SlotSeconds(Bays.SizeOf(ship));
            var distance = Vector3.Distance(from, to);
            var speed = Math.Clamp(distance / slot, _config.GlideSpeed, Math.Max(maxSpeed, _config.GlideSpeed));
            var at = MoveTowards(from, to, speed * StepSeconds);
            if (at == to)
            {
                Bays.ReachDoor(ship, StepSeconds - distance / speed); // the slot time starts at the door
            }

            return at;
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
