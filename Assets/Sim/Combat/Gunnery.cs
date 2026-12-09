using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Fires every weapon each step. Each step it first sorts every hittable ship into <see cref="Bodies"/> (shots and
    /// line checks share it). A hardpoint that is ready keeps its target while the target stays valid, else picks the
    /// nearest valid one: hostile, alive, within range, inside the hardpoint's arc, and, for turrets, with a clear line (no
    /// hull box, and no ship of its own side, between the muzzle and the target). Player ships and the
    /// mothership's built weapon parts fire at enemies; enemies fire at player ships and the mothership, never at
    /// civilians. A ship's fight target (<see cref="Fleet.EngagedOf"/>, <see cref="Enemies.TargetOf"/>) comes first whenever a hardpoint
    /// can shoot it. A Passive ship fires only at the target of an Attack order. A hardpoint that finds nothing looks again
    /// after <see cref="RetrySeconds"/>. Ships inside, destroyed ones and the turrets of a lost mothership do not fire.
    /// </summary>
    public sealed partial class Gunnery
    {
        /// <summary>A hardpoint that found no target looks again after this long.</summary>
        public const float RetrySeconds = 0.5f;

        /// <summary>Shots leave a turret this far out along its facing (inside its own box).</summary>
        private const float MuzzleOffset = 1f;

        /// <summary>The own-part value for a ship's hardpoint: no hull box is its own.</summary>
        private const int NoPart = -1;

        private readonly World _world;
        private readonly float _dt;
        private readonly HardpointState[][] _player;
        private readonly HardpointState[][] _enemy;
        private readonly HullHardpoints<HardpointState> _hull = new HullHardpoints<HardpointState>();

        internal Gunnery(World world, HubConfig config)
        {
            _world = world;
            _dt = config.StepSeconds;
            _player = new HardpointState[config.MaxPlayerShips][];
            _enemy = new HardpointState[config.MaxEnemies][];
        }

        internal BodyGrid Bodies { get; } = new BodyGrid();

        /// <summary>A new ship took this number: its hardpoints are rebuilt at its next step, with no target and each part
        /// of the way into its first reload (<see cref="FirstReload"/>).</summary>
        internal void Reset(BodyRef body)
        {
            var table = body.Kind == BodyKind.Player ? _player : _enemy;
            table[body.Index] = null;
        }

        internal void HullChanged() => _hull.OutOfDate = true;

        internal void Step()
        {
            if (_world.Enemies.Alive == 0 && _world.Shots.Count == 0)
            {
                return; // nothing to shoot at and nothing in flight: no work for a peaceful hub
            }

            Bodies.Fill(_world);
            _hull.Update(_world.Tree);

            var fleet = _world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (fleet.IsVisible(ship) && !fleet.HoldsFire(ship))
                {
                    var engaged = fleet.EngagedOf(ship);
                    var preferred = engaged >= 0 ? new BodyRef(BodyKind.Enemy, engaged) : BodyRef.None;
                    FireShip(new BodyRef(BodyKind.Player, ship), fleet.ClassOf(ship), fleet.Positions[ship], fleet.HeadingOf(ship), _player,
                        preferred, onlyPreferred: fleet.StanceOf(ship) == Stance.Passive);
                }
            }

            var enemies = _world.Enemies;
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                if (enemies.IsVisible(ship))
                {
                    FireShip(new BodyRef(BodyKind.Enemy, ship), enemies.ClassOf(ship), enemies.Positions[ship], enemies.HeadingOf(ship), _enemy,
                        enemies.TargetOf(ship), onlyPreferred: false);
                }
            }

            if (_world.Lost)
            {
                return;
            }

            var mothership = new BodyRef(BodyKind.Mothership, 0);
            foreach (var entry in _hull.Hardpoints)
            {
                var forward = Vector3.Transform(Vector3.UnitZ, entry.Pose.Rotation);
                Fire(mothership, entry.Node, entry.Hardpoint, entry.Pose.Position + forward * MuzzleOffset, forward, entry.State, BodyRef.None, false);
            }
        }

        private void FireShip(BodyRef shooter, ShipClassDef def, Vector3 position, Vector3 heading, HardpointState[][] table,
            BodyRef preferred, bool onlyPreferred)
        {
            var hardpoints = def.Hardpoints;
            if (hardpoints.Count == 0)
            {
                return;
            }

            var states = table[shooter.Index];
            if (states == null || states.Length != hardpoints.Count)
            {
                states = new HardpointState[hardpoints.Count];
                for (var m = 0; m < states.Length; m++)
                {
                    states[m] = new HardpointState { Cooldown = FirstReload(shooter.Index * states.Length + m, hardpoints[m].Weapon) };
                }

                table[shooter.Index] = states;
            }

            var yaw = Headings.Yaw(heading);
            for (var m = 0; m < hardpoints.Count; m++)
            {
                var hardpoint = hardpoints[m];
                var rotation = Quaternion.Concatenate(hardpoint.Local.Rotation, yaw);
                var forward = Vector3.Transform(Vector3.UnitZ, rotation);
                var origin = position + Vector3.Transform(hardpoint.Local.Position, yaw);
                Fire(shooter, NoPart, hardpoint, origin, forward, states[m], preferred, onlyPreferred);
            }
        }

        /// <summary>A new ship's hardpoint starts part of the way into its reload, by its number <paramref name="n"/>,
        /// so the guns of ships that appear together do not all fire (and pick targets) in the same step.</summary>
        private float FirstReload(int n, WeaponDef weapon)
        {
            var period = Math.Max(1, (int)MathF.Round(1f / (weapon.ShotsPerSecond * _dt)));
            return n % period * _dt;
        }

        /// <summary>Fires the hardpoint when it is ready: at the preferred target when it can, else (unless only the preferred
        /// one may be shot) at its kept target or the nearest valid one. <paramref name="ownPart"/> is the mothership
        /// weapon part's node, whose boxes never block its own line, or <see cref="NoPart"/> for a ship's hardpoint.</summary>
        private void Fire(BodyRef shooter, int ownPart, Hardpoint hardpoint, Vector3 origin, Vector3 forward, HardpointState state, BodyRef preferred, bool onlyPreferred)
        {
            state.Cooldown -= _dt;
            if (state.Cooldown > 0f)
            {
                return;
            }

            Vector3 aim;
            if (preferred.Index >= 0 && Valid(shooter, ownPart, hardpoint, origin, forward, preferred, out aim))
            {
                state.Target = preferred;
            }
            else if (onlyPreferred)
            {
                state.Target = BodyRef.None;
                state.Cooldown = RetrySeconds;
                return;
            }
            else if (!Valid(shooter, ownPart, hardpoint, origin, forward, state.Target, out aim))
            {
                state.Target = Pick(shooter, ownPart, hardpoint, origin, forward, out aim);
                if (state.Target.Index < 0)
                {
                    state.Cooldown = RetrySeconds;
                    return;
                }
            }

            if (hardpoint.HalfAngleDegrees >= Hardpoint.TurretHalfAngle)
            {
                aim = Lead(state.Target, origin, aim, hardpoint.Weapon.ShotSpeed);
            }

            _world.Shots.Fire(shooter, origin, aim - origin, hardpoint.Weapon);
            state.Cooldown = Math.Max(state.Cooldown, 0f) + 1f / hardpoint.Weapon.ShotsPerSecond;
        }

        /// <summary>Where a turret's shot meets a target that keeps its velocity of the last step (Las, 2026-12-09:
        /// turrets and cannons lead, fighter guns do not). The mothership does not move.</summary>
        private Vector3 Lead(BodyRef target, Vector3 origin, Vector3 aim, float shotSpeed)
        {
            Vector3 velocity;
            switch (target.Kind)
            {
                case BodyKind.Player:
                    velocity = (_world.Fleet.Positions[target.Index] - _world.Fleet.PreviousPositions[target.Index]) / _dt;
                    break;
                case BodyKind.Enemy:
                    velocity = (_world.Enemies.Positions[target.Index] - _world.Enemies.PreviousPositions[target.Index]) / _dt;
                    break;
                default:
                    return aim;
            }

            var at = aim;
            for (var i = 0; i < 3; i++) // a few refinements: the flight time depends on the point
            {
                at = aim + velocity * (Vector3.Distance(origin, at) / shotSpeed);
            }

            return at;
        }

        internal sealed class HardpointState
        {
            public float Cooldown;
            public BodyRef Target = BodyRef.None;
        }
    }
}
