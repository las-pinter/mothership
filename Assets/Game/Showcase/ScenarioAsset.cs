using System;
using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Showcase
{
    /// <summary>What a scenario step does. Each step runs once, when the sim time reaches its <see cref="ScenarioStep.time"/>.</summary>
    public enum StepKind
    {
        /// <summary>Attach <see cref="ScenarioStep.part"/> to the hull slot named <see cref="ScenarioStep.slot"/>,
        /// built at once or as a construction site (<see cref="ScenarioStep.asSite"/>).</summary>
        PlacePart,

        /// <summary>Add <see cref="ScenarioStep.count"/> civilians.</summary>
        AddCivilians,

        /// <summary>Add <see cref="ScenarioStep.count"/> docked ships of <see cref="ScenarioStep.shipClass"/>; they launch on their own.</summary>
        AddShips,

        /// <summary>Queue <see cref="ScenarioStep.count"/> builds of <see cref="ScenarioStep.shipClass"/> at the first factory that builds it.</summary>
        QueueBuild,

        /// <summary>Select every ship of <see cref="ScenarioStep.shipClass"/> (all player ships when empty).</summary>
        Select,

        /// <summary>Give the selection <see cref="ScenarioStep.order"/>.</summary>
        Order,

        /// <summary>Point the camera: <see cref="ScenarioStep.point"/> is the target, then distance, yaw and pitch.</summary>
        Camera,

        /// <summary>Set the game speed to <see cref="ScenarioStep.speed"/> (0.05 to 32).</summary>
        Speed,

        /// <summary>Pause the game (the game also pauses after the last step).</summary>
        Pause,

        /// <summary>Spawn a group of <see cref="ScenarioStep.count"/> enemy ships of <see cref="ScenarioStep.shipClass"/>
        /// around <see cref="ScenarioStep.point"/>, as the Enemies panel does.</summary>
        AddEnemies,

        /// <summary>Give the selection <see cref="ScenarioStep.stance"/>.</summary>
        Stance,
    }

    /// <summary>The orders a scenario can give to the selection.</summary>
    public enum ScenarioOrder
    {
        /// <summary>Fly to <see cref="ScenarioStep.point"/> (on the plane).</summary>
        Move,

        /// <summary>Patrol through <see cref="ScenarioStep.waypoints"/>.</summary>
        Patrol,

        /// <summary>Mine the asteroid with index <see cref="ScenarioStep.asteroid"/>.</summary>
        Mine,

        /// <summary>Land in the mothership.</summary>
        Dock,

        /// <summary>Launch the docked ships.</summary>
        Launch,

        /// <summary>Circle the mothership.</summary>
        Guard,

        /// <summary>Attack the enemy ship nearest <see cref="ScenarioStep.point"/>.</summary>
        Attack,

        /// <summary>Collect the dry pod nearest <see cref="ScenarioStep.point"/> (tankers only).</summary>
        Collect,
    }

    /// <summary>One timed step. Only the fields its <see cref="kind"/> names are used.</summary>
    [Serializable]
    public sealed class ScenarioStep
    {
        [Tooltip("Sim seconds from the scenario start.")]
        [Min(0f)] public float time;
        public StepKind kind;
        public PartAsset part;
        [Tooltip("Hull slot name, e.g. 'Side Fore Starboard'.")]
        public string slot = "";
        public bool asSite;
        public ShipClassAsset shipClass;
        [Min(0)] public int count = 1;
        public ScenarioOrder order;
        public Vector3 point;
        public Vector3[] waypoints = new Vector3[0];
        [Min(0)] public int asteroid;
        [Min(1f)] public float distance = 1000f;
        public float yaw;
        [Range(-85f, 85f)] public float pitch = 30f;
        [Min(0.05f)] public float speed = 1f;
        public Stance stance;
    }

    /// <summary>A ship count the scenario must reach by its end (checked by the scenario test).</summary>
    [Serializable]
    public sealed class ExpectedShips
    {
        public ShipClassAsset shipClass;
        [Min(0)] public int count;

        [Tooltip("How many of them must be outside (launched or never docked).")]
        [Min(0)] public int outside;
    }

    /// <summary>
    /// A showcase scenario: a short list of timed steps that sets up and plays one feature in the Showcase scene,
    /// so it can be watched (slowed down) without clicks, plus the end state the scenario test checks.
    /// </summary>
    [CreateAssetMenu(menuName = "Mothership/Showcase Scenario")]
    public sealed class ScenarioAsset : ScriptableObject
    {
        public string displayName = "Scenario";
        [TextArea] public string description = "";
        public List<ScenarioStep> steps = new List<ScenarioStep>();

        [Tooltip("Ship counts by class at the end; classes not listed are not checked.")]
        public List<ExpectedShips> expectedShips = new List<ExpectedShips>();

        [Tooltip("Construction sites left at the end; -1 skips the check.")]
        public int expectedSites = -1;

        [Tooltip("Enemy ships alive at the end; -1 skips the check.")]
        public int expectedEnemies = -1;

        [Tooltip("Wrecks left at the end; -1 skips the check.")]
        public int expectedWrecks = -1;

        [Tooltip("Captured crew at the end; -1 skips the check.")]
        public int expectedCapturedCrew = -1;

        [Tooltip("Civilian door stops by the end: at least this many; -1 skips the check.")]
        public int minDoorStops = -1;

        [Tooltip("Times the civilian lane net changed after the first second (steps at 0 s do not count): at least this many; -1 skips the check.")]
        public int minNetChanges = -1;

        /// <summary>The time of the last step: the scenario is over once the sim passes it.</summary>
        public float Duration
        {
            get
            {
                var end = 0f;
                foreach (var step in steps)
                {
                    end = Mathf.Max(end, step.time);
                }

                return end;
            }
        }

        /// <summary>Problems that would stop a step from running, as readable messages; empty when the scenario is fine.</summary>
        public IReadOnlyList<string> Validate(IReadOnlyList<string> hullSlots)
        {
            var problems = new List<string>();
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                var where = $"{name} step {i} ({step.kind})";
                if (i > 0 && step.time < steps[i - 1].time)
                {
                    problems.Add($"{where}: runs at {step.time} s, before the step above it; keep steps in time order");
                }

                switch (step.kind)
                {
                    case StepKind.PlacePart:
                        if (step.part == null)
                        {
                            problems.Add($"{where}: no part");
                        }

                        if (!Contains(hullSlots, step.slot))
                        {
                            problems.Add($"{where}: the hull has no slot '{step.slot}'");
                        }

                        break;
                    case StepKind.AddShips:
                    case StepKind.QueueBuild:
                    case StepKind.AddEnemies:
                        if (step.shipClass == null)
                        {
                            problems.Add($"{where}: no ship class");
                        }

                        break;
                    case StepKind.Order:
                        if (step.order == ScenarioOrder.Patrol && step.waypoints.Length == 0)
                        {
                            problems.Add($"{where}: a patrol needs waypoints");
                        }

                        break;
                }
            }

            foreach (var expected in expectedShips)
            {
                if (expected.shipClass == null)
                {
                    problems.Add($"{name}: an expected ship count has no class");
                }
                else if (expected.outside > expected.count)
                {
                    problems.Add($"{name}: more {expected.shipClass.displayName} ships outside than expected in all");
                }
            }

            return problems;
        }

        private static bool Contains(IReadOnlyList<string> names, string name)
        {
            foreach (var candidate in names)
            {
                if (candidate == name)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The hull slot names of a ship tree, for <see cref="Validate"/>.</summary>
        public static IReadOnlyList<string> HullSlotNames(ShipTree tree)
        {
            var names = new List<string>();
            foreach (var slot in tree.Hull.Slots)
            {
                names.Add(slot.Name);
            }

            return names;
        }

        /// <summary>The hull slot index for a slot name, or -1.</summary>
        public static int HullSlot(ShipTree tree, string slot)
        {
            for (var i = 0; i < tree.Hull.Slots.Count; i++)
            {
                if (tree.Hull.Slots[i].Name == slot)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
