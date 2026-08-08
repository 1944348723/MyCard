#nullable enable
using System;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The structural bounds a <see cref="Deck"/> is built and validated against
    /// (Requirements 3.1, 3.2, 3.3, 3.7).
    /// </summary>
    /// <remarks>
    /// Declared once here so that the <see cref="Deck"/> constructor, the
    /// <see cref="DeckValidator"/>, the deck code codec and the property-test generators
    /// all range-check against the same numbers. Requirement 3.6 asks the UI to name the
    /// violated constraint category, which only stays truthful if the builder and the
    /// validator cannot drift apart.
    /// </remarks>
    public static class DeckLimits
    {
        public const int NameMinLength = 1;
        public const int NameMaxLength = 24;

        /// <summary>A deck holds at most 30 entries (Requirement 3.1).</summary>
        public const int MaxEntries = 30;

        /// <summary>
        /// A legal deck's copies sum to exactly this (Requirement 3.2); an incomplete deck
        /// sums to less (Requirement 3.9).
        /// </summary>
        public const int RequiredTotalCopies = 30;

        public const int MinCopiesPerEntry = 1;
        public const int MaxCopiesPerEntry = 2;

        /// <summary>A Legendary card is limited to exactly one copy (Requirement 3.3).</summary>
        public const int LegendaryMaxCopies = 1;

        /// <summary>
        /// The mana curve has 9 buckets: costs 0..7 each get their own, and everything
        /// above 7 shares the last one (Requirement 3.7).
        /// </summary>
        public const int ManaCurveBucketCount = 9;

        /// <summary>The lowest mana cost that falls into the shared "7+" bucket.</summary>
        public const int ManaCurveTopBucketFloor = 8;

        /// <summary>
        /// Whether <paramref name="name"/> is a usable deck name: 1..24 characters and not
        /// made up entirely of whitespace (Requirement 3.1).
        /// </summary>
        public static bool IsNameValid(string? name)
        {
            return name != null
                && name.Length >= NameMinLength
                && name.Length <= NameMaxLength
                && !string.IsNullOrWhiteSpace(name);
        }

        /// <summary>Whether <paramref name="copies"/> is 1 or 2 (Requirement 3.1).</summary>
        public static bool IsCopiesValid(int copies)
        {
            return copies >= MinCopiesPerEntry && copies <= MaxCopiesPerEntry;
        }

        /// <summary>
        /// The copy ceiling for <paramref name="rarity"/>: 1 for Legendary, 2 otherwise
        /// (Requirements 3.2, 3.3).
        /// </summary>
        public static int MaxCopiesFor(Rarity rarity)
        {
            return rarity == Rarity.Legendary ? LegendaryMaxCopies : MaxCopiesPerEntry;
        }

        /// <summary>
        /// The mana curve bucket <paramref name="manaCost"/> belongs to: its own index for
        /// 0..7, and <see cref="ManaCurveBucketCount"/>-1 for anything above 7.
        /// </summary>
        public static int ManaCurveBucketOf(int manaCost)
        {
            if (manaCost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(manaCost), manaCost, "A mana cost is never negative.");
            }

            return manaCost >= ManaCurveTopBucketFloor ? ManaCurveBucketCount - 1 : manaCost;
        }
    }
}
