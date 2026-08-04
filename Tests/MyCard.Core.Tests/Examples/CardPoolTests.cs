using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="CardPool"/>, <see cref="CardIndexRegistry"/> and
    /// <see cref="PoolFingerprint"/> (task 2.1).
    /// </summary>
    /// <remarks>
    /// The ordinals and the fingerprint are consumed by <c>Deck_Code_Codec</c> and travel
    /// inside shared deck codes, so these tests pin down the ordering rule, the
    /// order-sensitivity of the digest, and the fact that an out-of-range ordinal fails
    /// softly rather than throwing (it has to map onto <c>UnknownCardOrdinal</c>,
    /// Requirement 3.12).
    /// </remarks>
    public class CardPoolTests
    {
        private static CardDefinition Card(string cardId, HeroClass heroClass = HeroClass.Neutral)
        {
            return new CardDefinition(
                cardId, "名称", string.Empty, 1, CardType.Minion, Rarity.Basic, heroClass,
                string.Empty, baseAttack: 1, baseHealth: 1);
        }

        [Fact]
        public void Pool_Sorts_By_CardId_Regardless_Of_Input_Order()
        {
            var pool = new CardPool(new[] { Card("m_c"), Card("a_a"), Card("z_b") });

            Assert.Equal(new[] { "a_a", "m_c", "z_b" }, pool.Cards.Select(c => c.CardId));
            Assert.Equal(3, pool.Count);
        }

        [Fact]
        public void Pool_Ordering_Is_Ordinal_Not_Culture_Aware()
        {
            // Ordinal puts every uppercase letter before every lowercase one; a
            // culture-aware compare would interleave them and shift every ordinal,
            // invalidating previously shared deck codes.
            var pool = new CardPool(new[] { Card("a"), Card("B") });

            Assert.Equal(new[] { "B", "a" }, pool.Cards.Select(c => c.CardId));
        }

        [Fact]
        public void Pool_Order_Is_Independent_Of_Input_Permutation()
        {
            var cards = new[] { Card("a"), Card("b"), Card("c"), Card("d") };
            var forward = new CardPool(cards);
            var reversed = new CardPool(cards.Reverse());

            Assert.Equal(forward.Cards.Select(c => c.CardId), reversed.Cards.Select(c => c.CardId));
            Assert.Equal(forward.Fingerprint, reversed.Fingerprint);
        }

        [Fact]
        public void Pool_Rejects_Duplicate_CardIds()
        {
            Assert.Throws<ArgumentException>(() => new CardPool(new[] { Card("dup"), Card("dup") }));
        }

        [Fact]
        public void Empty_Pool_Is_Empty_And_Has_The_Bare_Offset_Basis_Digest()
        {
            Assert.Equal(0, CardPool.Empty.Count);
            Assert.Empty(CardPool.Empty.Cards);
            Assert.Equal(PoolFingerprint.OffsetBasis, CardPool.Empty.Fingerprint);
            Assert.Equal(PoolFingerprint.Empty, CardPool.Empty.Fingerprint);
        }

        [Fact]
        public void Lookup_Finds_Present_Cards_And_Reports_Absent_Ones()
        {
            var pool = new CardPool(new[] { Card("a"), Card("b") });

            Assert.True(pool.Contains("a"));
            Assert.False(pool.Contains("missing"));
            Assert.False(pool.Contains(null!));

            Assert.True(pool.TryGet("b", out CardDefinition? found));
            Assert.Equal("b", found!.CardId);
            Assert.False(pool.TryGet("missing", out _));

            Assert.Equal("a", pool.GetById("a").CardId);
            Assert.Throws<ArgumentException>(() => pool.GetById("missing"));
        }

        [Fact]
        public void Ordinals_Follow_The_Sorted_View()
        {
            var pool = new CardPool(new[] { Card("c"), Card("a"), Card("b") });

            Assert.Equal(0, pool.OrdinalOf("a"));
            Assert.Equal(1, pool.OrdinalOf("b"));
            Assert.Equal(2, pool.OrdinalOf("c"));
            Assert.Equal(-1, pool.OrdinalOf("missing"));
            Assert.Equal("b", pool.GetByOrdinal(1).CardId);
            Assert.Throws<ArgumentOutOfRangeException>(() => pool.GetByOrdinal(3));
            Assert.Throws<ArgumentOutOfRangeException>(() => pool.GetByOrdinal(-1));
        }

        [Fact]
        public void Registry_Is_A_Bijection_Between_CardId_And_Ordinal()
        {
            var pool = new CardPool(new[] { Card("c"), Card("a"), Card("b") });
            CardIndexRegistry registry = pool.IndexRegistry;

            Assert.Equal(pool.Count, registry.Count);
            Assert.Equal(new[] { "a", "b", "c" }, registry.OrderedCardIds);

            for (int ordinal = 0; ordinal < registry.Count; ordinal++)
            {
                string cardId = registry.CardIdOf(ordinal);
                Assert.Equal(ordinal, registry.OrdinalOf(cardId));
            }
        }

        [Fact]
        public void Registry_Reports_Unknown_Ordinals_Without_Throwing()
        {
            // Deck code decoding needs a soft failure here to report UnknownCardOrdinal.
            CardIndexRegistry registry = new CardPool(new[] { Card("a") }).IndexRegistry;

            Assert.True(registry.TryGetCardId(0, out string? known));
            Assert.Equal("a", known);
            Assert.False(registry.TryGetCardId(1, out _));
            Assert.False(registry.TryGetCardId(-1, out _));
            Assert.False(registry.TryGetCard(1, out _));

            Assert.True(registry.TryGetOrdinal("a", out int ordinal));
            Assert.Equal(0, ordinal);
            Assert.False(registry.TryGetOrdinal("missing", out _));
            Assert.Throws<ArgumentException>(() => registry.OrdinalOf("missing"));
        }

        [Fact]
        public void Registry_Exposes_The_Pool_Fingerprint()
        {
            var pool = new CardPool(new[] { Card("a"), Card("b") });

            Assert.Equal(pool.Fingerprint, pool.IndexRegistry.Fingerprint);
        }

        [Fact]
        public void Fingerprint_Is_Stable_For_The_Same_Ordered_Ids()
        {
            var first = new CardPool(new[] { Card("a"), Card("b"), Card("c") });
            var second = new CardPool(new[] { Card("b"), Card("c"), Card("a") });

            Assert.Equal(first.Fingerprint, second.Fingerprint);
        }

        [Fact]
        public void Fingerprint_Changes_When_The_Id_Set_Changes()
        {
            var baseline = new CardPool(new[] { Card("a"), Card("b") });
            var added = new CardPool(new[] { Card("a"), Card("b"), Card("c") });
            var renamed = new CardPool(new[] { Card("a"), Card("z") });

            Assert.NotEqual(baseline.Fingerprint, added.Fingerprint);
            Assert.NotEqual(baseline.Fingerprint, renamed.Fingerprint);
        }

        [Fact]
        public void Fingerprint_Ignores_Non_Id_Fields()
        {
            // The digest exists to detect a different card *set*; a stat tweak must not
            // invalidate deck codes already in circulation.
            var pool = new CardPool(new[] { Card("a") });
            var retuned = new CardPool(new[]
            {
                new CardDefinition(
                    "a", "改名", "新文本", 7, CardType.Minion, Rarity.Legendary, HeroClass.Mage,
                    string.Empty, baseAttack: 9, baseHealth: 9),
            });

            Assert.Equal(pool.Fingerprint, retuned.Fingerprint);
        }

        [Fact]
        public void Fingerprint_Is_Order_Sensitive()
        {
            uint ascending = PoolFingerprint.Compute(new[] { "a", "b" });
            uint descending = PoolFingerprint.Compute(new[] { "b", "a" });

            Assert.NotEqual(ascending, descending);
        }

        [Fact]
        public void Fingerprint_Separates_Ids_So_Boundaries_Cannot_Collide()
        {
            // Plain concatenation would make these two pools digest identically.
            uint split = PoolFingerprint.Compute(new[] { "ab", "c" });
            uint shifted = PoolFingerprint.Compute(new[] { "a", "bc" });

            Assert.NotEqual(split, shifted);
        }

        [Fact]
        public void Fingerprint_Matches_The_Fnv1a_Reference_Walk()
        {
            // An independent walk of FNV-1a over the same bytes, so a future change to
            // the digest implementation cannot silently alter values already embedded in
            // shared deck codes.
            var ids = new[] { "mage_fireball", "neutral_河狸" };
            uint expected = PoolFingerprint.OffsetBasis;
            foreach (string id in ids)
            {
                foreach (byte b in System.Text.Encoding.UTF8.GetBytes(id))
                {
                    expected = unchecked((expected ^ b) * PoolFingerprint.Prime);
                }

                expected = unchecked((expected ^ PoolFingerprint.Separator) * PoolFingerprint.Prime);
            }

            Assert.Equal(expected, PoolFingerprint.Compute(ids));
        }

        [Fact]
        public void Fingerprint_Rejects_Null_Input()
        {
            Assert.Throws<ArgumentNullException>(() => PoolFingerprint.Compute((IEnumerable<string>)null!));
            Assert.Throws<ArgumentException>(() => PoolFingerprint.Compute(new string[] { null! }));
        }

        [Theory]
        [InlineData(CardType.Minion, true, true, false, false)]
        [InlineData(CardType.Weapon, true, false, true, false)]
        [InlineData(CardType.Spell, false, false, false, true)]
        [InlineData(CardType.HeroPower, false, false, false, true)]
        public void Field_Applicability_Follows_CardType(
            CardType type, bool attack, bool health, bool durability, bool scriptRef)
        {
            Assert.Equal(attack, CardLimits.RequiresBaseAttack(type));
            Assert.Equal(health, CardLimits.RequiresBaseHealth(type));
            Assert.Equal(durability, CardLimits.RequiresDurability(type));
            Assert.Equal(scriptRef, CardLimits.RequiresNonEmptyEffectScriptRef(type));
        }
    }
}
