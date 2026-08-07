namespace MyCard.Core.Cards
{
    /// <summary>
    /// The minimum size the shipped card pool must reach (Requirement 1.10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are floors on the shipped data file, not on a <see cref="CardPool"/> in
    /// general: a pool assembled by a test or by a property-test generator is free to hold
    /// three cards. Nothing in the rules engine may range-check against them.
    /// </para>
    /// <para>
    /// Declared in <c>MyCard.Core</c> rather than next to the build-time check because two
    /// callers must agree on the numbers — the editor validator that fails a player build,
    /// and the example test that asserts the same floors on the real file. An editor-only
    /// assembly is invisible to the test project, so the constants have to live where both
    /// can see them.
    /// </para>
    /// <para>
    /// The per-class floors exist so a class cannot be shipped with too few cards to build
    /// a legal 30-card deck from: at 2 copies per non-Legendary card, 20 class cards plus
    /// the neutral pool leaves real choice rather than one forced list.
    /// </para>
    /// </remarks>
    public static class CardPoolScale
    {
        /// <summary>The fewest definitions the shipped pool may contain.</summary>
        public const int MinTotalCards = 120;

        /// <summary>The fewest <see cref="HeroClass.Neutral"/> definitions.</summary>
        public const int MinNeutralCards = 40;

        /// <summary>
        /// The fewest definitions for each hero class other than
        /// <see cref="HeroClass.Neutral"/>.
        /// </summary>
        public const int MinCardsPerHeroClass = 20;

        /// <summary>
        /// The floor that applies to <paramref name="heroClass"/>:
        /// <see cref="MinNeutralCards"/> for <see cref="HeroClass.Neutral"/>,
        /// <see cref="MinCardsPerHeroClass"/> for a playable class.
        /// </summary>
        public static int MinCardsFor(HeroClass heroClass)
        {
            return heroClass == HeroClass.Neutral ? MinNeutralCards : MinCardsPerHeroClass;
        }
    }
}
