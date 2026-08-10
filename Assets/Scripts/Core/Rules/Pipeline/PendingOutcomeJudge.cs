#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The stand-in <see cref="IOutcomeJudge"/> until task 7.5 implements the real judgement: it
    /// ends nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unlike the other two stand-ins this one is not yet correct for every input the engine
    /// accepts: a concede is admissible during the mulligan phase (Requirement 4.12) and this
    /// judge does not resolve it into the loss Requirement 8.3 calls for. That is deliberate and
    /// belongs to task 7.5 — the alternative would be a second, phase-local copy of the outcome
    /// rules, which is exactly the duplication the judge exists to avoid.
    /// </para>
    /// <para>
    /// The consequence, until 7.5 lands, is that a concede is accepted and changes nothing but
    /// the match clock. It is visibly incomplete rather than silently wrong: no state says the
    /// match ended when it did not.
    /// </para>
    /// </remarks>
    public sealed class PendingOutcomeJudge : IOutcomeJudge
    {
        /// <summary>The shared instance; it holds no state.</summary>
        public static readonly PendingOutcomeJudge Instance = new PendingOutcomeJudge();

        public void Evaluate(GameState state, MatchInput input, List<GameEvent> events)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }
        }
    }
}
