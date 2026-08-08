#nullable enable
using System;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// One record of a <see cref="Deck"/>: a <c>Card_Definition</c> ID together with how
    /// many copies of it the deck holds (Requirement 3.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The copy count is 1 or 2 by construction, so "3 copies of one card" is
    /// unrepresentable rather than merely invalid. The remaining copy rules are contextual
    /// and belong to <see cref="DeckValidator"/> instead: the Legendary limit needs the
    /// card's rarity (Requirement 3.3) and the ownership check needs the account's
    /// <see cref="Collection"/> (Requirement 3.5), neither of which an entry knows about.
    /// </para>
    /// <para>
    /// Being a struct, <c>default(DeckEntry)</c> bypasses the constructor and carries a
    /// null <see cref="CardId"/> with zero copies. <see cref="Deck"/> rejects such an entry
    /// on the way in, which is what lets the validator treat every entry it sees as
    /// well-formed.
    /// </para>
    /// </remarks>
    public readonly struct DeckEntry : IEquatable<DeckEntry>
    {
        /// <param name="cardId">A card ID of the length <c>Card_Definition</c> permits.</param>
        /// <param name="copies">1 or 2 (Requirement 3.1).</param>
        public DeckEntry(string cardId, int copies)
        {
            if (!CardLimits.IsCardIdLengthValid(cardId))
            {
                throw new ArgumentException(
                    "Card ID must be " + CardLimits.CardIdMinLength + ".." + CardLimits.CardIdMaxLength
                        + " characters.", nameof(cardId));
            }

            if (!DeckLimits.IsCopiesValid(copies))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(copies), copies,
                    "Copies must be " + DeckLimits.MinCopiesPerEntry + ".."
                        + DeckLimits.MaxCopiesPerEntry + ".");
            }

            CardId = cardId;
            Copies = copies;
        }

        public string CardId { get; }

        /// <summary>How many copies of <see cref="CardId"/> the deck holds: 1 or 2.</summary>
        public int Copies { get; }

        /// <summary>
        /// Whether this is <c>default(DeckEntry)</c> rather than a constructed entry.
        /// </summary>
        public bool IsUninitialized => CardId == null;

        /// <summary>Returns a copy of this entry carrying <paramref name="copies"/>.</summary>
        public DeckEntry WithCopies(int copies)
        {
            if (CardId == null)
            {
                throw new InvalidOperationException("An uninitialized entry has no card ID.");
            }

            return new DeckEntry(CardId, copies);
        }

        public bool Equals(DeckEntry other)
        {
            return Copies == other.Copies
                && string.Equals(CardId, other.CardId, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj)
        {
            return obj is DeckEntry other && Equals(other);
        }

        public override int GetHashCode()
        {
            int hash = CardId == null ? 0 : StringComparer.Ordinal.GetHashCode(CardId);
            return unchecked((hash * 397) ^ Copies);
        }

        public static bool operator ==(DeckEntry left, DeckEntry right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(DeckEntry left, DeckEntry right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return (CardId ?? "<none>") + " x" + Copies;
        }
    }
}
