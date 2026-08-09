namespace MyCard.Core.Match
{
    /// <summary>
    /// Identifies one of the two sides of a match. <see cref="First"/> is the side that
    /// won the coin flip and takes turn 1, <see cref="Second"/> is the
    /// side that draws 4 cards plus the mana crystal compensation card.
    /// </summary>
    /// <remarks>
    /// The value denotes turn order, not identity: which account or AI sits behind a side
    /// is the host's business, so the engine can stay a pure function of
    /// (seed, decks, inputs).
    /// </remarks>
    public enum PlayerSide
    {
        First,
        Second
    }
}
