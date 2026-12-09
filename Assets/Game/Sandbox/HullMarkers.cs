using System;
using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;
using SimVector3 = System.Numerics.Vector3;

namespace Mothership.Game.Sandbox
{
    public enum MarkerKind
    {
        CivilianBay,
        MilitaryBay,
        DockBerth,
        DropOff,
        Refuel,
        Maintenance,
        Platform,
        FactoryExit,
        DroneHatch,

        /// <summary>A civilian door (M6b): a thin frame with small rim lights; it has no door leaves.</summary>
        CivilianDoor,
    }

    /// <summary>One place where ships dock, land, launch or leave the hull, and its state this frame.</summary>
    public struct HullMarker
    {
        public MarkerKind Kind;

        /// <summary>Bay id for a bay; part node for a facility or factory exit; -1 for the drone hatch.</summary>
        public int Id;

        /// <summary>Berth index for a facility; 0 otherwise.</summary>
        public int Index;

        public Vector3 Position;
        public Quaternion Rotation;

        /// <summary>Bays and Dock Arms: the sim's door state. False for kinds without a door.</summary>
        public bool DoorOpen;

        /// <summary>Bays: a slot is free. Berths and platforms: a ship is berthed here.</summary>
        public bool Lit;

        /// <summary>Bays: a ship is launching or landing. Exits and the hatch: a ship or drone just passed.</summary>
        public bool Active;

        /// <summary>Factory exits: the frame's width and height on the factory's face, or the outline's size on a pad.</summary>
        public Vector2 Size;

        /// <summary>Factory exits: the exit lies on a platform pad, so it is drawn as an outline lying on it.</summary>
        public bool OnPad;
    }

    /// <summary>
    /// Simple shapes for every bay, berth, platform, factory exit and the drone hatch, read from the sim each frame:
    /// door frames with sliding doors and two lights on bays, ring pads on Dock Arm berths, flat pads elsewhere,
    /// frames that flash on release. Shapes, sizes and colours are the constants below.
    /// </summary>
    public sealed class HullMarkers
    {
        private const float DoorSeconds = 0.25f; // a sliding door opens or closes this fast
        private const float FlashSeconds = 0.5f;
        private const float BlinkHz = 4f;
        private const float BayWidth = Builder.BayOpening.CivilianWidth;
        private const float MilitaryBayWidth = Builder.BayOpening.MilitaryWidth;
        private const float DockDoorWidth = 60f;
        private const float RingRadius = 8f;
        private const float PadSize = 16f;
        private const float PlatformSize = 70f;
        private const float ExitWidth = 50f;
        private const float FaceShare = 0.9f; // an exit frame covers this share of the factory's face
        private const float HatchSize = 14f;
        private const float Bar = 2f;
        private const float Light = 3f;

        private static readonly Color CivilianBayColor = new Color(0.55f, 0.65f, 0.8f);
        private static readonly Color CivilianDoorColor = new Color(0.4f, 0.45f, 0.55f);
        private static readonly Color DoorLightColor = new Color(1f, 0.85f, 0.55f);
        private const float DoorLight = 1.5f;
        private static readonly Color MilitaryBayColor = new Color(0.85f, 0.35f, 0.3f);
        private static readonly Color DoorColor = new Color(0.3f, 0.32f, 0.36f);
        private static readonly Color DockColor = new Color(0.3f, 0.85f, 1f);
        private static readonly Color DropOffColor = new Color(1f, 0.6f, 0.2f);
        private static readonly Color RefuelColor = new Color(0.75f, 0.45f, 1f);
        private static readonly Color MaintenanceColor = new Color(0.4f, 1f, 0.5f);
        private static readonly Color PlatformColor = new Color(0.6f, 0.6f, 0.65f);
        private static readonly Color ExitColor = new Color(0.9f, 0.9f, 0.95f);
        private static readonly Color HatchColor = new Color(1f, 0.85f, 0.3f);
        /// <summary>A lit light: a free bay slot, a docked ship, a berthed frigate.</summary>
        public static readonly Color LightOn = new Color(0.3f, 1f, 0.3f);
        private static readonly Color LightBusy = new Color(1f, 0.75f, 0.2f);
        private static readonly Color LightOff = new Color(0.12f, 0.12f, 0.14f);
        private static readonly Color FlashColor = Color.white;

        private readonly List<HullMarker> _markers = new List<HullMarker>();
        private readonly Dictionary<(MarkerKind, int), float> _doors = new Dictionary<(MarkerKind, int), float>();
        private readonly HashSet<(MarkerKind, int)> _seen = new HashSet<(MarkerKind, int)>();
        private readonly List<(MarkerKind, int)> _gone = new List<(MarkerKind, int)>();
        private readonly HashSet<int> _platforms = new HashSet<int>();

