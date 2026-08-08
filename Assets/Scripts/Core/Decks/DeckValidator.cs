#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The default <see cref="IDeckValidator"/>: checks Requirements 3.1 through 3.5 and
    /// classifies the outcome as legal, incomplete or illegal (Requirement 3.9).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stateless and therefore safe to share; <see cref="Instance"/> exists so callers need
    /// not allocate one per validation.
    /// </para>
    /// <para>
    /// Every constraint is checked against every entry rather than stopping at the first
    /// failure, because Requirement 3.6 asks the UI to name *the* violated categories — a
    /// deck that is both off-class and unowned should say so. Violations are deduplicated by
    /// (category, card), so the reported set of categories is exactly the set of constraints
    /// broken, never a category twice for the same card.
    /// </para>
    /// <para>
    /// The Legendary and ownership checks read the copies of the entry in hand, as
    /// Requirements 3.3 and 3.5 are both worded per entry. Where a card ID repeats, that
    /// repetition is itself reported as
    /// <see cref="DeckViolationKind.DuplicateOrCopies"/>, so no deck slips through by
    /// splitting copies across entries.
    /// </para>
    /// </remarks>
    public sealed class DeckValidator : IDeckValidator
    {
        /// <summary>A shared instance; the validator holds no state.</summary>
        public static readonly DeckValidator Instance = new DeckValidator();

        public DeckValidationResult Validate(Deck deck, CardPool pool, Collection collection)
        {
            if (deck == null)
            {
                throw new ArgumentNullException(nameof(deck));
            }

            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            if (collection == null)
            {
                throw new ArgumentNullException(nameof(collection));
            }

            var violations = new List<DeckViolation>();
            var reported = new HashSet<ViolationKey>();

            // The Deck constructor already enforces the name bounds, so this can only fire
            // for a deck built by other means. Kept because Requirement 3.1 names it as a
            // constraint and the UI validates a typed name before constructing anything.
            if (!DeckLimits.IsNameValid(deck.Name))
            {
                AddDeckViolation(violations, reported, DeckViolationKind.NameLength);
            }

            var seenCardIds = new HashSet<string>(StringComparer.Ordinal);
            IReadOnlyList<DeckEntry> entries = deck.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                DeckEntry entry = entries[i];
                string cardId = entry.CardId;

                if (!seenCardIds.Add(cardId) || !DeckLimits.IsCopiesValid(entry.Copies))
                {
                    AddCardViolation(
                        violations, reported, DeckViolationKind.DuplicateOrCopies, cardId);
                }

                if (pool.TryGet(cardId, out CardDefinition? card))
                {
                    if (card.Rarity == Rarity.Legendary
                        && entry.Copies > DeckLimits.LegendaryMaxCopies)
                    {
                        AddCardViolation(
                            violations, reported, DeckViolationKind.LegendaryLimit, cardId);
                    }

                    if (card.Class != HeroClass.Neutral && card.Class != deck.Class)
                    {
                        AddCardViolation(
                            violations, reported, DeckViolationKind.ClassMismatch, cardId);
                    }
                }
                else
                {
                    // An unresolvable card has no class to compare, so Requirement 3.4
                    // cannot be satisfied. Ownership is still checked below on its own
                    // terms, which for an unknown card reports NotOwned as well.
                    AddCardViolation(violations, reported, DeckViolationKind.ClassMismatch, cardId);
                }

                if (collection.GetCopiesOwned(cardId) < entry.Copies)
                {
                    AddCardViolation(violations, reported, DeckViolationKind.NotOwned, cardId);
                }
            }

            int total = deck.TotalCopies;
            if (total != DeckLimits.RequiredTotalCopies)
            {
                AddDeckViolation(violations, reported, DeckViolationKind.TotalCount);
            }

            if (violations.Count == 0)
            {
                return DeckValidationResult.Legal();
            }

            // Incomplete is the narrow case of Requirement 3.9: under-filled and otherwise
            // sound. An over-filled deck, or an under-filled one that breaks another rule,
            // is plain illegal.
            bool onlyTotalCount = violations.Count == 1
                && violations[0].Kind == DeckViolationKind.TotalCount;
            if (onlyTotalCount && total < DeckLimits.RequiredTotalCopies)
            {
                return DeckValidationResult.Incomplete(violations);
            }

            return DeckValidationResult.Illegal(violations);
        }

        private static void AddDeckViolation(
            List<DeckViolation> violations, HashSet<ViolationKey> reported, DeckViolationKind kind)
        {
            if (reported.Add(new ViolationKey(kind, null)))
            {
                violations.Add(DeckViolation.ForDeck(kind));
            }
        }

        private static void AddCardViolation(
            List<DeckViolation> violations,
            HashSet<ViolationKey> reported,
            DeckViolationKind kind,
            string cardId)
        {
            if (reported.Add(new ViolationKey(kind, cardId)))
            {
                violations.Add(DeckViolation.ForCard(kind, cardId));
            }
        }

        /// <summary>Identity of a violation for deduplication: its category and card.</summary>
        private readonly struct ViolationKey : IEquatable<ViolationKey>
        {
            private readonly DeckViolationKind _kind;
            private readonly string? _cardId;

            internal ViolationKey(DeckViolationKind kind, string? cardId)
            {
                _kind = kind;
                _cardId = cardId;
            }

            public bool Equals(ViolationKey other)
            {
                return _kind == other._kind
                    && string.Equals(_cardId, other._cardId, StringComparison.Ordinal);
            }

            public override bool Equals(object? obj)
            {
                return obj is ViolationKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                int hash = _cardId == null ? 0 : StringComparer.Ordinal.GetHashCode(_cardId);
                return unchecked((hash * 397) ^ (int)_kind);
            }
        }
    }
}
