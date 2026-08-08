#nullable enable
using System;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The category of a single deck constraint violation.
    /// </summary>
    /// <remarks>
    /// Requirement 3.6 asks the deck builder to name the violated constraint when it refuses
    /// an addition, and Requirement 3.12 asks the same of a rejected deck code import. The
    /// category — not the message — is what those surfaces branch on, so each constraint of
    /// Requirements 3.1 through 3.5 maps onto exactly one member here.
    /// </remarks>
    public enum DeckViolationKind
    {
        /// <summary>
        /// The copies do not sum to 30. Also the sole violation of a deck
        /// that is merely incomplete rather than illegal.
        /// </summary>
        TotalCount = 0,

        /// <summary>
        /// A card ID appears in more than one entry, or an entry holds more than 2 copies
        /// </summary>
        DuplicateOrCopies = 1,

        /// <summary>A Legendary card is held in more than one copy.</summary>
        LegendaryLimit = 2,

        /// <summary>
        /// A card is neither Neutral nor of the deck's class. Also reported
        /// for a card absent from the pool, whose class cannot be established at all.
        /// </summary>
        ClassMismatch = 3,

        /// <summary>
        /// The account owns fewer copies than the entry holds.
        /// </summary>
        NotOwned = 4,

        /// <summary>
        /// The deck name is not 1..24 characters, or is entirely whitespace
        /// </summary>
        NameLength = 5,
    }

    /// <summary>
    /// One constraint a deck violates, together with the card responsible where there is one.
    /// </summary>
    public sealed class DeckViolation
    {
        private DeckViolation(DeckViolationKind kind, string? cardId)
        {
            Kind = kind;
            CardId = cardId;
        }

        public DeckViolationKind Kind { get; }

        /// <summary>
        /// The offending card ID, or null for a deck-level violation
        /// (<see cref="DeckViolationKind.TotalCount"/>,
        /// <see cref="DeckViolationKind.NameLength"/>).
        /// </summary>
        public string? CardId { get; }

        /// <summary>A violation of the deck as a whole, attributable to no single card.</summary>
        public static DeckViolation ForDeck(DeckViolationKind kind)
        {
            if (!IsDeckLevel(kind))
            {
                throw new ArgumentException(
                    kind + " is attributable to a card; use " + nameof(ForCard) + ".", nameof(kind));
            }

            return new DeckViolation(kind, null);
        }

        /// <summary>A violation caused by <paramref name="cardId"/>.</summary>
        public static DeckViolation ForCard(DeckViolationKind kind, string cardId)
        {
            if (cardId == null)
            {
                throw new ArgumentNullException(nameof(cardId));
            }

            if (IsDeckLevel(kind))
            {
                throw new ArgumentException(
                    kind + " is a deck-level category; use " + nameof(ForDeck) + ".", nameof(kind));
            }

            return new DeckViolation(kind, cardId);
        }

        /// <summary>
        /// Whether <paramref name="kind"/> describes the deck as a whole rather than one card.
        /// </summary>
        public static bool IsDeckLevel(DeckViolationKind kind)
        {
            return kind == DeckViolationKind.TotalCount || kind == DeckViolationKind.NameLength;
        }

        public override string ToString()
        {
            return CardId == null ? Kind.ToString() : Kind + " (card '" + CardId + "')";
        }
    }
}