        public IReadOnlyList<HullMarker> Markers => _markers;

        /// <summary>How far a door is open, 0 to 1, as drawn; 0 for an unknown door.</summary>
        public float DoorOpening(MarkerKind kind, int id) => _doors.TryGetValue((kind, id), out var open) ? open : 0f;

        /// <summary>Reads every marker from the sim and moves the doors <paramref name="seconds"/> of real time.</summary>
        public void Update(World world, float seconds)
        {
            _markers.Clear();
            _seen.Clear();
            foreach (var bay in world.Bays.Bays)
            {
                var kind = bay.Def.Class == BayClass.Civilian ? MarkerKind.CivilianBay : MarkerKind.MilitaryBay;
                var inUse = world.Bays.SlotsInUse(bay.Id);
                AddDoor(new HullMarker
                {
                    Kind = kind, Id = bay.Id, Position = ToUnity(bay.Launch.Position), Rotation = PartConverter.ToUnity(bay.Launch.Rotation),
                    DoorOpen = world.Bays.IsDoorOpen(bay.Id), Lit = inUse < bay.Def.Slots.Count, Active = inUse > 0,
                }, seconds);
            }

            foreach (var door in world.Doors)
            {
                _markers.Add(new HullMarker
                {
                    Kind = MarkerKind.CivilianDoor, Id = door.Id, Position = ToUnity(door.Pose.Position),
                    Rotation = PartConverter.ToUnity(door.Pose.Rotation), Size = new Vector2(DoorDef.Width, DoorDef.Height),
                });
            }

            _platforms.Clear();
            foreach (var facility in world.Facilities.Facilities)
            {
                AddFacility(world, facility, seconds);
                if (facility.Def.Type == FacilityType.Platform)
                {
                    _platforms.Add(facility.Node);
                }
            }

            foreach (var factory in world.Tree.Factories())
            {
                var exit = new HullMarker
                {
                    Kind = MarkerKind.FactoryExit, Id = factory.Node, Position = ToUnity(factory.Exit.Position),
                    Rotation = PartConverter.ToUnity(factory.Exit.Rotation),
                    Active = world.Production.IsFactory(factory.Node) && world.Production.SecondsSinceRelease(factory.Node) < FlashSeconds,
                    OnPad = _platforms.Contains(factory.Node), Size = new Vector2(ExitWidth, ExitWidth),
                };
                if (!exit.OnPad)
                {
                    OntoFace(ref exit, world.Tree.WorldBoxes(factory.Node));
                }

                _markers.Add(exit);
            }

            if (world.Construction.Count > 0)
            {
                _markers.Add(new HullMarker
                {
                    Kind = MarkerKind.DroneHatch, Id = -1, Position = ToUnity(world.Construction.Hatch) + Vector3.up * Bar, Rotation = Quaternion.identity,
                    Active = world.Construction.SecondsSinceHatch < FlashSeconds,
                });
            }

            ForgetRemovedDoors();
        }

        /// <summary>Hands one cube per shape to <paramref name="add"/>; <paramref name="time"/> drives the blinking.</summary>
        public void Draw(Action<Color, Matrix4x4> add, float time)
        {
            var blinkOn = Mathf.Repeat(time * BlinkHz, 1f) < 0.5f;
            foreach (var m in _markers)
            {
                var root = Matrix4x4.TRS(m.Position, m.Rotation, Vector3.one);
                switch (m.Kind)
                {
                    case MarkerKind.CivilianBay:
                    case MarkerKind.MilitaryBay:
                        var width = m.Kind == MarkerKind.CivilianBay ? BayWidth : MilitaryBayWidth;
                        var color = m.Kind == MarkerKind.CivilianBay ? CivilianBayColor : MilitaryBayColor;
                        Frame(add, root, width, width * 0.5f, color);
                        Doors(add, root, width, width * 0.5f, DoorOpening(m.Kind, m.Id));
                        // Seen from outside (looking along -Z), +X is on the left: green there, the blinking one right.
                        Cube(add, root, new Vector3(width * 0.5f + Light, width * 0.5f, 0f), Vector3.one * Light, m.Lit ? LightOn : LightOff);
                        Cube(add, root, new Vector3(-width * 0.5f - Light, width * 0.5f, 0f), Vector3.one * Light,
                            m.Active && blinkOn ? LightBusy : LightOff);
                        break;
                    case MarkerKind.CivilianDoor:
                        // A thin frame and four small warm lights at the corners; no leaves, the door stays open.
                        Frame(add, root, m.Size.x, m.Size.y, CivilianDoorColor);
                        for (var x = -1; x <= 1; x += 2)
                        {
                            for (var y = -1; y <= 1; y += 2)
                            {
                                Cube(add, root, new Vector3(x * 0.5f * m.Size.x, y * 0.5f * m.Size.y, Bar), Vector3.one * DoorLight, DoorLightColor);
                            }
                        }

                        break;

                    case MarkerKind.DockBerth:
                        Ring(add, root, m.Lit ? LightOn : DockColor);
                        if (m.Index == 0)
                        {
                            Doors(add, root, DockDoorWidth, PadSize, DoorOpening(m.Kind, m.Id));
                        }

                        break;
                    case MarkerKind.DropOff:
                    case MarkerKind.Refuel:
                    case MarkerKind.Maintenance:
                        Cube(add, root, Vector3.zero, new Vector3(PadSize, Bar * 0.5f, PadSize), m.Lit ? LightOn : PadColor(m.Kind));
                        break;
                    case MarkerKind.Platform:
                        Cube(add, root, Vector3.zero, new Vector3(PlatformSize, Bar * 0.5f, PlatformSize), PlatformColor);
                        Corners(add, root, PlatformSize * 0.5f, m.Lit ? LightOn : LightOff);
                        break;
                    case MarkerKind.FactoryExit:
                        Outline(add, root, m.Size, m.OnPad, m.Active ? FlashColor : ExitColor);
                        break;
                    case MarkerKind.DroneHatch:
                        Corners(add, root, HatchSize * 0.5f, m.Active ? FlashColor : HatchColor);
                        Cube(add, root, Vector3.zero, new Vector3(HatchSize, Bar * 0.25f, HatchSize), DoorColor);
                        break;
                }
            }
        }

