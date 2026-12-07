using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>What kind of body a hit or a destruction is about.</summary>
    public enum BodyKind : byte
    {
        Player,
        Civilian,
        Mothership,
        Enemy,

        /// <summary>A wreck (hit by shots; never destroyed as a ship).</summary>
        Wreck,

        /// <summary>A player or enemy escape pod.</summary>
        Pod,
    }

    /// <summary>A body destroyed during the last step: what, which one (its number in its kind), and where.</summary>
    public readonly struct Destruction : IEquatable<Destruction>
    {
        public Destruction(BodyKind kind, int index, Vector3 position)
        {
            Kind = kind;
            Index = index;
            Position = position;
        }

        public BodyKind Kind { get; }
        public int Index { get; }
        public Vector3 Position { get; }

        public bool Equals(Destruction other) => Kind == other.Kind && Index == other.Index && Position == other.Position;
        public override bool Equals(object obj) => obj is Destruction other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Kind, Index, Position);
        public override string ToString() => $"{Kind} {Index} at {Position}";
    }

    /// <summary>One body: its kind and its number within that kind (0 for the mothership).</summary>
    public readonly struct BodyRef : IEquatable<BodyRef>
    {
        public BodyRef(BodyKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        /// <summary>No body (number -1).</summary>
        public static readonly BodyRef None = new BodyRef(BodyKind.Player, -1);

        public BodyKind Kind { get; }
        public int Index { get; }

        public bool Equals(BodyRef other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is BodyRef other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Kind, Index);
        public override string ToString() => $"{Kind} {Index}";
    }
}
