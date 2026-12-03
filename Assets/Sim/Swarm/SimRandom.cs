namespace Mothership.Sim
{
    /// <summary>
    /// Seeded random numbers owned by the simulation (xorshift64*, seeded through splitmix64).
    /// The sequence depends only on the seed, so runs are reproducible.
    /// </summary>
    public sealed class SimRandom
    {
        private ulong _state;

        public SimRandom(ulong seed)
        {
            // splitmix64 spreads any seed, including 0, into a non-zero state.
            var z = seed + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            _state = z == 0 ? 0x9E3779B97F4A7C15UL : z;
        }

        public ulong NextULong()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>A float in [0, 1).</summary>
        public float NextFloat()
        {
            // The top 24 bits fit a float mantissa exactly.
            return (NextULong() >> 40) * (1f / (1 << 24));
        }

        /// <summary>A float in [min, max).</summary>
        public float Range(float min, float max)
        {
            var value = min + (max - min) * NextFloat();
            return value < max ? value : min;
        }
    }
}