        private void AddFacility(World world, InstalledFacility facility, float seconds)
        {
            var type = facility.Def.Type;
            var kind = type == FacilityType.Dock ? MarkerKind.DockBerth
                : type == FacilityType.DropOff ? MarkerKind.DropOff
                : type == FacilityType.Refuel ? MarkerKind.Refuel
                : type == FacilityType.Maintenance ? MarkerKind.Maintenance
                : MarkerKind.Platform;
            var berthed = world.Facilities.BerthedCount(facility.Node);
            var rotation = PartConverter.ToUnity(facility.Berth.Rotation);
            var berths = kind == MarkerKind.Platform ? 1 : facility.Def.Berths; // one pad for the whole platform
            for (var i = 0; i < berths; i++)
            {
                var marker = new HullMarker
                {
                    Kind = kind, Id = facility.Node, Index = i,
                    Position = kind == MarkerKind.Platform ? ToUnity(facility.Berth.Position) : ToUnity(world.BerthSpot(facility.Node, i)),
                    Rotation = rotation, Lit = kind == MarkerKind.Platform ? berthed > 0 : i < berthed,
                    DoorOpen = kind == MarkerKind.DockBerth && world.Facilities.IsDoorOpen(facility.Node),
                };
                if (kind == MarkerKind.DockBerth && i == 0)
                {
                    AddDoor(marker, seconds);
                }
                else
                {
                    _markers.Add(marker);
                }
            }
        }

        private void AddDoor(HullMarker marker, float seconds)
        {
            var key = (marker.Kind, marker.Id);
            _doors.TryGetValue(key, out var open);
            _doors[key] = Mathf.MoveTowards(open, marker.DoorOpen ? 1f : 0f, seconds / DoorSeconds);
            _seen.Add(key);
            _markers.Add(marker);
        }

        private void ForgetRemovedDoors()
        {
            _gone.Clear();
            foreach (var key in _doors.Keys)
            {
                if (!_seen.Contains(key))
                {
                    _gone.Add(key);
                }
            }

            foreach (var key in _gone)
            {
                _doors.Remove(key);
            }
        }

        /// <summary>Moves an exit frame back onto the face of the factory box it leaves from, sized to that face.</summary>
        private static void OntoFace(ref HullMarker exit, OrientedBox[] boxes)
        {
            if (boxes.Length == 0)
            {
                return;
            }

            var forward = exit.Rotation * Vector3.forward;
            var right = exit.Rotation * Vector3.right;
            var up = exit.Rotation * Vector3.up;
            var best = boxes[0];
            var bestFace = float.MinValue;
            foreach (var box in boxes)
            {
                var face = Vector3.Dot(ToUnity(box.Center), forward) + Extent(box, forward); // the box's outermost face
                if (face > bestFace)
                {
                    best = box;
                    bestFace = face;
                }
            }

            var behind = Vector3.Dot(exit.Position, forward) - bestFace;
            exit.Position -= forward * (behind - Bar); // just in front of the face
            exit.Size = new Vector2(2f * Extent(best, right) * FaceShare, 2f * Extent(best, up) * FaceShare);
        }

