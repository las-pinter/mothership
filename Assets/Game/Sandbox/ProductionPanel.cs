using System.Collections.Generic;
using System.Linq;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The Production panel (placeholder IMGUI): every built factory with its status, the progress of its current
    /// build, an add button per class it builds (Shift+click adds five) and its queue with a cancel button per entry.
    /// The panel grows with the factories up to the room it is given and scrolls beyond that.
    /// </summary>
    public sealed class ProductionPanel
    {
        public const int ShiftCount = 5;
        private const int EntriesPerRow = 3;
        private const float HeaderHeight = 26f;
        private const float FactoryHeight = 76f;

        private readonly SandboxGame _game;
        private Vector2 _scroll;

        public ProductionPanel(SandboxGame game)
        {
            _game = game;
        }

        private Production Production => _game.World.Production;

        /// <summary>Panel height for the current factories, at most <paramref name="room"/>; the rest scrolls.</summary>
        public float Height(float room) => Mathf.Min(room, HeaderHeight + Mathf.Max(1, Production.Factories.Count) * FactoryHeight);

        /// <summary>Ships one click on an add button queues: five with Shift held.</summary>
        public static int CountFor(bool shift) => shift ? ShiftCount : 1;

        /// <summary>The ship classes a factory builds, in the order the Add buttons list them.</summary>
        public IReadOnlyList<ShipClassAsset> ClassesOf(int factory)
        {
            var def = Production.DefOf(factory);
            return _game.ShipClasses.Where(c => def.CanBuild(c.role)).ToArray();
        }

        /// <summary>Queues ships of a class at a factory. False when the factory cannot build it.</summary>
        public bool Enqueue(int factory, ShipClassAsset shipClass, int count = 1) =>
            Production.Enqueue(factory, shipClass.ToSim(), count);

        public void Cancel(int factory, int index) => Production.Cancel(factory, index);

        /// <summary>One line on what a factory is doing.</summary>
        public string StatusText(int factory)
        {
            var queue = Production.QueueOf(factory);
            switch (Production.StatusOf(factory))
            {
                case ProductionStatus.Building:
                    return $"Building {queue[0].Name} {Production.ProgressOf(factory) * 100f:F0}%";
                case ProductionStatus.NoCrew:
                    return $"No crew: needs {queue[0].Crew}, {_game.Hub.Population} free";
                case ProductionStatus.Blocked:
                    return $"{queue[0].Name} done: no bay or fleet full";
                default:
                    return queue.Count > 0 ? "Starting" : "Idle";
            }
        }

        private GUIStyle _noWrap;

        /// <summary>A one-line label style; made on first use, inside OnGUI where the skin exists.</summary>
        private GUIStyle NoWrap => _noWrap ??= new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip };

        public void Draw(Rect area)
        {
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Production");
            _scroll = GUILayout.BeginScrollView(_scroll);
            var factories = Production.Factories;
            if (factories.Count == 0)
            {
                GUILayout.Label("No factory yet: build one in build mode (B).");
            }

            foreach (var factory in factories)
            {
                DrawFactory(factory);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawFactory(int factory)
        {
            GUILayout.Label($"{_game.World.Tree.PartOf(factory).Name}: {StatusText(factory)}", NoWrap);
            GUILayout.BeginHorizontal();
            foreach (var shipClass in ClassesOf(factory))
            {
                if (GUILayout.Button("+ " + shipClass.displayName, GUILayout.Width(90)))
                {
                    Enqueue(factory, shipClass, CountFor(Event.current.shift));
                }
            }

            GUILayout.EndHorizontal();
            // Every entry has its cancel button, three to a row; a long queue scrolls with the panel.
            var queue = Production.QueueOf(factory);
            var cancel = -1;
            for (var i = 0; i < queue.Count; i++)
            {
                if (i % EntriesPerRow == 0)
                {
                    GUILayout.BeginHorizontal();
                }

                if (GUILayout.Button($"{queue[i].Name} x", GUILayout.Width(80)))
                {
                    cancel = i;
                }

                if (i % EntriesPerRow == EntriesPerRow - 1 || i == queue.Count - 1)
                {
                    GUILayout.EndHorizontal();
                }
            }

            if (cancel >= 0)
            {
                Cancel(factory, cancel); // after the loop, so the rows stay balanced
            }
        }
    }
}
