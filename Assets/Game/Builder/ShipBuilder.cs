using System.Collections.Generic;
using System.Linq;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mothership.Game.Builder
{
    /// <summary>
    /// The ship builder: holds a <see cref="ShipTree"/>, draws it as placeholder boxes with markers on free slots,
    /// and handles clicks. Click a slot marker to list the parts that fit; click a part and press Delete to remove
    /// it with everything attached to it. With <see cref="PlaceAsSites"/> (the sandbox) a new part is a construction
    /// site, drawn faint with a progress bar, until the drones finish it.
    /// </summary>
    public sealed class ShipBuilder : MonoBehaviour
    {
        private const int NoPart = -1;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private PartCatalog catalog;
        [SerializeField] private Material partMaterial;
        [SerializeField] private Material markerMaterial;

        private readonly Dictionary<PartAsset, PartDef> _defs = new Dictionary<PartAsset, PartDef>();
        private readonly Dictionary<PartDef, PartAsset> _assets = new Dictionary<PartDef, PartAsset>();
        private readonly List<GameObject> _drawn = new List<GameObject>();
        private MaterialPropertyBlock _block;
        private ShipTree _tree;
        private (int Node, int Slot)? _selectedSlot;
        private int _selectedPart = NoPart;
        private IReadOnlyList<Candidate> _candidates = new Candidate[0];
        private bool _dirty;
        private string _message = "";
        private Rect _panel;
        private bool _buildMode = true;
        private int _drawnVersion = -1;
        private SiteBars _siteBars;

        public ShipTree Tree => _tree;
        public IReadOnlyList<PartAsset> Parts => catalog.Parts;
        /// <summary>The tree's boxes drawn (a box cut by a bay tunnel still counts once).</summary>
        public int DrawnBoxCount { get; private set; }
        public int SlotMarkerCount { get; private set; }

        /// <summary>When on, new parts are placed as construction sites; when off (the Builder scene) they are built at once.</summary>
        public bool PlaceAsSites { get; set; }

        /// <summary>Construction sites drawn with a progress bar.</summary>
        public int SiteBarCount => _siteBars.Count;

        /// <summary>When off, slot markers are hidden and clicks and keys are ignored (the sandbox's view mode).</summary>
        public bool BuildMode
        {
            get => _buildMode;
            set
            {
                if (_buildMode == value)
                {
                    return;
                }

                _buildMode = value;
                ClearSelection();
                if (_tree != null)
                {
                    Refresh();
                }
            }
        }

        /// <summary>Screen areas (GUI coordinates) owned by other UI; clicks there are not builder clicks.</summary>
        public IReadOnlyList<Rect> BlockedRects { get; set; } = System.Array.Empty<Rect>();

        /// <summary>Whether a GUI point is on another UI's area.</summary>
        public bool IsBlocked(Vector2 guiPoint)
        {
            foreach (var rect in BlockedRects)
            {
                if (rect.Contains(guiPoint))
                {
                    return true;
                }
            }

            return false;
        }

        public readonly struct Candidate
        {
            public Candidate(PartAsset part, AttachResult result)
            {
                Part = part;
                Result = result;
            }

            public PartAsset Part { get; }
            public AttachResult Result { get; }
        }

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _siteBars = new SiteBars(transform, partMaterial);
            foreach (var part in catalog.Parts)
            {
                var def = PartConverter.ToSim(part);
                _defs[part] = def;
                _assets[def] = part;
            }

            _tree = new ShipTree(PartConverter.ToSim(catalog.Hull));
            Redraw();
        }

        /// <summary>The catalog parts whose kind and size fit the slot, each with its attach result
        /// (Ok or Overlap).</summary>
        public IReadOnlyList<Candidate> Candidates(int node, int slot)
        {
            var slotDef = _tree.SlotsOf(node)[slot];
            return catalog.Parts
                .Where(p => SlotRules.Fits(_defs[p], slotDef))
                .Select(p => new Candidate(p, _tree.CanAttach(node, slot, _defs[p], PlaceAsSites)))
                .ToArray();
        }

        /// <summary>Attaches a part; <paramref name="asSite"/> overrides <see cref="PlaceAsSites"/> (tests set up built parts).</summary>
        public AttachResult Attach(int node, int slot, PartAsset part, out int newNode, bool? asSite = null)
        {
            var result = _tree.Attach(node, slot, _defs[part], out newNode, asSite ?? PlaceAsSites);
            if (result == AttachResult.Ok)
            {
                _dirty = true;
                Refresh();
            }

            return result;
        }

        public int Detach(int node)
        {
            var removed = _tree.Detach(node);
            if (removed > 0)
            {
                _dirty = true;
                Refresh();
            }

            return removed;
        }

        private void Update()
        {
            if (_buildMode)
            {
                HandleKeys();
                HandleClick();
            }

            if (_tree.Version != _drawnVersion)
            {
                _dirty = true; // a site was finished (or the tree changed elsewhere)
            }

            Refresh();
            _siteBars.Update(_tree);
        }

        private void HandleKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.deleteKey.wasPressedThisFrame && IsPartSelected())
            {
                var name = _tree.PartOf(_selectedPart).Name;
                var node = _selectedPart;
                ClearSelection();
                var removed = Detach(node);
                _message = $"Removed {name} ({removed} part{(removed == 1 ? "" : "s")}).";
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                ClearSelection();
            }
        }

        private void HandleClick()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            var position = mouse.position.ReadValue();
            var guiPoint = new Vector2(position.x, Screen.height - position.y);
            if (_panel.Contains(guiPoint) || IsBlocked(guiPoint))
            {
                return; // the click belongs to a panel
            }

            ClearSelection();
            var view = UnityEngine.Camera.main;
            if (view == null || !Physics.Raycast(view.ScreenPointToRay(position), out var hit))
            {
                return;
            }

            if (hit.collider.TryGetComponent<SlotMarker>(out var marker))
            {
                _selectedSlot = (marker.Node, marker.Slot);
            }
            else if (hit.collider.TryGetComponent<PartMarker>(out var part) && part.Node != ShipTree.HullNode)
            {
                _selectedPart = part.Node;
            }
        }

        private bool IsPartSelected() =>
            _selectedPart != NoPart && _selectedPart != ShipTree.HullNode && _tree.Contains(_selectedPart);

        private bool IsFreeSlotSelected() =>
            _selectedSlot.HasValue && _tree.Contains(_selectedSlot.Value.Node)
            && _tree.OccupantOf(_selectedSlot.Value.Node, _selectedSlot.Value.Slot) < 0;

        private void ClearSelection()
        {
            _selectedSlot = null;
            _selectedPart = NoPart;
            _dirty = true;
        }

        /// <summary>Redraws and recomputes the parts list once after any change to the tree or the selection.</summary>
        private void Refresh()
        {
            if (!_dirty)
            {
                return;
            }

            _dirty = false;
            _candidates = IsFreeSlotSelected()
                ? Candidates(_selectedSlot.Value.Node, _selectedSlot.Value.Slot)
                : new Candidate[0];
            Redraw();
        }

        private void OnGUI()
        {
            _panel = Rect.zero;
            if (!_buildMode)
            {
                return;
            }

            GUI.Label(new Rect(10, Screen.height - 50, 900, 40),
                "Left-click a slot marker to add a part, left-click a part then Delete to remove it, Esc to deselect. " +
                "Right-drag orbits, wheel zooms.\n" + _message);

            if (IsFreeSlotSelected())
            {
                var (node, slot) = _selectedSlot.Value;
                var candidates = _candidates;
                var slotDef = _tree.SlotsOf(node)[slot];
                _panel = new Rect(10, 10, 260, 50 + 24 * Mathf.Max(1, candidates.Count));
                GUILayout.BeginArea(_panel, GUI.skin.box);
                GUILayout.Label($"{OwnerName(node)} / {slotDef.Name} ({slotDef.Kind} {slotDef.Size})");
                if (candidates.Count == 0)
                {
                    GUILayout.Label("Nothing fits here.");
                }

                foreach (var candidate in candidates)
                {
                    GUI.enabled = candidate.Result == AttachResult.Ok;
                    var label = candidate.Result == AttachResult.Ok
                        ? candidate.Part.displayName
                        : $"{candidate.Part.displayName} (blocked: overlap)";
                    if (GUILayout.Button(label))
                    {
                        ClearSelection();
                        Attach(node, slot, candidate.Part, out _);
                        _message = PlaceAsSites
                            ? $"Placed {candidate.Part.displayName}; drones will build it."
                            : $"Added {candidate.Part.displayName}.";
                    }
                }

                GUI.enabled = true;
                GUILayout.EndArea();
            }
            else if (IsPartSelected())
            {
                var count = CountSubtree(_selectedPart);
                _panel = new Rect(10, 10, 320, 30);
                GUI.Box(_panel, count == 1
                    ? $"{_tree.PartOf(_selectedPart).Name}: Delete removes it."
                    : $"{_tree.PartOf(_selectedPart).Name}: Delete removes it and {count - 1} attached part(s).");
            }
        }

        private string OwnerName(int node) => node == ShipTree.HullNode ? _tree.Hull.Name : _tree.PartOf(node).Name;

        private int CountSubtree(int node)
        {
            var count = 1;
            for (var slot = 0; slot < _tree.SlotsOf(node).Count; slot++)
            {
                var child = _tree.OccupantOf(node, slot);
                if (child >= 0)
                {
                    count += CountSubtree(child);
                }
            }

            return count;
        }

        /// <summary>Rebuilds every drawn object. The tree holds at most a few hundred boxes, so this is cheap.</summary>
        private void Redraw()
        {
            foreach (var go in _drawn)
            {
                Destroy(go);
            }

            _drawn.Clear();
            _siteBars.Clear();
            _drawnVersion = _tree.Version;
            DrawnBoxCount = 0;
            SlotMarkerCount = 0;
            var tunnels = BayTunnels.Of(_tree);

            foreach (var node in _tree.NodeIds)
            {
                var asset = node == ShipTree.HullNode ? null : _assets[_tree.PartOf(node)];
                var color = asset != null ? asset.ColorOn(catalog.Hull.color) : catalog.Hull.color;
                if (!_tree.IsBuilt(node))
                {
                    color = SiteBars.Ghost(color);
                    _siteBars.Add(node, _tree.WorldBoxes(node));
                }

                if (node == _selectedPart)
                {
                    color = Color.Lerp(color, Color.white, 0.6f);
                }

                foreach (var box in _tree.WorldBoxes(node))
                {
                    var center = PartConverter.ToUnity(box.Center);
                    var rotation = PartConverter.ToUnity(box.Rotation);
                    var local = new Bounds(Vector3.zero, PartConverter.ToUnity(box.HalfExtents * 2f));
                    foreach (var piece in BoxCarver.Carve(local, BayTunnels.In(node, center, rotation, tunnels)))
                    {
                        var cube = Spawn(PrimitiveType.Cube, "Box " + node, partMaterial, color);
                        cube.transform.SetPositionAndRotation(center + rotation * piece.center, rotation);
                        cube.transform.localScale = piece.size;
                        cube.AddComponent<PartMarker>().Node = node;
                    }

                    DrawnBoxCount++;
                }
            }

            foreach (var tunnel in tunnels)
            {
                // Dark liners on the walls and a dark plate at the end, so the opening reads as a hole into the ship;
                // only the hull face around the door stays lit.
                var (w, h, d) = (tunnel.Size.x, tunnel.Size.y, tunnel.Depth);
                TunnelPanel(tunnel, "Tunnel end", TunnelEndColor, new Vector3(0f, 0f, 0.5f - d), new Vector3(w, h, 1f));
                TunnelPanel(tunnel, "Tunnel wall", TunnelWallColor, new Vector3(0f, LinerInset - 0.5f * h, -0.5f * d), new Vector3(w, LinerInset * 2f, d));
                TunnelPanel(tunnel, "Tunnel wall", TunnelWallColor, new Vector3(0f, 0.5f * h - LinerInset, -0.5f * d), new Vector3(w, LinerInset * 2f, d));
                TunnelPanel(tunnel, "Tunnel wall", TunnelWallColor, new Vector3(LinerInset - 0.5f * w, 0f, -0.5f * d), new Vector3(LinerInset * 2f, h, d));
                TunnelPanel(tunnel, "Tunnel wall", TunnelWallColor, new Vector3(0.5f * w - LinerInset, 0f, -0.5f * d), new Vector3(LinerInset * 2f, h, d));
            }

            foreach (var (node, slot) in _buildMode ? _tree.FreeSlots() : System.Array.Empty<(int Node, int Slot)>())
            {
                var slotDef = _tree.SlotsOf(node)[slot];
                var selected = _selectedSlot.HasValue && _selectedSlot.Value.Node == node && _selectedSlot.Value.Slot == slot;
                var color = selected ? Color.white : KindColor(slotDef.Kind);
                var marker = Spawn(PrimitiveType.Sphere, $"Slot {node}/{slot}", markerMaterial, color);
                var pose = _tree.SlotWorldPose(node, slot);
                marker.transform.position = PartConverter.ToUnity(pose.Position);
                marker.transform.localScale = Vector3.one * (12f + 8f * (int)slotDef.Size);
                var m = marker.AddComponent<SlotMarker>();
                m.Node = node;
                m.Slot = slot;
                SlotMarkerCount++;
            }
        }

        private static readonly Color TunnelEndColor = new Color(0.03f, 0.03f, 0.05f);
        private static readonly Color TunnelWallColor = new Color(0.06f, 0.06f, 0.08f);

        /// <summary>How far a tunnel liner reaches in from the carved wall: liners are twice this thick.</summary>
        private const float LinerInset = 0.05f;

        /// <summary>A dark panel in a tunnel's frame (+Z out of the door), without a collider.</summary>
        private void TunnelPanel(BayTunnel tunnel, string name, Color color, Vector3 center, Vector3 size)
        {
            var panel = Spawn(PrimitiveType.Cube, name, partMaterial, color);
            Destroy(panel.GetComponent<Collider>());
            panel.transform.SetPositionAndRotation(tunnel.Door + tunnel.Rotation * center, tunnel.Rotation);
            panel.transform.localScale = size;
        }

        private GameObject Spawn(PrimitiveType type, string name, Material material, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(transform, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            _block.SetColor(BaseColor, color);
            renderer.SetPropertyBlock(_block);
            _drawn.Add(go);
            return go;
        }

        private static Color KindColor(SlotKind kind)
        {
            switch (kind)
            {
                case SlotKind.Hardpoint: return new Color(1f, 0.3f, 0.25f);
                case SlotKind.Utility: return new Color(0.3f, 1f, 0.45f);
                case SlotKind.Hybrid: return new Color(1f, 0.75f, 0.2f);
                default: return new Color(0.3f, 0.65f, 1f);
            }
        }
    }
}
