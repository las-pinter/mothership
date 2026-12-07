using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Fires every weapon each step. Each step it first sorts every hittable ship into <see cref="Bodies"/> (shots and
    /// line checks share it). A mount that is ready keeps its target while the target stays valid, else picks the
    /// nearest valid one: hostile, alive, within range, inside the mount's arc, and, for turrets, with a clear line (no
    /// hull box, and no ship of its own side or civilian, between the muzzle and the target). Player ships and the
    /// mothership's built weapon parts fire at enemies; enemies fire at player ships, civilians and the mothership. A
    /// ship's fight target (<see cref="Fleet.EngagedOf"/>, <see cref="Enemies.TargetOf"/>) comes first whenever a mount
    /// can shoot it. A Passive ship fires only at the target of an Attack order. A mount that finds nothing looks again
    /// after <see cref="RetrySeconds"/>. Ships inside, destroyed ones and the turrets of a lost mothership do not fire.
    /// </summary>
    public sealed partial class Gunnery
    {
        /// <summary>A mount that found no target looks again after this long.</summary>
        public const float RetrySeconds = 0.5f;

        /// <summary>Shots leave a turret this far out along its facing (inside its own box).</summary>
        private const float MuzzleOffset = 1f;

        private readonly World _world;
        private readonly float _dt;
        private readonly MountState[][] _player;
        private readonly MountState[][] _enemy;
        private readonly HullMounts<MountState> _hull = new HullMounts<MountState>();

        internal Gunnery(World world, HubConfig config)
        {
            _world = world;
            _dt = config.StepSeconds;
            _player = new MountState[config.MaxPlayerShips][];
            _enemy = new MountState[config.MaxEnemies][];
        }

        internal BodyGrid Bodies { get; } = new BodyGrid();

        /// <summary>A new ship took this number: its mounts start ready, with no target.</summary>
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
            foreach (var mount in _hull.Mounts)
            {
                var forward = Vector3.Transform(Vector3.UnitZ, mount.Pose.Rotation);
                Fire(mothership, mount.Mount, mount.Pose.Position + forward * MuzzleOffset, forward, mount.State, BodyRef.None, false);
            }
        }

        private void FireShip(BodyRef shooter, ShipClassDef def, Vector3 position, Vector3 heading, MountState[][] table,
            BodyRef preferred, bool onlyPreferred)
        {
            var mounts = def.Mounts;
            if (mounts.Count == 0)
            {
                return;
            }

            var states = table[shooter.Index];
            if (states == null || states.Length != mounts.Count)
            {
                states = new MountState[mounts.Count];
                for (var m = 0; m < states.Length; m++)
                {
                    states[m] = new MountState();
                }

                table[shooter.Index] = states;
            }

            var yaw = Headings.Yaw(heading);
            for (var m = 0; m < mounts.Count; m++)
            {
                var mount = mounts[m];
                var rotation = Quaternion.Concatenate(mount.Local.Rotation, yaw);
                var forward = Vector3.Transform(Vector3.UnitZ, rotation);
                var origin = position + Vector3.Transform(mount.Local.Position, yaw);
                Fire(shooter, mount, origin, forward, states[m], preferred, onlyPreferred);
            }
        }

        /// <summary>Fires the mount when it is ready: at the preferred target when it can, else (unless only the preferred
        /// one may be shot) at its kept target or the nearest valid one.</summary>
        private void Fire(BodyRef shooter, WeaponMount mount, Vector3 origin, Vector3 forward, MountState state, BodyRef preferred, bool onlyPreferred)
        {
            state.Cooldown -= _dt;
            if (state.Cooldown > 0f)
            {
                return;
            }

            Vector3 aim;
            if (preferred.Index >= 0 && Valid(shooter, mount, origin, forward, preferred, out aim))
            {
                state.Target = preferred;
            }
            else if (onlyPreferred)
            {
                state.Target = BodyRef.None;
                state.Cooldown = RetrySeconds;
                return;
            }
            else if (!Valid(shooter, mount, origin, forward, state.Target, out aim))
            {
                state.Target = Pick(shooter, mount, origin, forward, out aim);
                if (state.Target.Index < 0)
                {
                    state.Cooldown = RetrySeconds;
                    return;
                }
            }

            _world.Shots.Fire(shooter, origin, aim - origin, mount.Weapon);
            state.Cooldown = Math.Max(state.Cooldown, 0f) + 1f / mount.Weapon.ShotsPerSecond;
        }

        internal sealed class MountState
        {
            public float Cooldown;
            public BodyRef Target = BodyRef.None;
        }
    }
}
