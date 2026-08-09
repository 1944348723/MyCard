#nullable enable
using MyCard.Core.Cards;

namespace MyCard.Core.Match
{
    /// <summary>
    /// The cards the rules engine mints itself rather than reading out of a
    /// <see cref="CardPool"/>. Today that is only the mana crystal compensation card
    /// (Requirement 4.5).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The compensation card is deliberately not part of the card pool. It is never
    /// collectible, never deck-buildable and never drawn (Requirement 4.5 hands it to the
    /// second player without touching the draw pile), so putting it in the pool would give
    /// it a deck code ordinal and a slot in the collection screen it has no business having,
    /// and would shift every other card's ordinal the moment it was added or removed.
    /// </para>
    /// <para>
    /// A <see cref="CardInstance"/> of it is recognised by <see cref="CardInstance.IsCoin"/>
    /// rather than by comparing card IDs, so the mulligan rules (Requirement 4.11) never
    /// depend on the string below.
    /// </para>
    /// </remarks>
    public static class MatchCards
    {
        /// <summary>The card ID carried by the mana crystal compensation card.</summary>
        public const string CoinCardId = "neutral_the_coin";

        /// <summary>
        /// The compensation card costs 0 mana to play.
        /// </summary>
        public const int CoinManaCost = 0;

        /// <summary>
        /// The effect script the compensation card resolves through: it grants 1 point of
        /// bonus mana without raising the crystal cap.
        /// </summary>
        public const string CoinEffectScriptRef = "spell.neutral.the_coin";

        /// <summary>
        /// The definition of the compensation card, for hosts that need its name, cost and
        /// text in order to display it. The rules engine itself only needs
        /// <see cref="CoinCardId"/>.
        /// </summary>
        public static CardDefinition CoinDefinition()
        {
            return new CardDefinition(
                CoinCardId,
                "幸运币",
                "使你的当前可用法力值增加 1。",
                CoinManaCost,
                CardType.Spell,
                Rarity.Basic,
                HeroClass.Neutral,
                CoinEffectScriptRef);
        }
    }
}
