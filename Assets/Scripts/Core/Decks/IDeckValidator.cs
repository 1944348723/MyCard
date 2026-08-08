#nullable enable
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// Decides whether a deck may be saved and whether it may be played
    /// </summary>
    /// <remarks>
    /// The single authority on deck legality: the deck builder consults it before accepting
    /// a card (Requirement 3.6), the account service before saving (Requirement 3.14), the
    /// deck code codec before returning a decoded deck (Requirement 3.12), and the
    /// matchmaking queue before enqueuing (Requirement 9.5). Those surfaces must not each
    /// carry their own copy of the rules, or they will disagree.
    /// </remarks>
    public interface IDeckValidator
    {
        /// <param name="deck">The deck to judge.</param>
        /// <param name="pool">
        /// The pool the deck's card IDs resolve against, supplying rarity and class.
        /// </param>
        /// <param name="collection">The account's holdings, for the ownership check.</param>
        DeckValidationResult Validate(Deck deck, CardPool pool, Collection collection);
    }
}
