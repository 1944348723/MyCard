using System;
using System.Collections.Generic;
using System.Text;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// The FNV-1a 32-bit digest over a pool's ordered card IDs, used by
    /// <c>Deck_Code_Codec</c> to detect that a deck code was produced against a different
    /// card pool (<c>PoolMismatch</c>, Requirement 3.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// This digest is embedded in every shared deck code, so its value for a given pool
    /// must never change: it is a persisted format, not an in-memory hash.
    /// <c>string.GetHashCode</c> would be wrong here twice over — it is randomised per
    /// process by default and its algorithm is not contracted across runtimes.
    /// </para>
    /// <para>
    /// IDs are hashed in ascending ordinal order with a <c>\n</c> separator. The separator
    /// matters: plain concatenation would let <c>{"ab", "c"}</c> and <c>{"a", "bc"}</c>
    /// collide, and <c>\n</c> cannot occur inside an ID because each card occupies exactly
    /// one line of the data file. Bytes are UTF-8 so that non-ASCII IDs digest identically
    /// on every platform.
    /// </para>
    /// </remarks>
    public static class PoolFingerprint
    {
        /// <summary>The FNV-1a 32-bit offset basis.</summary>
        public const uint OffsetBasis = 2166136261u;

        /// <summary>The FNV-1a 32-bit prime.</summary>
        public const uint Prime = 16777619u;

        /// <summary>The byte separating consecutive card IDs in the digested stream.</summary>
        public const byte Separator = (byte)'\n';

        /// <summary>The digest of an empty pool: the bare offset basis.</summary>
        public const uint Empty = OffsetBasis;

        /// <summary>
        /// Computes the digest over <paramref name="orderedCardIds"/>, which must already
        /// be in ascending ordinal order — the digest is order-sensitive by construction.
        /// </summary>
        public static uint Compute(IEnumerable<string> orderedCardIds)
        {
            if (orderedCardIds == null)
            {
                throw new ArgumentNullException(nameof(orderedCardIds));
            }

            uint hash = OffsetBasis;
            foreach (string cardId in orderedCardIds)
            {
                if (cardId == null)
                {
                    throw new ArgumentException("A card ID must not be null.", nameof(orderedCardIds));
                }

                byte[] bytes = Encoding.UTF8.GetBytes(cardId);
                for (int i = 0; i < bytes.Length; i++)
                {
                    hash = unchecked((hash ^ bytes[i]) * Prime);
                }

                hash = unchecked((hash ^ Separator) * Prime);
            }

            return hash;
        }

        /// <summary>
        /// Computes the digest over the card IDs of <paramref name="orderedCards"/>, which
        /// must already be in ascending ordinal card-ID order.
        /// </summary>
        public static uint Compute(IReadOnlyList<CardDefinition> orderedCards)
        {
            if (orderedCards == null)
            {
                throw new ArgumentNullException(nameof(orderedCards));
            }

            var ids = new string[orderedCards.Count];
            for (int i = 0; i < orderedCards.Count; i++)
            {
                CardDefinition card = orderedCards[i] ??
                    throw new ArgumentException("A card definition must not be null.", nameof(orderedCards));
                ids[i] = card.CardId;
            }

            return Compute((IEnumerable<string>)ids);
        }
    }
}
