namespace MyCard.Core.Match
{
    /// <summary>
    /// The result of a match, as judged by the engine (Requirements 8.1, 8.2, 8.3).
    /// </summary>
    /// <remarks>
    /// Recorded in absolute terms (which side won) rather than from a receiver's point of
    /// view, because one authoritative state serves both clients; the per-receiver
    /// Win/Lose/Draw of Requirement 8.4 is derived when the settlement payload is built.
    /// </remarks>
    public enum MatchOutcome
    {
        /// <summary>Still running: no outcome has been judged yet.</summary>
        None,

        FirstWins,
        SecondWins,

        /// <summary>Both heroes fell in the same resolution.</summary>
        Draw
    }
}
