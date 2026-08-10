#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using MyCard.Core.Cards;

namespace MyCard.Core.Match
{
    public sealed class MatchCardCatalog : ICardCatalog
    {
        /// <summary>
        /// A catalog over no pool at all, holding only the engine-minted cards.
        /// </summary>
        /// <remarks>
        /// The default a <see cref="GameState"/> assembled without a pool carries. Good enough
        /// for the state-level tests that write zones directly and never ask for a definition;
        /// a state that has to be judged by the rules is built through
        /// <see cref="MyCard.Core.Rules.MatchFactory"/>, which always supplies the real pool.
        /// </remarks>
        public static readonly MatchCardCatalog Empty = new MatchCardCatalog(CardPool.Empty);

        /// <summary>The pool the decks of this match were built from.</summary>
        public CardPool Pool { get; }

        private readonly CardDefinition _coin;

        public MatchCardCatalog(CardPool pool)
        {
            Pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _coin = MatchCards.CoinDefinition();
        }

        public bool TryGet(string cardId, [MaybeNullWhen(false)] out CardDefinition definition)
        {
            if (string.Equals(cardId, MatchCards.CoinCardId, StringComparison.Ordinal))
            {
                definition = _coin;
                return true;
            }

            return Pool.TryGet(cardId, out definition);
        }
    }

    public static class CardCatalogExtensions
    {
        /// <summary>
        /// The definition of <paramref name="cardId"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// 封装TryGet，找不到就抛异常
        /// </exception>
        public static CardDefinition Require(this ICardCatalog catalog, string cardId)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (!catalog.TryGet(cardId, out CardDefinition? definition))
            {
                throw new InvalidOperationException(
                    "Card '" + cardId + "' is in the match but not in its catalog, so no rule "
                        + "can read its cost or its target rule.");
            }

            return definition;
        }
    }
}