        /// <summary>Half the box's size along a direction, whatever its rotation.</summary>
        private static float Extent(in OrientedBox box, Vector3 direction)
        {
            var rotation = PartConverter.ToUnity(box.Rotation);
            var half = PartConverter.ToUnity(box.HalfExtents);
            return Mathf.Abs(Vector3.Dot(rotation * Vector3.right, direction)) * half.x
                + Mathf.Abs(Vector3.Dot(rotation * Vector3.up, direction)) * half.y
                + Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, direction)) * half.z;
        }

        /// <summary>A rectangle of bars: upright across the exit (on a face), or lying flat (on a pad).</summary>
        private static void Outline(Action<Color, Matrix4x4> add, Matrix4x4 root, Vector2 size, bool onPad, Color color)
        {
            var w = size.x * 0.5f;
            var h = size.y * 0.5f;
            if (onPad)
            {
                var lift = new Vector3(0f, -Bar, 0f); // the pad's local -Y points away from the platform
                Cube(add, root, lift + new Vector3(-w, 0f, 0f), new Vector3(Bar, Bar * 0.5f, size.y), color);
                Cube(add, root, lift + new Vector3(w, 0f, 0f), new Vector3(Bar, Bar * 0.5f, size.y), color);
                Cube(add, root, lift + new Vector3(0f, 0f, -h), new Vector3(size.x, Bar * 0.5f, Bar), color);
                Cube(add, root, lift + new Vector3(0f, 0f, h), new Vector3(size.x, Bar * 0.5f, Bar), color);
                return;
            }

            Cube(add, root, new Vector3(-w, 0f, 0f), new Vector3(Bar, size.y, Bar), color);
            Cube(add, root, new Vector3(w, 0f, 0f), new Vector3(Bar, size.y, Bar), color);
            Cube(add, root, new Vector3(0f, -h, 0f), new Vector3(size.x, Bar, Bar), color);
            Cube(add, root, new Vector3(0f, h, 0f), new Vector3(size.x, Bar, Bar), color);
        }

        private static Color PadColor(MarkerKind kind) =>
            kind == MarkerKind.DropOff ? DropOffColor : kind == MarkerKind.Refuel ? RefuelColor : MaintenanceColor;

        private static Vector3 ToUnity(SimVector3 v) => PartConverter.ToUnity(v);

        /// <summary>Two posts and a lintel across the local X axis, facing +Z.</summary>
        private static void Frame(Action<Color, Matrix4x4> add, Matrix4x4 root, float width, float height, Color color)
        {
            Cube(add, root, new Vector3(-width * 0.5f, 0f, 0f), new Vector3(Bar, height, Bar), color);
            Cube(add, root, new Vector3(width * 0.5f, 0f, 0f), new Vector3(Bar, height, Bar), color);
            Cube(add, root, new Vector3(0f, height * 0.5f, 0f), new Vector3(width + Bar, Bar, Bar), color);
        }

        /// <summary>Two panels that slide sideways out of the opening as <paramref name="open"/> goes from 0 to 1.</summary>
        private static void Doors(Action<Color, Matrix4x4> add, Matrix4x4 root, float width, float height, float open)
        {
            var panel = width * 0.5f;
            var slide = panel * open;
            var size = new Vector3(panel, height, Bar * 0.5f);
            Cube(add, root, new Vector3(-panel * 0.5f - slide, 0f, -Bar), size, DoorColor);
            Cube(add, root, new Vector3(panel * 0.5f + slide, 0f, -Bar), size, DoorColor);
        }

        private static void Ring(Action<Color, Matrix4x4> add, Matrix4x4 root, Color color)
        {
            const int segments = 8;
            var length = 2f * Mathf.PI * RingRadius / segments;
            for (var i = 0; i < segments; i++)
            {
                var angle = i * 360f / segments;
                var turn = Quaternion.Euler(0f, angle, 0f);
                var at = turn * new Vector3(0f, 0f, RingRadius);
                add(color, root * Matrix4x4.TRS(at, turn, new Vector3(length, Bar * 0.5f, Bar)));
            }
        }

        private static void Corners(Action<Color, Matrix4x4> add, Matrix4x4 root, float half, Color color)
        {
            for (var x = -1; x <= 1; x += 2)
            {
                for (var z = -1; z <= 1; z += 2)
                {
                    Cube(add, root, new Vector3(x * half, Light * 0.5f, z * half), Vector3.one * Light, color);
                }
            }
        }

        private static void Cube(Action<Color, Matrix4x4> add, Matrix4x4 root, Vector3 at, Vector3 size, Color color) =>
            add(color, root * Matrix4x4.TRS(at, Quaternion.identity, size));
    }
}
