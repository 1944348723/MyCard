using System;

namespace MyCard.Core.Rng
{
    /// <summary>
    /// PCG-XSH-RR 64/32 permuted congruential generator, 置换同余生成器
    /// </summary>
    /// <remarks>
    /// The engine must reproduce a match bit-for-bit across processes, runtimes and
    /// platforms (Requirement 4.9), so the random source cannot be
    /// <c>System.Random</c> (its algorithm is not stable across .NET runtimes) nor
    /// <c>UnityEngine.Random</c> (global mutable state, engine-owned). PCG32 is a
    /// fixed, fully specified recurrence over a 64-bit state, so the sequence is a
    /// pure function of (seed, stream).
    ///
    /// This is a value type: copying it copies the whole generator state, which is
    /// what lets <see cref="MatchRandom.Clone"/> hand out independent generators for
    /// the engine's speculate-on-a-clone-then-swap-in flow.
    /// </remarks>
    public struct Pcg32 : IEquatable<Pcg32>
    {
        public readonly ulong State
        {
            get { return _state; }
        }

        public readonly ulong Increment
        {
            get { return _increment; }
        }
        
        /// <summary>The LCG multiplier fixed by the PCG reference implementation.</summary>
        private const ulong Multiplier = 6364136223846793005UL;

        private ulong _state;

        /// <summary>Stream selector; always odd, which keeps the LCG full-period.</summary>
        private ulong _increment;

        /// <summary>Seeds the generator exactly as the PCG reference <c>pcg32_srandom_r</c> does.</summary>
        public Pcg32(ulong seed, ulong stream)
        {
            _state = 0UL;
            _increment = (stream << 1) | 1UL;
            Step();
            unchecked
            {
                _state += seed;
            }
            Step();
        }

        /// <summary>Restores a generator from a previously captured raw state.</summary>
        public static Pcg32 FromRawState(ulong state, ulong increment)
        {
            Pcg32 generator = default(Pcg32);
            generator._state = state;
            generator._increment = increment | 1UL;
            return generator;
        }

        /// <summary>Advances the state and returns the next 32-bit output word.</summary>
        public uint NextUInt32()
        {
            ulong previous = _state;
            Step();
            unchecked
            {
                // XSH: xorshift the high bits down, RR: rotate right by the top 5 bits.
                uint xorShifted = (uint)(((previous >> 18) ^ previous) >> 27);
                int rotation = (int)(previous >> 59);
                return (xorShifted >> rotation) | (xorShifted << ((-rotation) & 31));
            }
        }

        private void Step()
        {
            unchecked
            {
                _state = (_state * Multiplier) + _increment;
            }
        }

        /// <summary>Compares raw generator state, so two sources can be checked for identical position.</summary>
        public bool Equals(Pcg32 other)
        {
            return _state == other._state && _increment == other._increment;
        }
    }
}
