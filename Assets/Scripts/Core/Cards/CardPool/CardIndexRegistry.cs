using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// The bijection between a card ID and its ordinal in the pool's sorted view, derived
    /// from <see cref="CardPool.Cards"/>.
    /// </summary>
    /// <remarks>
    /// Deck codes store ordinals rather than card IDs: encoding the IDs directly would blow
    /// past the 256-character ceiling of Requirement 3.10, whereas ordinal deltas keep a
    /// 30-entry deck near 130 characters. Because the mapping is positional, it is only
    /// meaningful together with the pool that produced it — hence
    /// <see cref="Fingerprint"/>, which the codec compares before trusting any ordinal and
    /// otherwise reports <c>PoolMismatch</c> (Requirement 3.12). An ordinal outside the
    /// pool becomes <c>UnknownCardOrdinal</c>.
    /// </remarks>
    public sealed class CardIndexRegistry
    {
        /// <summary>The number of ordinals, i.e. valid ordinals are 0..<c>Count</c>-1.</summary>
        public int Count => _pool.Count;
        public uint Fingerprint => _pool.Fingerprint;

        private readonly CardPool _pool;

        internal CardIndexRegistry(CardPool pool)
        {
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
        }

        public IEnumerable<string> OrderedCardIds
        {
            get
            {
                IReadOnlyList<CardDefinition> cards = _pool.Cards;
                for (int i = 0; i < cards.Count; i++)
                {
                    yield return cards[i].CardId;
                }
            }
        }

        /// <summary>The ordinal of <paramref name="cardId"/>.</summary>
        /// <exception cref="ArgumentException">The pool has no such card.</exception>
        public int OrdinalOf(string cardId)
        {
            int ordinal = _pool.OrdinalOf(cardId);
            if (ordinal < 0)
            {
                throw new ArgumentException("Card '" + cardId + "' is not in the pool.", nameof(cardId));
            }

            return ordinal;
        }

        public bool TryGetOrdinal(string cardId, out int ordinal)
        {
            ordinal = _pool.OrdinalOf(cardId);
            return ordinal >= 0;
        }

        /// <summary>The card ID at <paramref name="ordinal"/>.</summary>
        public string CardIdOf(int ordinal)
        {
            return _pool.GetByOrdinal(ordinal).CardId;
        }

        /// <summary>
        /// Resolves an ordinal that came off the wire. Returns false rather than throwing
        /// so the codec can map it onto <c>UnknownCardOrdinal</c> (Requirement 3.12).
        /// </summary>
        public bool TryGetCardId(int ordinal, [MaybeNullWhen(false)] out string cardId)
        {
            if (ordinal < 0 || ordinal >= _pool.Count)
            {
                cardId = default!;
                return false;
            }

            cardId = _pool.Cards[ordinal].CardId;
            return true;
        }

        public bool TryGetCard(int ordinal, [MaybeNullWhen(false)] out CardDefinition card)
        {
            if (ordinal < 0 || ordinal >= _pool.Count)
            {
                card = default!;
                return false;
            }

            card = _pool.Cards[ordinal];
            return true;
        }
    }
}
