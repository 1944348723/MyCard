#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// 账号拥有的卡牌。不可变
    /// </summary>
    public sealed class Collection
    {
        /// <summary>An account that owns nothing.</summary>
        public static readonly Collection Empty =
            new Collection(Array.Empty<KeyValuePair<string, int>>());

        private readonly Dictionary<string, int> _copiesById;
        private readonly string[] _ownedCardIds;

        /// <param name="copiesById">
        /// Card ID to copies owned. Copied, so later changes to the argument do not leak in.
        /// </param>
        /// <exception cref="ArgumentException">
        /// A card ID repeats or is null, or a copy count is negative.
        /// </exception>
        public Collection(IEnumerable<KeyValuePair<string, int>> copiesById)
        {
            if (copiesById == null)
            {
                throw new ArgumentNullException(nameof(copiesById));
            }

            _copiesById = new Dictionary<string, int>(StringComparer.Ordinal);
            var owned = new List<string>();

            foreach (KeyValuePair<string, int> pair in copiesById)
            {
                if (pair.Key == null)
                {
                    throw new ArgumentException("A card ID must not be null.", nameof(copiesById));
                }

                if (pair.Value < 0)
                {
                    throw new ArgumentException(
                        "Copies owned of '" + pair.Key + "' must not be negative.", nameof(copiesById));
                }

                if (_copiesById.ContainsKey(pair.Key))
                {
                    throw new ArgumentException(
                        "Duplicate card ID '" + pair.Key + "'.", nameof(copiesById));
                }

                _copiesById.Add(pair.Key, pair.Value);
                if (pair.Value > 0)
                {
                    owned.Add(pair.Key);
                }
            }

            // Ordinal order so that persistence and event payloads stay byte-stable.
            owned.Sort(StringComparer.Ordinal);
            _ownedCardIds = owned.ToArray();
        }

        /// <summary>
        /// The IDs of the cards owned in at least one copy, in ascending ordinal order.
        /// </summary>
        public IReadOnlyList<string> CardIds => _ownedCardIds;

        /// <summary>How many distinct cards are owned in at least one copy.</summary>
        public int OwnedKindCount => _ownedCardIds.Length;

        /// <summary>
        /// The copies of <paramref name="cardId"/> owned, or 0 when the account owns none.
        /// </summary>
        public int GetCopiesOwned(string? cardId)
        {
            if (cardId == null)
            {
                return 0;
            }

            return _copiesById.TryGetValue(cardId, out int copies) ? copies : 0;
        }

        /// <summary>Whether at least one copy of <paramref name="cardId"/> is owned.</summary>
        public bool Owns(string? cardId)
        {
            return GetCopiesOwned(cardId) > 0;
        }

        /// <summary>
        /// The collection an account starts with: two copies of every Basic card in
        /// <paramref name="pool"/> (Requirement 2.1).
        /// </summary>
        public static Collection InitialFor(CardPool pool)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            var starting = new List<KeyValuePair<string, int>>();
            IReadOnlyList<CardDefinition> cards = pool.Cards;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Rarity == Rarity.Basic)
                {
                    starting.Add(new KeyValuePair<string, int>(
                        cards[i].CardId, DeckLimits.MaxCopiesPerEntry));
                }
            }

            return new Collection(starting);
        }

        public override string ToString()
        {
            return "Collection (" + OwnedKindCount + " kinds owned)";
        }
    }
}
