using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Groups: formation slots for group moves, and separation between player ships.</summary>
    public sealed partial class Fleet
    {
        /// <summary>Gives each ship of the group its own formation slot. Ships are matched to slots from left to
        /// right across the direction of travel, so paths cross as little as possible.</summary>
        private void MoveGroup(int[] ships, Vector3 point)
        {
            var group = new List<int>();
            var centroid = Vector3.Zero;
            var visible = 0;
            var largest = SizeClass.Small;
            foreach (var ship in ships)
            {
                if (!CanTakeOrders(ship) || group.Contains(ship))
                {
                    continue;
                }

                group.Add(ship);
                largest = _class[ship].Size > largest ? _class[ship].Size : largest;
                if (IsVisible(ship))
                {
                    centroid += Positions[ship];
                    visible++;
                }
            }

            if (group.Count == 0)
            {
                return;
            }

            centroid = visible > 0 ? centroid / visible : Vector3.Zero;
            var forward = point - centroid;
            var slots = Formation.Slots(_formation[group[0]], group.Count, point, forward, Formation.Spacing(largest), _config.HeightBand);
            var flat = new Vector3(forward.X, 0f, forward.Z);
            var right = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(new Vector3(-flat.Z, 0f, flat.X)) : Vector3.UnitZ;

            float Side(int ship) => IsVisible(ship) ? Vector3.Dot(Positions[ship] - centroid, right) : 0f;
            var byShip = group.OrderBy(Side).ThenBy(s => s).ToArray();
            var bySlot = Enumerable.Range(0, slots.Length).OrderBy(i => Vector3.Dot(slots[i] - point, right)).ThenBy(i => i).ToArray();
            for (var i = 0; i < byShip.Length; i++)
            {
                Apply(OrderKind.Move, byShip[i], slots[bySlot[i]]);
            }
        }

        /// <summary>Player ships that hold or fly to a point push each other apart when closer than two ship lengths
        /// (of the bigger one), on the plane and in height. A flying ship keeps the push as an offset from its route,
        /// which fades when nobody is near. A holding ship stays where it was pushed: it yields and does not return to its
        /// slot. Ships docking, in lines or stranded are left alone; civilians are ignored. A holding ship inside a wreck's
        /// keep-out circle is moved to its edge.</summary>
        private void Separate()
        {
            _active.Clear();
            for (var ship = 0; ship < Count; ship++)
            {
                if (_state[ship] == PlayerShipState.Idle || _state[ship] == PlayerShipState.Moving
                    || _state[ship] == PlayerShipState.Following || _state[ship] == PlayerShipState.Engaging)
                {
                    _active.Add(ship);
                    _push[ship] = Vector3.Zero;
                }
            }

            for (var a = 0; a < _active.Count; a++)
            {
                var i = _active[a];
                for (var b = a + 1; b < _active.Count; b++)
                {
                    var j = _active[b];
                    var safe = 2f * Math.Max(Formation.ShipLength(_class[i].Size), Formation.ShipLength(_class[j].Size));
                    var delta = Positions[i] - Positions[j];
                    var distance = delta.Length();
                    if (distance >= safe)
                    {
                        continue;
                    }

                    // Two ships on the same spot part along a fixed direction chosen by their numbers.
                    var away = distance > 1e-3f ? delta / distance : new Vector3(MathF.Cos(i * 2.4f + j), 0f, MathF.Sin(i * 2.4f + j));
                    var push = away * (0.5f * (safe - distance));
                    _push[i] += push;
                    _push[j] -= push;
                }
            }

            foreach (var ship in _active)
            {
                var limit = 0.5f * _class[ship].Speed * _dt;
                var push = _push[ship];
                if (push.LengthSquared() > limit * limit)
                {
                    push = Vector3.Normalize(push) * limit;
                }

                Positions[ship] += push;
                if (_state[ship] == PlayerShipState.Idle)
                {
                    Positions[ship] = _world.Wrecks.PushOut(Positions[ship], Shots.Radius(_class[ship].Size)); // never left inside a wreck
                }

                if (_state[ship] == PlayerShipState.Moving)
                {
                    _avoid[ship] = push.LengthSquared() > 0f ? _avoid[ship] + push : World.MoveTowards(_avoid[ship], Vector3.Zero, 0.25f * _class[ship].Speed * _dt);
                }
            }
        }
    }
}
