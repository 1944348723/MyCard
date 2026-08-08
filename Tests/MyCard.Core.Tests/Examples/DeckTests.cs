using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using Xunit;
using Collection = MyCard.Core.Decks.Collection;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="Deck"/>, <see cref="DeckEntry"/> and
    /// <see cref="Collection"/> (task 3.1).
    /// </summary>
    /// <remarks>
    /// These pin down the structural bounds of Requirement 3.1 and the two statistics the
    /// deck builder displays (Requirement 3.7): the copy total with its remaining-slots
    /// complement, and the 9-bucket mana curve whose boundary at "7 versus above 7" is easy
    /// to get wrong by one.
    /// </remarks>
    public class DeckTests
    {
        private static CardDefinition Card(
            string cardId,
            int manaCost = 1,
            Rarity rarity = Rarity.Common,
            HeroClass heroClass = HeroClass.Neutral)
        {
            return new CardDefinition(
                cardId, "名称", string.Empty, manaCost, CardType.Minion, rarity, heroClass,
                string.Empty, baseAttack: 1, baseHealth: 1);
        }

        private static Deck DeckOf(params DeckEntry[] entries)
        {
            return new Deck("套牌", HeroClass.Mage, entries);
        }

        [Fact]
        public void Entry_Requires_One_Or_Two_Copies()
        {
            Assert.Equal(1, new DeckEntry("a", 1).Copies);
            Assert.Equal(2, new DeckEntry("a", 2).Copies);

            Assert.Throws<ArgumentOutOfRangeException>(() => new DeckEntry("a", 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DeckEntry("a", 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DeckEntry("a", -1));
        }

        [Fact]
        public void Entry_Requires_A_Card_Id_Within_The_Card_Bounds()
        {
            Assert.Throws<ArgumentException>(() => new DeckEntry(null!, 1));
            Assert.Throws<ArgumentException>(() => new DeckEntry(string.Empty, 1));
            Assert.Throws<ArgumentException>(
                () => new DeckEntry(new string('x', CardLimits.CardIdMaxLength + 1), 1));
        }

        [Fact]
        public void Entry_Equality_Is_By_Value_And_Ordinal()
        {
            Assert.Equal(new DeckEntry("a", 2), new DeckEntry("a", 2));
            Assert.True(new DeckEntry("a", 2) == new DeckEntry("a", 2));
            Assert.True(new DeckEntry("a", 1) != new DeckEntry("a", 2));
            Assert.NotEqual(new DeckEntry("a", 1), new DeckEntry("A", 1));
            Assert.Equal(new DeckEntry("a", 2).GetHashCode(), new DeckEntry("a", 2).GetHashCode());
        }

        [Fact]
        public void Default_Entry_Is_Recognisably_Uninitialized()
        {
            Assert.True(default(DeckEntry).IsUninitialized);
            Assert.False(new DeckEntry("a", 1).IsUninitialized);
            Assert.Throws<InvalidOperationException>(() => default(DeckEntry).WithCopies(1));
            Assert.Equal(new DeckEntry("a", 2), new DeckEntry("a", 1).WithCopies(2));
        }

        [Fact]
        public void Deck_Name_Must_Be_1_To_24_Characters_And_Not_Blank()
        {
            Assert.Equal("x", DeckWithName("x").Name);
            Assert.Equal(
                new string('x', DeckLimits.NameMaxLength),
                DeckWithName(new string('x', DeckLimits.NameMaxLength)).Name);

            Assert.Throws<ArgumentException>(() => DeckWithName(null!));
            Assert.Throws<ArgumentException>(() => DeckWithName(string.Empty));
            Assert.Throws<ArgumentException>(
                () => DeckWithName(new string('x', DeckLimits.NameMaxLength + 1)));
            Assert.Throws<ArgumentException>(() => DeckWithName("   "));
            Assert.Throws<ArgumentException>(() => DeckWithName("\t\n"));

            static Deck DeckWithName(string name)
            {
                return new Deck(name, HeroClass.Mage, Array.Empty<DeckEntry>());
            }
        }

        [Fact]
        public void Deck_Keeps_Class_And_Entry_Order()
        {
            var deck = new Deck(
                "顺序", HeroClass.Hunter,
                new[] { new DeckEntry("c", 1), new DeckEntry("a", 2), new DeckEntry("b", 1) });

            Assert.Equal(HeroClass.Hunter, deck.Class);
            Assert.Equal(new[] { "c", "a", "b" }, deck.Entries.Select(e => e.CardId));
        }

        [Fact]
        public void Deck_Rejects_Undefined_Class_More_Than_30_Entries_And_Default_Entries()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new Deck("x", (HeroClass)99, Array.Empty<DeckEntry>()));

            IEnumerable<DeckEntry> thirtyOne = Enumerable
                .Range(0, DeckLimits.MaxEntries + 1)
                .Select(i => new DeckEntry("c" + i, 1));
            Assert.Throws<ArgumentException>(() => DeckOf(thirtyOne.ToArray()));

            Assert.Throws<ArgumentException>(() => DeckOf(default(DeckEntry)));
            Assert.Throws<ArgumentNullException>(() => new Deck("x", HeroClass.Mage, null!));
        }

        [Fact]
        public void Deck_Accepts_Exactly_30_Entries()
        {
            Deck deck = DeckOf(Enumerable
                .Range(0, DeckLimits.MaxEntries)
                .Select(i => new DeckEntry("c" + i, 1))
                .ToArray());

            Assert.Equal(DeckLimits.MaxEntries, deck.Entries.Count);
            Assert.Equal(DeckLimits.RequiredTotalCopies, deck.TotalCopies);
            Assert.Equal(0, deck.RemainingSlots);
        }

        [Fact]
        public void Deck_Does_Not_Alias_The_Entries_It_Was_Given()
        {
            var source = new List<DeckEntry> { new DeckEntry("a", 1) };
            Deck deck = DeckOf(source.ToArray());
            source.Add(new DeckEntry("b", 1));

            Assert.Single(deck.Entries);
        }

        [Fact]
        public void Total_Copies_And_Remaining_Slots_Are_Complementary()
        {
            Deck deck = DeckOf(new DeckEntry("a", 2), new DeckEntry("b", 1));

            Assert.Equal(3, deck.TotalCopies);
            Assert.Equal(DeckLimits.RequiredTotalCopies - 3, deck.RemainingSlots);
        }

        [Fact]
        public void Remaining_Slots_Goes_Negative_For_An_Over_Filled_Deck()
        {
            // 16 entries x 2 copies = 32 > 30, reachable within the 30-entry ceiling.
            Deck deck = DeckOf(Enumerable
                .Range(0, 16)
                .Select(i => new DeckEntry("c" + i, 2))
                .ToArray());

            Assert.Equal(32, deck.TotalCopies);
            Assert.Equal(-2, deck.RemainingSlots);
        }

        [Fact]
        public void Copies_Of_Sums_Every_Entry_Naming_The_Card()
        {
            Deck deck = DeckOf(new DeckEntry("a", 2), new DeckEntry("b", 1), new DeckEntry("a", 1));

            Assert.Equal(3, deck.CopiesOf("a"));
            Assert.Equal(1, deck.CopiesOf("b"));
            Assert.Equal(0, deck.CopiesOf("missing"));
            Assert.Equal(0, deck.CopiesOf(null!));
        }

        [Fact]
        public void Mana_Curve_Has_9_Buckets_With_7_And_Above_7_Kept_Apart()
        {
            var pool = new CardPool(new[]
            {
                Card("c0", manaCost: 0), Card("c1", manaCost: 1), Card("c2", manaCost: 2),
                Card("c3", manaCost: 3), Card("c4", manaCost: 4), Card("c5", manaCost: 5),
                Card("c6", manaCost: 6), Card("c7", manaCost: 7), Card("c8", manaCost: 8),
                Card("c12", manaCost: 12),
            });
            Deck deck = DeckOf(
                new DeckEntry("c0", 1), new DeckEntry("c1", 1), new DeckEntry("c2", 1),
                new DeckEntry("c3", 1), new DeckEntry("c4", 1), new DeckEntry("c5", 1),
                new DeckEntry("c6", 1), new DeckEntry("c7", 1), new DeckEntry("c8", 1),
                new DeckEntry("c12", 1));

            int[] curve = deck.ComputeManaCurve(pool);

            Assert.Equal(DeckLimits.ManaCurveBucketCount, curve.Length);
            // Costs 0..7 each land in their own bucket; 8 and 12 share the last one.
            Assert.Equal(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 2 }, curve);
        }

        [Fact]
        public void Mana_Curve_Counts_Copies_So_It_Sums_To_The_Copy_Total()
        {
            var pool = new CardPool(new[] { Card("a", manaCost: 3), Card("b", manaCost: 3) });
            Deck deck = DeckOf(new DeckEntry("a", 2), new DeckEntry("b", 1));

            int[] curve = deck.ComputeManaCurve(pool);

            Assert.Equal(3, curve[3]);
            Assert.Equal(deck.TotalCopies, curve.Sum());
        }

        [Fact]
        public void Mana_Curve_Rejects_A_Pool_Missing_One_Of_The_Cards()
        {
            var pool = new CardPool(new[] { Card("a") });
            Deck deck = DeckOf(new DeckEntry("a", 1), new DeckEntry("missing", 1));

            Assert.Throws<ArgumentException>(() => deck.ComputeManaCurve(pool));
            Assert.Throws<ArgumentNullException>(() => deck.ComputeManaCurve(null!));
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(6, 6)]
        [InlineData(7, 7)]
        [InlineData(8, 8)]
        [InlineData(30, 8)]
        public void Bucket_Of_Maps_Costs_Above_7_Onto_The_Last_Bucket(int manaCost, int expected)
        {
            Assert.Equal(expected, DeckLimits.ManaCurveBucketOf(manaCost));
        }

        [Fact]
        public void Legendary_Copy_Ceiling_Is_One_And_Two_Otherwise()
        {
            Assert.Equal(1, DeckLimits.MaxCopiesFor(Rarity.Legendary));
            Assert.Equal(2, DeckLimits.MaxCopiesFor(Rarity.Basic));
            Assert.Equal(2, DeckLimits.MaxCopiesFor(Rarity.Epic));
        }

        [Fact]
        public void Collection_Reports_Copies_Owned_And_Zero_For_Absent_Cards()
        {
            var collection = new Collection(new Dictionary<string, int> { ["a"] = 2, ["b"] = 1 });

            Assert.Equal(2, collection.GetCopiesOwned("a"));
            Assert.Equal(1, collection.GetCopiesOwned("b"));
            Assert.Equal(0, collection.GetCopiesOwned("missing"));
            Assert.Equal(0, collection.GetCopiesOwned(null));
            Assert.True(collection.Owns("a"));
            Assert.False(collection.Owns("missing"));
        }

        [Fact]
        public void Collection_Treats_Zero_Copies_As_Not_Owned()
        {
            var collection = new Collection(new Dictionary<string, int> { ["a"] = 0, ["b"] = 1 });

            Assert.Equal(new[] { "b" }, collection.CardIds);
            Assert.Equal(1, collection.OwnedKindCount);
            Assert.False(collection.Owns("a"));
        }

        [Fact]
        public void Collection_Card_Ids_Are_In_Ordinal_Order()
        {
            var collection = new Collection(new[]
            {
                new KeyValuePair<string, int>("c", 1),
                new KeyValuePair<string, int>("a", 1),
                new KeyValuePair<string, int>("B", 1),
            });

            Assert.Equal(new[] { "B", "a", "c" }, collection.CardIds);
        }

        [Fact]
        public void Collection_Rejects_Null_Ids_Negative_Copies_And_Duplicates()
        {
            Assert.Throws<ArgumentNullException>(
                () => new Collection((IEnumerable<KeyValuePair<string, int>>)null!));
            Assert.Throws<ArgumentException>(() => new Collection(new[]
            {
                new KeyValuePair<string, int>(null!, 1),
            }));
            Assert.Throws<ArgumentException>(() => new Collection(new[]
            {
                new KeyValuePair<string, int>("a", -1),
            }));
            Assert.Throws<ArgumentException>(() => new Collection(new[]
            {
                new KeyValuePair<string, int>("a", 1),
                new KeyValuePair<string, int>("a", 2),
            }));
        }

        [Fact]
        public void Empty_Collection_Owns_Nothing()
        {
            Assert.Empty(Collection.Empty.CardIds);
            Assert.Equal(0, Collection.Empty.OwnedKindCount);
            Assert.Equal(0, Collection.Empty.GetCopiesOwned("a"));
        }

        [Fact]
        public void Initial_Collection_Is_Two_Copies_Of_Every_Basic_Card()
        {
            var pool = new CardPool(new[]
            {
                Card("basic_a", rarity: Rarity.Basic),
                Card("basic_b", rarity: Rarity.Basic),
                Card("rare_c", rarity: Rarity.Rare),
                Card("legend_d", rarity: Rarity.Legendary),
            });

            Collection initial = Collection.InitialFor(pool);

            Assert.Equal(new[] { "basic_a", "basic_b" }, initial.CardIds);
            Assert.Equal(2, initial.GetCopiesOwned("basic_a"));
            Assert.Equal(2, initial.GetCopiesOwned("basic_b"));
            Assert.Equal(0, initial.GetCopiesOwned("rare_c"));
            Assert.Throws<ArgumentNullException>(() => Collection.InitialFor(null!));
        }
    }
}
