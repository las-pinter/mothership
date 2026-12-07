using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>The mothership's hull HP, the list of bodies destroyed during the last step, and the wrecks they leave.</summary>
    public sealed partial class World
    {
        private readonly List<Destruction> _destroyed = new List<Destruction>();

        /// <summary>The mothership's hull HP; at zero it is destroyed and the game is lost.</summary>
        public float MothershipHp { get; private set; }

        /// <summary>The mothership's hull HP when undamaged.</summary>
        public float MothershipMaxHp => _config.MothershipHp;

        /// <summary>The mothership is destroyed.</summary>
        public bool Lost { get; private set; }

        /// <summary>Bodies destroyed since the start of the last step, in the order they died. The list is cleared when
        /// a step starts, so damage applied between steps is reported only until the next step begins.</summary>
        public IReadOnlyList<Destruction> Destroyed => _destroyed;

        /// <summary>Damages the mothership. Returns true when this hit destroys it.</summary>
        public bool DamageMothership(float amount)
        {
            RequireDamage(amount);
            if (Lost)
            {
                return false;
            }

            MothershipHp = Math.Max(0f, MothershipHp - amount);
            if (MothershipHp > 0f)
            {
                return false;
            }

            Lost = true;
            ReportDestroyed(new Destruction(BodyKind.Mothership, 0, Vector3.Zero));
            return true;
        }

        /// <summary>Records a destruction; a player or enemy ship leaves a wreck and may launch an escape pod, a
        /// civilian launches a decorative pod.</summary>
        internal void ReportDestroyed(Destruction destruction)
        {
            _destroyed.Add(destruction);
            switch (destruction.Kind)
            {
                case BodyKind.Player:
                    Wrecks.Add(BodyKind.Player, Fleet.ClassOf(destruction.Index), destruction.Position, Fleet.HeadingOf(destruction.Index));
                    Pods.Escape(PodSide.Player, Fleet.ClassOf(destruction.Index).Crew, destruction.Position);
                    break;
                case BodyKind.Enemy:
                    Wrecks.Add(BodyKind.Enemy, Enemies.ClassOf(destruction.Index), destruction.Position, Enemies.HeadingOf(destruction.Index));
                    Pods.Escape(PodSide.Enemy, Enemies.ClassOf(destruction.Index).Crew, destruction.Position);
                    break;
                case BodyKind.Civilian:
                    Pods.CivilianEscape(destruction.Position);
                    break;
            }
        }

        internal static void RequireDamage(float amount)
        {
            if (!(amount >= 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Damage must not be negative.");
            }
        }
    }
}
