#nullable enable
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The last stage of <see cref="IRulesEngine.Apply"/>: decides whether the match has ended
    /// and records the outcome (Requirements 8.1, 8.2, 8.3, 8.8).
    /// </summary>
    /// <remarks>
    /// <para>
    /// It owns the whole match's outcome rather than one phase's, which is why a concede is
    /// judged admissible wherever it is submitted — including during the mulligan, where
    /// Requirement 4.12 exempts it — and then resolved here. Requirement 8.3 makes a concede a
    /// loss regardless of whose turn it is, so no phase has grounds to refuse it.
    /// </para>
    /// <para>
    /// It runs on every accepted input, because a match can end without anyone submitting an
    /// action that names the ending: a deathrattle can kill a hero during death settlement.
    /// The judgement happens at most once and never changes afterwards (Requirement 8.8).
    /// Declared here as the seam the engine calls; the judge itself is task 7.5, with
    /// <see cref="PendingOutcomeJudge"/> standing in until then.
    /// </para>
    /// </remarks>
    public interface IOutcomeJudge
    {
        /// <summary>
        /// Evaluates <paramref name="state"/> for a finished match, recording the outcome and
        /// appending the events produced to <paramref name="events"/>.
        /// </summary>
        void Evaluate(GameState state, MatchInput input, List<GameEvent> events);
    }
}
