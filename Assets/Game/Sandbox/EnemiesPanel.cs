using System.Collections.Generic;
using System.Linq;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The Enemies panel (placeholder IMGUI): pick an enemy class (the fighter and frigate classes, the same data as
    /// the player's) and a group size (1, 5 or 10), press Place, and the next left click on the plane spawns the group
    /// there; it goes for the nearest target at once. Esc or Place again cancels. Clear enemies removes every enemy
    /// ship and enemy escape pod; Clear wrecks removes every wreck.
    /// </summary>
    public sealed class EnemiesPanel
    {
        /// <summary>The group sizes on offer.</summary>
        public static readonly int[] Counts = { 1, 5, 10 };

        /// <summary>The panel's height in pixels.</summary>
        public const float Height = 150f;

        /// <summary>The roles the panel offers as enemies (study Q1).</summary>
        private static readonly ShipRole[] Roles = { ShipRole.Fighter, ShipRole.Frigate };

        private readonly SandboxGame _game;
        private ShipClassAsset[] _classes;

        public EnemiesPanel(SandboxGame game)
        {
            _game = game;
        }

        /// <summary>The classes on offer, in the order of the class buttons (worked out once).</summary>
        public IReadOnlyList<ShipClassAsset> Classes => _classes ??= _game.ShipClasses.Where(c => Roles.Contains(c.role)).ToArray();

        /// <summary>The chosen class (an index into <see cref="Classes"/>).</summary>
        public int ClassIndex { get; set; }

        /// <summary>The chosen group size.</summary>
        public int Count { get; set; } = 1;

        /// <summary>The next left click on the plane places the group.</summary>
        public bool Placing { get; set; }

        private Enemies Enemies => _game.World.Enemies;

        /// <summary>Spawns the chosen group around the point and ends placing. Returns the ships spawned (fewer, or
        /// none, at the cap).</summary>
        public int Place(System.Numerics.Vector3 point)
        {
            Placing = false;
            var classes = Classes;
            if (classes.Count == 0)
            {
                return 0;
            }

            var shipClass = classes[Mathf.Clamp(ClassIndex, 0, classes.Count - 1)];
            return Enemies.Spawn(shipClass.ToSim(), Count, point).Length;
        }

        /// <summary>Removes every enemy ship and enemy escape pod.</summary>
        public void ClearEnemies()
        {
            Enemies.Clear();
            _game.World.Pods.ClearSide(PodSide.Enemy);
        }

        public void ClearWrecks() => _game.World.Wrecks.Clear();

        public void Draw(Rect area)
        {
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label($"Enemies {Enemies.Alive}/{Enemies.Capacity}   wrecks {_game.World.Wrecks.Alive}");
            GUILayout.BeginHorizontal();
            var classes = Classes;
            for (var i = 0; i < classes.Count; i++)
            {
                if (GUILayout.Toggle(ClassIndex == i, classes[i].displayName, GUI.skin.button, GUILayout.Width(80)))
                {
                    ClassIndex = i;
                }
            }

            foreach (var count in Counts)
            {
                if (GUILayout.Toggle(Count == count, count.ToString(), GUI.skin.button, GUILayout.Width(36)))
                {
                    Count = count;
                }
            }

            GUILayout.EndHorizontal();
            GUI.enabled = Enemies.Alive < Enemies.Capacity && classes.Count > 0;
            if (GUILayout.Button(Placing ? "Click the plane to place (Esc cancels)" : "Place"))
            {
                Placing = !Placing;
            }

            GUI.enabled = true;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear enemies"))
            {
                ClearEnemies();
            }

            if (GUILayout.Button("Clear wrecks"))
            {
                ClearWrecks();
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
