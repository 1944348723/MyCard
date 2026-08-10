#nullable enable
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The second stage of <see cref="IRulesEngine.Apply"/>: performs the state change an input
    /// that has already been judged legal calls for, and appends the events it produced.
    /// </summary>
    /// <remarks>
    /// Runs on the engine's candidate clone, never on the live state, so a failure part way
    /// through cannot leave the match half-changed (Requirement 10.3). It does no validation of
    /// its own and may assume every precondition the validator established — the two are kept
    /// in step by both routing on the same phase and kind.
    /// </remarks>
    public interface IMatchInputMutator
    {
        /// <summary>
        /// Applies <paramref name="input"/> to <paramref name="state"/>, appending events to
        /// <paramref name="events"/> in the order they happened.
        /// </summary>
        void Execute(GameState state, MatchInput input, List<GameEvent> events);
    }
}
