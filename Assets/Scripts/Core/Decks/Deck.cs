#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// A player-built deck: a name, a class it belongs to, and up to 30
    /// <see cref="DeckEntry"/> records (Requirement 3.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The constructor enforces only what Requirement 3.1 calls structural — the name
    /// bounds and the entry ceiling. It deliberately does <em>not</em> enforce legality:
    /// Requirement 3.9 asks for a deck of fewer than 30 cards to be saveable as
    /// "incomplete", and the deck builder holds a partially built deck for the whole time
    /// the player is editing it. Legality is therefore a question asked of
    /// <see cref="DeckValidator"/>, not an invariant of this type.
    /// </para>
    /// <para>
    /// Duplicate card IDs are likewise left to the validator, which reports them as
    /// <see cref="DeckViolationKind.DuplicateOrCopies"/> (Requirement 3.2) so that the UI
    /// can name the violated category rather than catch an exception.
    /// </para>
    /// </remarks>
    public sealed class Deck
    {
        private readonly DeckEntry[] _entries;

        /// <param name="name">1..24 characters, not entirely whitespace.</param>
        /// <param name="heroClass">The class the deck belongs to.</param>
        /// <param name="entries">
        /// At most 30 entries. Copied, so later changes to the argument do not leak in.
        /// </param>
        public Deck(string name, HeroClass heroClass, IEnumerable<DeckEntry> entries)
        {
            if (!DeckLimits.IsNameValid(name))
            {
                throw new ArgumentException(
                    "Deck name must be " + DeckLimits.NameMinLength + ".." + DeckLimits.NameMaxLength
                        + " characters and not entirely whitespace.", nameof(name));
            }

            if (!CardLimits.IsDefinedHeroClass(heroClass))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(heroClass), heroClass, "Undefined hero class.");
            }

            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            var buffer = new List<DeckEntry>();
            foreach (DeckEntry entry in entries)
            {
                // default(DeckEntry) skips the entry constructor; refusing it here is what
                // lets the validator assume every entry carries a card ID.
                if (entry.IsUninitialized)
                {
                    throw new ArgumentException(
                        "An entry must be constructed, not default(DeckEntry).", nameof(entries));
                }

                buffer.Add(entry);
            }

            if (buffer.Count > DeckLimits.MaxEntries)
            {
                throw new ArgumentException(
                    "A deck holds at most " + DeckLimits.MaxEntries + " entries.", nameof(entries));
            }

            Name = name;
            Class = heroClass;
            _entries = buffer.ToArray();

            int total = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                total += _entries[i].Copies;
            }

            TotalCopies = total;
        }

        public string Name { get; }
        public HeroClass Class { get; }

        /// <summary>The entries in the order the player arranged them.</summary>
        public IReadOnlyList<DeckEntry> Entries => _entries;

        /// <summary>
        /// The sum of every entry's copies, i.e. how many cards the deck currently holds
        /// (Requirement 3.7).
        /// </summary>
        public int TotalCopies { get; }

        /// <summary>
        /// How many cards may still be added: 30 minus <see cref="TotalCopies"/>
        /// (Requirement 3.7). Negative for an over-filled deck, which the validator reports
        /// as <see cref="DeckViolationKind.TotalCount"/>.
        /// </summary>
        public int RemainingSlots => DeckLimits.RequiredTotalCopies - TotalCopies;

        /// <summary>
        /// The card counts per mana bucket (Requirement 3.7): 9 buckets, index 0..7 for
        /// costs 0..7 and index 8 for everything above 7. Counts copies rather than
        /// entries, so the buckets sum to <see cref="TotalCopies"/>.
        /// </summary>
        /// <remarks>
        /// A deck stores card IDs, not definitions, so the curve needs the pool the deck was
        /// built against.
        /// </remarks>
        /// <exception cref="ArgumentException">
        /// An entry names a card the pool does not hold, leaving its mana cost unknown. The
        /// deck builder only offers cards from the pool, so this means deck and pool have
        /// come apart.
        /// </exception>
        public int[] ComputeManaCurve(CardPool pool)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            var buckets = new int[DeckLimits.ManaCurveBucketCount];
            for (int i = 0; i < _entries.Length; i++)
            {
                DeckEntry entry = _entries[i];
                if (!pool.TryGet(entry.CardId, out CardDefinition? card))
                {
                    throw new ArgumentException(
                        "Card '" + entry.CardId + "' is not in the pool, so its mana cost is unknown.",
                        nameof(pool));
                }

                buckets[DeckLimits.ManaCurveBucketOf(card.ManaCost)] += entry.Copies;
            }

            return buckets;
        }

        /// <summary>
        /// The copies of <paramref name="cardId"/> the deck holds, summed over every entry
        /// naming it (normally at most one).
        /// </summary>
        public int CopiesOf(string cardId)
        {
            if (cardId == null)
            {
                return 0;
            }

            int copies = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (string.Equals(_entries[i].CardId, cardId, StringComparison.Ordinal))
                {
                    copies += _entries[i].Copies;
                }
            }

            return copies;
        }

        /// <summary>Returns a copy of this deck carrying <paramref name="entries"/>.</summary>
        public Deck WithEntries(IEnumerable<DeckEntry> entries)
        {
            return new Deck(Name, Class, entries);
        }

        /// <summary>Returns a copy of this deck carrying <paramref name="name"/>.</summary>
        public Deck WithName(string name)
        {
            return new Deck(name, Class, _entries);
        }

        public override string ToString()
        {
            return Name + " (" + Class + ", " + TotalCopies + "/"
                + DeckLimits.RequiredTotalCopies + ")";
        }
    }
}
