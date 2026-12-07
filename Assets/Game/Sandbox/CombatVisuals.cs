using System;
using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>A short white flash where a body was destroyed: it starts at <see cref="Size"/> and shrinks away.</summary>
    public struct CombatFlash
    {
        public Vector3 Position;
        public float Size;
        public float Age;
    }

    /// <summary>
    /// The look of combat, read from the sim each frame: enemies in red (the frigate as its model), shots as short
    /// streaks (cyan for the player's side, orange for enemies), grey wrecks that get darker as they are hit,
    /// escape pods as tiny white dots (dry player pods blink while they wait for rescue; dry enemy pods stay steady)
    /// and a white flash where a body was destroyed. Shapes, sizes and
    /// colours are the constants below.
    /// </summary>
    public sealed class CombatVisuals
    {
        public const float FlashSeconds = 0.4f;
        private const float FlashScale = 2.5f; // a flash starts this many ship lengths wide
        private const float MothershipFlash = 400f;
        private const float PodFlash = 12f;
        private const float TracerLength = 30f;
        private const float TracerWidth = 1.5f;
        private const float PodSize = 6f;
        private const float PodBlinkHz = 2f;

        /// <summary>Wrecks are drawn in this many shades, from fresh to nearly broken.</summary>
        public const int WreckShades = 4;

        public static readonly Color EnemyColor = new Color(1f, 0.12f, 0.1f);
        public static readonly Color PlayerTracerColor = new Color(0.5f, 1f, 1f);
        public static readonly Color EnemyTracerColor = new Color(1f, 0.55f, 0.1f);
        public static readonly Color FlashColor = Color.white;
        public static readonly Color PodColor = Color.white;
        private static readonly Color WreckFresh = new Color(0.5f, 0.5f, 0.52f);
        private static readonly Color WreckBroken = new Color(0.2f, 0.2f, 0.21f);

        private readonly List<CombatFlash> _flashes = new List<CombatFlash>();
        private int _seen;

        /// <summary>Flashes still showing.</summary>
        public IReadOnlyList<CombatFlash> Flashes => _flashes;

        /// <summary>Starts a flash for each destruction the sim listed since the last call.</summary>
        public void Observe(World world)
        {
            var destroyed = world.Destroyed;
            for (var i = _seen; i < destroyed.Count; i++)
            {
                var d = destroyed[i];
                _flashes.Add(new CombatFlash { Position = PartConverter.ToUnity(d.Position), Size = FlashSize(world, d) });
            }

            _seen = destroyed.Count;
        }

        /// <summary>A sim step starts and clears its list of destructions.</summary>
        public void StepStarts() => _seen = 0;

        /// <summary>Ages the flashes by <paramref name="seconds"/> of real time and drops the finished ones.</summary>
        public void Age(float seconds)
        {
            for (var i = _flashes.Count - 1; i >= 0; i--)
            {
                var flash = _flashes[i];
                flash.Age += seconds;
                if (flash.Age >= FlashSeconds)
                {
                    _flashes.RemoveAt(i);
                }
                else
                {
                    _flashes[i] = flash;
                }
            }
        }

        /// <summary>The colour of a wreck with <paramref name="hp"/> of <paramref name="max"/> left: one of
        /// <see cref="WreckShades"/> greys, darker the more it was hit.</summary>
        public static Color WreckColor(float hp, float max)
        {
            var lost = max > 0f ? 1f - Mathf.Clamp01(hp / max) : 0f;
            var shade = Mathf.Min(WreckShades - 1, Mathf.FloorToInt(lost * WreckShades));
            return Color.Lerp(WreckFresh, WreckBroken, shade / (float)(WreckShades - 1));
        }

        /// <summary>Hands one cube per shape to <paramref name="add"/>. <paramref name="alpha"/> places moving bodies
        /// between their last two sim positions; <paramref name="time"/> drives the blinking.</summary>
        public void Draw(World world, ShipModels models, Action<Color, Matrix4x4> add, float alpha, float time)
        {
            DrawEnemies(world.Enemies, models, add, alpha);
            DrawWrecks(world.Wrecks, models, add);
            DrawShots(world.Shots, add, alpha);
            DrawPods(world.Pods, add, alpha, time);
            foreach (var flash in _flashes)
            {
                var size = flash.Size * (1f - flash.Age / FlashSeconds);
                add(FlashColor, Matrix4x4.TRS(flash.Position, Quaternion.identity, Vector3.one * size));
            }
        }

        private static void DrawEnemies(Enemies enemies, ShipModels models, Action<Color, Matrix4x4> add, float alpha)
        {
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                if (!enemies.IsVisible(ship))
                {
                    continue;
                }

                var at = Between(enemies.PreviousPositions[ship], enemies.Positions[ship], alpha);
                var def = enemies.ClassOf(ship);
                Body(add, models, def, at, PartConverter.ToUnity(enemies.HeadingOf(ship)), EnemyColor);
            }
        }

        private static void DrawWrecks(Wrecks wrecks, ShipModels models, Action<Color, Matrix4x4> add)
        {
            for (var wreck = 0; wreck < wrecks.Count; wreck++)
            {
                if (!wrecks.IsAlive(wreck))
                {
                    continue;
                }

                var color = WreckColor(wrecks.HpOf(wreck), wrecks.MaxHpOf(wreck));
                Body(add, models, wrecks.ClassOf(wreck), PartConverter.ToUnity(wrecks.Positions[wreck]),
                    PartConverter.ToUnity(wrecks.HeadingOf(wreck)), color);
            }
        }

        private static void DrawShots(Shots shots, Action<Color, Matrix4x4> add, float alpha)
        {
            for (var shot = 0; shot < shots.Count; shot++)
            {
                var from = PartConverter.ToUnity(shots.PreviousPositions[shot]);
                var to = PartConverter.ToUnity(shots.Positions[shot]);
                var flown = to - from;
                if (flown.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                var direction = flown.normalized;
                var head = Vector3.LerpUnclamped(from, to, alpha);
                var color = shots.ShooterOf(shot).Kind == BodyKind.Enemy ? EnemyTracerColor : PlayerTracerColor;
                add(color, Matrix4x4.TRS(head - direction * (TracerLength * 0.5f), Quaternion.LookRotation(direction),
                    new Vector3(TracerWidth, TracerWidth, TracerLength)));
            }
        }

        private static void DrawPods(Pods pods, Action<Color, Matrix4x4> add, float alpha, float time)
        {
            var blinkOn = Mathf.Repeat(time * PodBlinkHz, 1f) < 0.5f;
            for (var pod = 0; pod < pods.Count; pod++)
            {
                if (!pods.IsVisible(pod) || (!blinkOn && pods.StateOf(pod) == PodState.Stranded && pods.SideOf(pod) == PodSide.Player))
                {
                    continue;
                }

                add(PodColor, Matrix4x4.TRS(Between(pods.PreviousPositions[pod], pods.Positions[pod], alpha), Quaternion.identity,
                    Vector3.one * PodSize));
            }
        }

        /// <summary>A ship-shaped body in one colour: its class's model, level on the plane, or a plain box facing
        /// <paramref name="heading"/>.</summary>
        private static void Body(Action<Color, Matrix4x4> add, ShipModels models, ShipClassDef def, Vector3 at, Vector3 heading,
            Color color)
        {
            if (models.TryGet(def.Id, out var model))
            {
                var flat = new Vector3(heading.x, 0f, heading.z);
                var root = Matrix4x4.TRS(at, flat.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(flat) : Quaternion.identity, Vector3.one);
                foreach (var (local, _) in model)
                {
                    add(color, root * local);
                }

                return;
            }

            var length = Formation.ShipLength(def.Size);
            var rotation = heading.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(heading) : Quaternion.identity;
            add(color, Matrix4x4.TRS(at, rotation, new Vector3(length * 0.4f, length * 0.25f, length)));
        }

        private static float FlashSize(World world, Destruction d)
        {
            switch (d.Kind)
            {
                case BodyKind.Player:
                    return FlashScale * Formation.ShipLength(world.Fleet.ClassOf(d.Index).Size);
                case BodyKind.Enemy:
                    return FlashScale * Formation.ShipLength(world.Enemies.ClassOf(d.Index).Size);
                case BodyKind.Civilian:
                    return FlashScale * Formation.ShipLength(world.Hub.SizeOf(d.Index));
                case BodyKind.Mothership:
                    return MothershipFlash;
                default:
                    return PodFlash;
            }
        }

        private static Vector3 Between(System.Numerics.Vector3 previous, System.Numerics.Vector3 current, float alpha) =>
            Vector3.LerpUnclamped(PartConverter.ToUnity(previous), PartConverter.ToUnity(current), alpha);
    }
}
