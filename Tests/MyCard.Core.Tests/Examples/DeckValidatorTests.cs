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
    /// Unit tests for <see cref="DeckValidator"/> and <see cref="DeckValidationResult"/>
    /// (task 3.1).
    /// </summary>
    /// <remarks>
    /// The three-way legal / incomplete / illegal split of Requirement 3.9 is the delicate
    /// part: only an under-filled deck that breaks nothing else is incomplete, so these tests
    /// keep an over-filled deck and an under-filled-plus-off-class deck on the illegal side.
    /// The violation categories are asserted directly because Requirement 3.6 has the deck
    /// builder branch on them.
    /// </remarks>
    public class DeckValidatorTests
    {
        private const HeroClass DeckClass = HeroClass.Mage;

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

        /// <summary>
        /// A pool of 20 two-copy-legal cards (c0..c19) plus a Legendary, an off-class card
        /// and a Neutral, enough to build a 30-card deck out of 15 entries.
        /// </summary>
        private static CardPool BuildPool()
        {
            var cards = new List<CardDefinition>();
            for (int i = 0; i < 20; i++)
            {
                cards.Add(Card("c" + i, manaCost: i % 9, heroClass: DeckClass));
            }

            cards.Add(Card("legend", rarity: Rarity.Legendary, heroClass: DeckClass));
            cards.Add(Card("offclass", heroClass: HeroClass.Warrior));
            cards.Add(Card("neutral", heroClass: HeroClass.Neutral));
            return new CardPool(cards);
        }

        /// <summary>Owns 2 copies of everything in <paramref name="pool"/>.</summary>
        private static Collection OwnsEverything(CardPool pool)
        {
            return new Collection(pool.Cards.Select(
                c => new KeyValuePair<string, int>(c.CardId, 2)));
        }

        /// <summary>15 entries x 2 copies = a 30-card, on-class, fully owned deck.</summary>
        private static DeckEntry[] LegalEntries()
        {
            return Enumerable.Range(0, 15).Select(i => new DeckEntry("c" + i, 2)).ToArray();
        }

        private static Deck DeckOf(IEnumerable<DeckEntry> entries, string name = "套牌")
        {
            return new Deck(name, DeckClass, entries);
        }

        private static DeckValidationResult Validate(
            Deck deck, CardPool? pool = null, Collection? collection = null)
        {
            CardPool effectivePool = pool ?? BuildPool();
            return DeckValidator.Instance.Validate(
                deck, effectivePool, collection ?? OwnsEverything(effectivePool));
        }

        private static DeckViolationKind[] KindsOf(DeckValidationResult result)
        {
            return result.Violations.Select(v => v.Kind).Distinct().OrderBy(k => k).ToArray();
        }

        [Fact]
        public void A_30_Card_On_Class_Owned_Deck_Is_Legal_And_Playable()
        {
            DeckValidationResult result = Validate(DeckOf(LegalEntries()));

            Assert.True(result.IsLegal);
            Assert.False(result.IsIncomplete);
            Assert.True(result.IsPlayable);
            Assert.Empty(result.Violations);
        }

        [Fact]
        public void Under_Filled_But_Otherwise_Sound_Deck_Is_Incomplete_Not_Playable()
        {
            // 29 cards: Requirement 3.9's saveable-but-unplayable case.
            DeckEntry[] entries = LegalEntries().Take(14)
                .Append(new DeckEntry("c14", 1))
                .ToArray();
            Deck deck = DeckOf(entries);
            Assert.Equal(29, deck.TotalCopies);

            DeckValidationResult result = Validate(deck);

            Assert.False(result.IsLegal);
            Assert.True(result.IsIncomplete);
            Assert.False(result.IsPlayable);
            Assert.Equal(new[] { DeckViolationKind.TotalCount }, KindsOf(result));
            Assert.All(result.Violations, v => Assert.Null(v.CardId));
        }

        [Fact]
        public void An_Empty_Deck_Is_Incomplete()
        {
            DeckValidationResult result = Validate(DeckOf(Array.Empty<DeckEntry>()));

            Assert.True(result.IsIncomplete);
            Assert.False(result.IsPlayable);
            Assert.Equal(new[] { DeckViolationKind.TotalCount }, KindsOf(result));
        }

        [Fact]
        public void An_Over_Filled_Deck_Is_Illegal_Rather_Than_Incomplete()
        {
            // 32 cards. Requirement 3.9 only excuses being under 30, never over.
            Deck deck = DeckOf(Enumerable.Range(0, 16).Select(i => new DeckEntry("c" + i, 2)));
            Assert.Equal(32, deck.TotalCopies);

            DeckValidationResult result = Validate(deck);

            Assert.False(result.IsLegal);
            Assert.False(result.IsIncomplete);
            Assert.False(result.IsPlayable);
            Assert.Equal(new[] { DeckViolationKind.TotalCount }, KindsOf(result));
        }

        [Fact]
        public void Under_Filled_Plus_Another_Violation_Is_Illegal_Not_Incomplete()
        {
            Deck deck = DeckOf(new[] { new DeckEntry("offclass", 1) });

            DeckValidationResult result = Validate(deck);

            Assert.False(result.IsIncomplete);
            Assert.False(result.IsLegal);
            Assert.Equal(
                new[] { DeckViolationKind.TotalCount, DeckViolationKind.ClassMismatch },
                KindsOf(result).OrderBy(k => k).ToArray());
        }

        [Fact]
        public void A_Repeated_Card_Id_Is_Reported_As_DuplicateOrCopies()
        {
            // 14 x 2 + 1 + 1 = 30 copies, so only the repetition is wrong.
            DeckEntry[] entries = LegalEntries().Take(14)
                .Append(new DeckEntry("c14", 1))
                .Append(new DeckEntry("c14", 1))
                .ToArray();
            Deck deck = DeckOf(entries);
            Assert.Equal(DeckLimits.RequiredTotalCopies, deck.TotalCopies);

            DeckValidationResult result = Validate(deck);

            Assert.False(result.IsLegal);
            Assert.Equal(new[] { DeckViolationKind.DuplicateOrCopies }, KindsOf(result));
            Assert.Equal("c14", Assert.Single(result.Violations).CardId);
        }

        [Fact]
        public void A_Legendary_Held_Twice_Is_Reported_As_LegendaryLimit()
        {
            DeckEntry[] entries = LegalEntries().Take(14)
                .Append(new DeckEntry("legend", 2))
                .ToArray();
            Deck deck = DeckOf(entries);
            Assert.Equal(DeckLimits.RequiredTotalCopies, deck.TotalCopies);

            DeckValidationResult result = Validate(deck);

            Assert.False(result.IsLegal);
            Assert.Equal(new[] { DeckViolationKind.LegendaryLimit }, KindsOf(result));
            Assert.Equal("legend", Assert.Single(result.Violations).CardId);
        }

        [Fact]
        public void A_Legendary_Held_Once_Is_Fine()
        {
            DeckEntry[] entries = LegalEntries().Take(14)
                .Append(new DeckEntry("legend", 1))
                .Append(new DeckEntry("c15", 1))
                .ToArray();

            DeckValidationResult result = Validate(DeckOf(entries));

            Assert.True(result.IsLegal);
        }

        [Fact]
        public void An_Off_Class_Card_Is_Reported_As_ClassMismatch_But_Neutral_Is_Not()
        {
            DeckEntry[] offClass = LegalEntries().Take(14)
                .Append(new DeckEntry("offclass", 2))
                .ToArray();

            DeckValidationResult rejected = Validate(DeckOf(offClass));

            Assert.Equal(new[] { DeckViolationKind.ClassMismatch }, KindsOf(rejected));
            Assert.Equal("offclass", Assert.Single(rejected.Violations).CardId);

            DeckEntry[] withNeutral = LegalEntries().Take(14)
                .Append(new DeckEntry("neutral", 2))
                .ToArray();

            Assert.True(Validate(DeckOf(withNeutral)).IsLegal);
        }

        [Fact]
        public void Owning_Fewer_Copies_Than_The_Entry_Holds_Is_Reported_As_NotOwned()
        {
            CardPool pool = BuildPool();
            // Owns everything except a single copy of c0, which the deck holds twice.
            var owned = pool.Cards.ToDictionary(
                c => c.CardId, c => c.CardId == "c0" ? 1 : 2, StringComparer.Ordinal);

            DeckValidationResult result = Validate(
                DeckOf(LegalEntries()), pool, new Collection(owned));

            Assert.False(result.IsLegal);
            Assert.Equal(new[] { DeckViolationKind.NotOwned }, KindsOf(result));
            Assert.Equal("c0", Assert.Single(result.Violations).CardId);
        }

        [Fact]
        public void Owning_Exactly_As_Many_Copies_As_Held_Satisfies_Ownership()
        {
            CardPool pool = BuildPool();
            var owned = LegalEntries().ToDictionary(
                e => e.CardId, e => e.Copies, StringComparer.Ordinal);

            Assert.True(Validate(DeckOf(LegalEntries()), pool, new Collection(owned)).IsLegal);
        }

        [Fact]
        public void An_Empty_Collection_Makes_Every_Entry_NotOwned()
        {
            DeckValidationResult result = Validate(
                DeckOf(LegalEntries()), BuildPool(), Collection.Empty);

            Assert.Equal(new[] { DeckViolationKind.NotOwned }, KindsOf(result));
            Assert.Equal(15, result.Violations.Count);
            Assert.Equal(
                LegalEntries().Select(e => e.CardId).OrderBy(id => id, StringComparer.Ordinal),
                result.Violations.Select(v => v.CardId).OrderBy(id => id, StringComparer.Ordinal));
        }

        [Fact]
        public void A_Card_Absent_From_The_Pool_Cannot_Satisfy_Class_Or_Ownership()
        {
            DeckEntry[] entries = LegalEntries().Take(14)
                .Append(new DeckEntry("ghost", 2))
                .ToArray();

            DeckValidationResult result = Validate(DeckOf(entries));

            Assert.False(result.IsLegal);
            Assert.Equal(
                new[] { DeckViolationKind.ClassMismatch, DeckViolationKind.NotOwned },
                KindsOf(result));
            Assert.All(result.Violations, v => Assert.Equal("ghost", v.CardId));
        }

        [Fact]
        public void Several_Broken_Constraints_Are_All_Reported_At_Once()
        {
            // Under-filled, plus a legendary twice, plus an off-class card.
            Deck deck = DeckOf(new[]
            {
                new DeckEntry("legend", 2),
                new DeckEntry("offclass", 2),
            });

            DeckValidationResult result = Validate(deck);

            Assert.Equal(
                new[]
                {
                    DeckViolationKind.TotalCount,
                    DeckViolationKind.LegendaryLimit,
                    DeckViolationKind.ClassMismatch,
                }.OrderBy(k => k).ToArray(),
                KindsOf(result));
            Assert.True(result.HasViolation(DeckViolationKind.LegendaryLimit));
            Assert.False(result.HasViolation(DeckViolationKind.NotOwned));
        }

        [Fact]
        public void A_Category_Is_Reported_At_Most_Once_Per_Card()
        {
            // The same off-class card in two entries: one ClassMismatch, one
            // DuplicateOrCopies, not one of each per occurrence.
            Deck deck = DeckOf(new[]
            {
                new DeckEntry("offclass", 1),
                new DeckEntry("offclass", 1),
            });

            DeckValidationResult result = Validate(deck);

            Assert.Single(result.Violations, v => v.Kind == DeckViolationKind.ClassMismatch);
            Assert.Single(result.Violations, v => v.Kind == DeckViolationKind.DuplicateOrCopies);
        }

        [Fact]
        public void Validator_Rejects_Null_Arguments()
        {
            CardPool pool = BuildPool();
            Deck deck = DeckOf(LegalEntries());

            Assert.Throws<ArgumentNullException>(
                () => DeckValidator.Instance.Validate(null!, pool, Collection.Empty));
            Assert.Throws<ArgumentNullException>(
                () => DeckValidator.Instance.Validate(deck, null!, Collection.Empty));
            Assert.Throws<ArgumentNullException>(
                () => DeckValidator.Instance.Validate(deck, pool, null!));
        }

        [Fact]
        public void Result_Factories_Enforce_The_Legal_Incomplete_Illegal_Split()
        {
            DeckValidationResult legal = DeckValidationResult.Legal();
            Assert.True(legal.IsLegal);
            Assert.True(legal.IsPlayable);
            Assert.Empty(legal.Violations);

            var totalCount = new[] { DeckViolation.ForDeck(DeckViolationKind.TotalCount) };
            DeckValidationResult incomplete = DeckValidationResult.Incomplete(totalCount);
            Assert.True(incomplete.IsIncomplete);
            Assert.False(incomplete.IsPlayable);

            // Incomplete means nothing but TotalCount is wrong.
            Assert.Throws<ArgumentException>(() => DeckValidationResult.Incomplete(
                new[] { DeckViolation.ForCard(DeckViolationKind.NotOwned, "a") }));
            Assert.Throws<ArgumentException>(
                () => DeckValidationResult.Incomplete(Array.Empty<DeckViolation>()));
            Assert.Throws<ArgumentException>(
                () => DeckValidationResult.Illegal(Array.Empty<DeckViolation>()));
            Assert.Throws<ArgumentNullException>(() => DeckValidationResult.Illegal(null!));
        }

        [Fact]
        public void Violation_Factories_Keep_Deck_Level_And_Card_Level_Categories_Apart()
        {
            Assert.Null(DeckViolation.ForDeck(DeckViolationKind.TotalCount).CardId);
            Assert.Null(DeckViolation.ForDeck(DeckViolationKind.NameLength).CardId);
            Assert.Equal("a", DeckViolation.ForCard(DeckViolationKind.NotOwned, "a").CardId);

            Assert.Throws<ArgumentException>(
                () => DeckViolation.ForDeck(DeckViolationKind.NotOwned));
            Assert.Throws<ArgumentException>(
                () => DeckViolation.ForCard(DeckViolationKind.TotalCount, "a"));
            Assert.Throws<ArgumentNullException>(
                () => DeckViolation.ForCard(DeckViolationKind.NotOwned, null!));
        }
    }
}
