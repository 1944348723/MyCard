using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// An immutable set of <see cref="CardDefinition"/> with unique card IDs, exposed as a
    /// view ordered by <see cref="CardDefinition.CardId"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ordering is ordinal, never culture-aware. Two consequences depend on it: the
    /// ordinals in <see cref="IndexRegistry"/> that deck codes are written against, and
    /// <see cref="Fingerprint"/> itself. A culture-sensitive comparison would reorder the
    /// pool on a different locale and silently invalidate every shared deck code.
    /// </para>
    /// <para>
    /// The sorted view is also what <c>Card_Serializer</c> writes out — Requirement 1.8
    /// asks for ascending <c>cardId</c> order — so serialization needs no sort of its own.
    /// </para>
    /// </remarks>
    public sealed class CardPool
    {
        /// <summary>
        /// The pool a <c>CardPoolStore</c> exposes before any successful load
        /// </summary>
        public static readonly CardPool Empty = new(Array.Empty<CardDefinition>());
        
        /// <summary>The cards in ascending ordinal <see cref="CardDefinition.CardId"/> order.</summary>
        public IReadOnlyList<CardDefinition> Cards => _sorted;

        public int Count => _sorted.Length;

        /// <summary>
        /// The FNV-1a 32-bit digest over the ordered card IDs, carried in every deck code
        /// so that a code minted against another pool is rejected as <c>PoolMismatch</c>
        /// </summary>
        public uint Fingerprint { get; }

        /// <summary>
        /// The ordinal mapping deck codes are encoded against, derived from the sorted
        /// view. It holds no state of its own beyond this pool, so it is built up front.
        /// </summary>
        public CardIndexRegistry IndexRegistry { get; }

        private readonly CardDefinition[] _sorted;
        // card id -> index of sorted
        private readonly Dictionary<string, int> _ordinalsById;

        /// <summary>
        /// Builds a pool from <paramref name="cards"/> in any order; the pool sorts them by card id.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// A card ID repeats. The parser detects duplicates first and reports every
        /// occurrence line; this check is the structural backstop that
        /// keeps a pool with ambiguous ordinals unrepresentable.
        /// </exception>
        public CardPool(IEnumerable<CardDefinition> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            var buffer = new List<CardDefinition>();
            foreach (CardDefinition card in cards)
            {
                if (card == null)
                {
                    throw new ArgumentException("A card definition must not be null.", nameof(cards));
                }

                buffer.Add(card);
            }

            buffer.Sort(CompareByCardId);

            _sorted = buffer.ToArray();
            _ordinalsById = new Dictionary<string, int>(_sorted.Length, StringComparer.Ordinal);
            for (int i = 0; i < _sorted.Length; i++)
            {
                string cardId = _sorted[i].CardId;
                if (_ordinalsById.ContainsKey(cardId))
                {
                    throw new ArgumentException("Duplicate card ID '" + cardId + "'.", nameof(cards));
                }

                _ordinalsById.Add(cardId, i);
            }

            Fingerprint = PoolFingerprint.Compute(_sorted);
            IndexRegistry = new CardIndexRegistry(this);
        }

        public bool Contains(string cardId)
        {
            return cardId != null && _ordinalsById.ContainsKey(cardId);
        }

        public bool TryGet(string cardId, [MaybeNullWhen(false)] out CardDefinition card)
        {
            if (cardId != null && _ordinalsById.TryGetValue(cardId, out int ordinal))
            {
                card = _sorted[ordinal];
                return true;
            }

            card = default!;
            return false;
        }

        /// <summary>The card with <paramref name="cardId"/>.</summary>
        /// <exception cref="ArgumentException">The pool has no such card.</exception>
        public CardDefinition GetById(string cardId)
        {
            int ordinal = OrdinalOf(cardId);
            if (ordinal < 0)
            {
                throw new ArgumentException("Card '" + cardId + "' is not in the pool.", nameof(cardId));
            }

            return _sorted[ordinal];
        }

        /// <summary>The card at <paramref name="ordinal"/> in the sorted view.</summary>
        public CardDefinition GetByOrdinal(int ordinal)
        {
            if (ordinal < 0 || ordinal >= _sorted.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ordinal), ordinal, "The ordinal is outside the pool.");
            }

            return _sorted[ordinal];
        }

        /// <summary>
        /// The ordinal of <paramref name="cardId"/> in the sorted view, or -1 when absent.
        /// </summary>
        public int OrdinalOf(string cardId)
        {
            if (cardId == null)
            {
                return -1;
            }

            return _ordinalsById.TryGetValue(cardId, out int ordinal) ? ordinal : -1;
        }

        private static int CompareByCardId(CardDefinition left, CardDefinition right)
        {
            return string.CompareOrdinal(left.CardId, right.CardId);
        }
    }
}
