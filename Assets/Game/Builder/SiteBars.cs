using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Builder
{
    /// <summary>
    /// Progress bars over construction sites: a dark track above the site's first box and a bright fill that grows
    /// with the work done. Rebuilt with the builder's drawing; the fills are resized every frame.
    /// </summary>
    public sealed class SiteBars
    {
        private const float Height = 6f;
        private const float Gap = 12f;
        private const float FillLift = 0.5f; // keeps the fill from z-fighting with the track
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color TrackColor = new Color(0.12f, 0.12f, 0.14f);
        private static readonly Color FillColor = new Color(1f, 0.85f, 0.3f);
        private static readonly Color GhostBase = new Color(0.16f, 0.18f, 0.22f);

        private readonly Transform _parent;
        private readonly Material _material;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly List<(int Node, Transform Fill, Vector3 Start, Vector3 Axis, float Length)> _bars =
            new List<(int, Transform, Vector3, Vector3, float)>();
        private readonly List<GameObject> _objects = new List<GameObject>();

        public SiteBars(Transform parent, Material material)
        {
            _parent = parent;
            _material = material;
        }

        public int Count => _bars.Count;

        /// <summary>The faint colour of a part that is still a construction site.</summary>
        public static Color Ghost(Color color) => Color.Lerp(color, GhostBase, 0.7f);

        public void Add(int node, OrientedBox[] boxes)
        {
            if (boxes.Length == 0)
            {
                return;
            }

            var box = boxes[0];
            var rotation = PartConverter.ToUnity(box.Rotation);
            var half = PartConverter.ToUnity(box.HalfExtents);
            var axis = rotation * Vector3.forward; // parts grow along +Z
            var above = PartConverter.ToUnity(box.Center) + Vector3.up * (TopHeight(rotation, half) + Gap);
            var length = 2f * half.z;

            var track = Spawn("Site track " + node, TrackColor);
            track.transform.SetPositionAndRotation(above, Quaternion.LookRotation(axis));
            track.transform.localScale = new Vector3(Height, Height * 0.5f, length);

            var fill = Spawn("Site fill " + node, FillColor);
            fill.transform.rotation = Quaternion.LookRotation(axis);
            _bars.Add((node, fill.transform, above - axis * (length * 0.5f), axis, length));
        }

        /// <summary>Sizes each fill to its site's progress.</summary>
        public void Update(ShipTree tree)
        {
            foreach (var (node, fill, start, axis, length) in _bars)
            {
                var progress = tree.Contains(node) ? tree.Progress(node) : 1f;
                var filled = Mathf.Max(0.01f, length * progress);
                fill.position = start + axis * (filled * 0.5f) + Vector3.up * FillLift;
                fill.localScale = new Vector3(Height * 1.2f, Height * 0.6f, filled);
            }
        }

        public void Clear()
        {
            foreach (var go in _objects)
            {
                Object.Destroy(go);
            }

            _objects.Clear();
            _bars.Clear();
        }

        /// <summary>Half the box's height in world Y, whatever its rotation.</summary>
        private static float TopHeight(Quaternion rotation, Vector3 half)
        {
            return Mathf.Abs((rotation * Vector3.right).y) * half.x
                + Mathf.Abs((rotation * Vector3.up).y) * half.y
                + Mathf.Abs((rotation * Vector3.forward).y) * half.z;
        }

        private GameObject Spawn(string name, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>()); // bars are not clickable parts
            go.transform.SetParent(_parent, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            _block.SetColor(BaseColor, color);
            renderer.SetPropertyBlock(_block);
            _objects.Add(go);
            return go;
        }
    }
}
