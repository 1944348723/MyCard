using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Rng;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the deterministic match random source (task 1.3).
    /// Requirement 4.9 requires the whole match to be reproducible from a seed, so
    /// these cover reproducibility, clone independence, shuffle correctness and
    /// unbiased bounded draws. The end-to-end replay guarantee itself is covered
    /// later by Property 12.
    /// </summary>
    public class MatchRandomTests
    {
        private static uint[] Draw(MatchRandom random, int count)
        {
            var values = new uint[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = random.NextUInt32();
            }

            return values;
        }

        [Fact]
        public void Same_Seed_Produces_Same_Sequence()
        {
            uint[] first = Draw(new MatchRandom(20240617UL), 256);
            uint[] second = Draw(new MatchRandom(20240617UL), 256);

            Assert.Equal(first, second);
        }

        [Fact]
        public void Different_Seeds_Diverge()
        {
            uint[] first = Draw(new MatchRandom(1UL), 64);
            uint[] second = Draw(new MatchRandom(2UL), 64);

            Assert.NotEqual(first, second);
        }

        [Fact]
        public void Different_Streams_Diverge_For_The_Same_Seed()
        {
            uint[] first = Draw(new MatchRandom(7UL, 1UL), 64);
            uint[] second = Draw(new MatchRandom(7UL, 2UL), 64);

            Assert.NotEqual(first, second);
        }

        [Fact]
        public void Sequence_Does_Not_Get_Stuck_On_A_Constant()
        {
            uint[] values = Draw(new MatchRandom(0UL), 64);

            Assert.True(values.Distinct().Count() > 1, "PCG32 must not emit a constant sequence.");
        }

        [Fact]
        public void Clone_Continues_The_Same_Sequence()
        {
            var original = new MatchRandom(99UL);
            Draw(original, 10); // Move off the initial state.

            MatchRandom clone = original.Clone();

            Assert.Equal(Draw(original, 32), Draw(clone, 32));
        }

        [Fact]
        public void Clone_Is_Independent_Of_The_Original()
        {
            var original = new MatchRandom(99UL);
            Draw(original, 10);

            MatchRandom clone = original.Clone();
            Draw(clone, 500); // Advance only the clone.

            // The original's stream position is untouched: this is what makes a
            // rejected action leave the match state field-for-field unchanged.
            MatchRandom reference = new MatchRandom(99UL);
            Draw(reference, 10);

            Assert.Equal(Draw(reference, 32), Draw(original, 32));
        }

        [Fact]
        public void Clone_Reports_Equal_State_Until_One_Side_Advances()
        {
            var original = new MatchRandom(4242UL);
            Draw(original, 5);
            MatchRandom clone = original.Clone();

            Assert.True(original.StateEquals(clone));

            clone.NextUInt32();

            Assert.False(original.StateEquals(clone));
        }

        [Fact]
        public void Raw_State_Round_Trips()
        {
            var original = new MatchRandom(555UL);
            Draw(original, 17);

            MatchRandom restored = MatchRandom.FromRawState(
                original.Seed,
                original.Stream,
                original.GeneratorState.State,
                original.GeneratorState.Increment);

            Assert.True(original.StateEquals(restored));
            Assert.Equal(Draw(original, 16), Draw(restored, 16));
        }

        [Theory]
        [InlineData(1u)]
        [InlineData(2u)]
        [InlineData(3u)]
        [InlineData(30u)]
        [InlineData(uint.MaxValue)]
        public void Bounded_Draws_Stay_In_Range(uint bound)
        {
            var random = new MatchRandom(bound);

            for (int i = 0; i < 1000; i++)
            {
                uint value = random.NextUInt32(bound);
                Assert.InRange(value, 0u, bound - 1u);
            }
        }

        [Fact]
        public void Bounded_Draws_Reject_Instead_Of_Taking_A_Plain_Modulo()
        {
            // 2^31 + 1 does not divide 2^32, so a plain `raw % bound` would map two
            // raw words onto residue 0..2^31-2 and one onto the rest. The unbiased
            // implementation must instead discard raw words below the threshold.
            const uint bound = 2147483649u;
            const uint threshold = 2147483647u; // (2^32 - bound) % bound

            uint[] raw = Draw(new MatchRandom(31337UL), 400);
            var expected = new List<uint>();
            foreach (uint value in raw)
            {
                if (value >= threshold)
                {
                    expected.Add(value % bound);
                }
            }

            Assert.True(expected.Count > 0, "Test seed must produce at least one accepted draw.");
            Assert.True(
                expected.Count < raw.Length,
                "Test seed must produce at least one rejected draw, otherwise this proves nothing.");

            var bounded = new MatchRandom(31337UL);
            var actual = new List<uint>();
            for (int i = 0; i < expected.Count; i++)
            {
                actual.Add(bounded.NextUInt32(bound));
            }

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void NextInt_Honours_Both_Bounds()
        {
            var random = new MatchRandom(8080UL);
            var seen = new HashSet<int>();

            for (int i = 0; i < 2000; i++)
            {
                int value = random.NextInt(-3, 4);
                Assert.InRange(value, -3, 3);
                seen.Add(value);
            }

            Assert.Equal(7, seen.Count);
        }

        [Fact]
        public void NextInt_With_A_Single_Value_Range_Is_Constant()
        {
            var random = new MatchRandom(1UL);

            Assert.Equal(5, random.NextInt(5, 6));
        }

        [Fact]
        public void NextBool_Splits_Close_To_Even_And_Is_Reproducible()
        {
            int heads = 0;
            var random = new MatchRandom(0xC0FFEEUL);
            for (int i = 0; i < 10000; i++)
            {
                if (random.NextBool())
                {
                    heads++;
                }
            }

            Assert.InRange(heads, 4700, 5300);

            var a = new MatchRandom(77UL);
            var b = new MatchRandom(77UL);
            for (int i = 0; i < 64; i++)
            {
                Assert.Equal(a.NextBool(), b.NextBool());
            }
        }

        [Fact]
        public void Shuffle_Preserves_The_Multiset()
        {
            // Duplicates included: a real deck holds up to 2 copies of a card.
            var source = new List<int>();
            for (int i = 0; i < 30; i++)
            {
                source.Add(i / 2);
            }

            var shuffled = new List<int>(source);
            new MatchRandom(12345UL).Shuffle(shuffled);

            Assert.Equal(source.Count, shuffled.Count);
            Assert.Equal(source.OrderBy(x => x), shuffled.OrderBy(x => x));
        }

        [Fact]
        public void Shuffle_Is_Reproducible_For_A_Given_Seed()
        {
            var first = Enumerable.Range(0, 30).ToList();
            var second = Enumerable.Range(0, 30).ToList();

            new MatchRandom(2024UL).Shuffle(first);
            new MatchRandom(2024UL).Shuffle(second);

            Assert.Equal(first, second);
        }

        [Fact]
        public void Shuffle_Actually_Reorders()
        {
            var ordered = Enumerable.Range(0, 30).ToList();
            var shuffled = new List<int>(ordered);
            new MatchRandom(6UL).Shuffle(shuffled);

            Assert.NotEqual(ordered, shuffled);
        }

        [Fact]
        public void Shuffle_Handles_Empty_And_Single_Element_Lists()
        {
            var empty = new List<int>();
            var single = new List<int> { 42 };
            var random = new MatchRandom(1UL);

            random.Shuffle(empty);
            random.Shuffle(single);

            Assert.Empty(empty);
            Assert.Equal(new[] { 42 }, single);
            // Neither case may consume a draw, so the stream is still at its start.
            Assert.True(random.StateEquals(new MatchRandom(1UL)));
        }

        [Fact]
        public void Shuffle_Reaches_Every_Permutation_Of_Three_Elements()
        {
            // Fisher-Yates must be able to produce all n! orderings; a common
            // off-by-one (bounding the swap index by i instead of i+1) cannot.
            var random = new MatchRandom(31UL);
            var seen = new HashSet<string>();

            for (int i = 0; i < 600; i++)
            {
                var list = new List<int> { 0, 1, 2 };
                random.Shuffle(list);
                seen.Add(string.Join(",", list));
            }

            Assert.Equal(6, seen.Count);
        }
    }
}
