using System;
using System.Collections.Generic;

namespace MyCard.Core.Rng
{
    /// <summary>
    /// The single random source of a match. Every random ordering and every random
    /// selection the engine performs must be drawn from this object
    /// (Requirement 4.9); the engine never touches <c>System.Random</c>,
    /// <c>UnityEngine.Random</c>, <c>DateTime.Now</c> or <c>Guid.NewGuid</c>.
    /// </summary>
    /// <remarks>
    /// A <see cref="MatchRandom"/> lives inside <c>GameState</c> and is copied by
    /// <c>GameState.Clone()</c>, because the engine speculates on a clone and only
    /// swaps it in when the action is accepted. <see cref="Clone"/> therefore returns
    /// a fully independent generator: draws taken from the clone never advance the
    /// original, so a rejected action leaves the random stream untouched.
    /// </remarks>
    public sealed class MatchRandom
    {
        public const ulong DefaultStream = 0xDA3E39CB94B95BDBUL;

        public ulong Seed { get; }

        public ulong Stream { get; }

        public Pcg32 GeneratorState
        {
            get { return _generator; }
        }

        private Pcg32 _generator;

        public MatchRandom(ulong seed) : this(seed, DefaultStream) {}

        public MatchRandom(ulong seed, ulong stream)
        {
            Seed = seed;
            Stream = stream;
            _generator = new Pcg32(seed, stream);
        }

        // Clone用
        private MatchRandom(ulong seed, ulong stream, Pcg32 generator)
        {
            Seed = seed;
            Stream = stream;
            _generator = generator;
        }

        // 深拷贝
        public MatchRandom Clone()
        {
            return new MatchRandom(Seed, Stream, _generator);
        }

        /// <summary>Restores a source mid-stream, e.g. when rehydrating a persisted state.</summary>
        public static MatchRandom FromRawState(ulong seed, ulong stream, ulong state, ulong increment)
        {
            return new MatchRandom(seed, stream, Pcg32.FromRawState(state, increment));
        }

        /// <summary>Field-for-field comparison, used by <c>GameState.StructuralEquals</c>.</summary>
        public bool StateEquals(MatchRandom other)
        {
            if (other == null)
            {
                return false;
            }

            return Seed == other.Seed
                && Stream == other.Stream
                && _generator.Equals(other._generator);
        }

        /// <summary>Draws the next 32-bit value, uniform over the whole range.</summary>
        public uint NextUInt32()
        {
            return _generator.NextUInt32();
        }

        /// <summary>
        /// Draws a value uniform over <c>[0, exclusiveUpperBound)</c>.
        /// </summary>
        /// <remarks>
        /// Uses rejection sampling rather than a plain <c>% bound</c>: modulo maps an
        /// unevenly sized set of raw words onto each residue whenever the bound does
        /// not divide 2^32, which would bias shuffles and the coin flip that picks the
        /// first player (Requirement 4.3 needs both sides at exactly 50%).
        /// </remarks>
        public uint NextUInt32(uint exclusiveUpperBound)
        {
            if (exclusiveUpperBound == 0u)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(exclusiveUpperBound), "The upper bound must be greater than zero.");
            }

            if (exclusiveUpperBound == 1u)
            {
                return 0u;
            }

            // Discard the raw values below the threshold: what remains is a whole
            // number of complete cycles of [0, bound), so the modulo is unbiased.
            uint threshold = unchecked((uint)((0x100000000UL - exclusiveUpperBound) % exclusiveUpperBound));

            while (true)
            {
                uint draw = _generator.NextUInt32();
                if (draw >= threshold)
                {
                    return draw % exclusiveUpperBound;
                }
            }
        }

        /// <summary>Draws a value uniform over <c>[minInclusive, maxExclusive)</c>.</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
            }

            uint range = unchecked((uint)((long)maxExclusive - minInclusive));
            return unchecked((int)((long)minInclusive + NextUInt32(range)));
        }

        /// <summary>
        /// Draws a fair coin flip. Used for the first-player choice, where each side
        /// must have probability exactly 50% (Requirement 4.3).
        /// </summary>
        public bool NextBool()
        {
            // Take the top bit: the PCG output word is uniform, so the high bit splits
            // the range into two exactly equal halves with no rejection needed.
            return (_generator.NextUInt32() >> 31) != 0u;
        }

        public void Shuffle<T>(IList<T> list)
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)NextUInt32((uint)(i + 1));
                if (j != i)
                {
                    (list[j], list[i]) = (list[i], list[j]);
                }
            }
        }
    }
}
