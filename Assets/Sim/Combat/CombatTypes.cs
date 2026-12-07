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
}
