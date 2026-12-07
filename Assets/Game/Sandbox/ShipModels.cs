using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The fixed models of ship classes that have one (the frigate): every box of the model's part tree as a local
    /// matrix with its colour, ready to draw at a ship's position and heading.
    /// </summary>
    public sealed class ShipModels
    {
        private readonly Dictionary<string, List<(Matrix4x4 Local, Color Color)>> _byClass =
            new Dictionary<string, List<(Matrix4x4, Color)>>();

        public ShipModels(IEnumerable<ShipClassAsset> classes)
        {
            foreach (var shipClass in classes)
            {
                var tree = shipClass.BuildModel();
                if (tree == null)
                {
                    continue;
                }

                if (tree.NodeIds.Count != shipClass.modelParts.Length + 1)
                {
                    throw new System.InvalidOperationException($"{shipClass.name}: model nodes do not match its parts list.");
                }

                var boxes = new List<(Matrix4x4, Color)>();
                foreach (var node in tree.NodeIds)
                {
                    // Model parts are attached in list order, so node n holds modelParts[n - 1].
                    var hull = shipClass.modelHull.color;
                    var color = node == ShipTree.HullNode ? hull : shipClass.modelParts[node - 1].part.ColorOn(hull);
                    foreach (var box in tree.WorldBoxes(node))
                    {
                        boxes.Add((Matrix4x4.TRS(PartConverter.ToUnity(box.Center), PartConverter.ToUnity(box.Rotation),
                            PartConverter.ToUnity(box.HalfExtents * 2f)), color));
                    }
                }

                _byClass[shipClass.id] = boxes;
            }
        }

        /// <summary>The model boxes of a class, or false when it is drawn as a plain marker.</summary>
        public bool TryGet(string classId, out List<(Matrix4x4 Local, Color Color)> boxes) => _byClass.TryGetValue(classId, out boxes);

        public int BoxCount(string classId) => _byClass.TryGetValue(classId, out var boxes) ? boxes.Count : 0;
    }
}
