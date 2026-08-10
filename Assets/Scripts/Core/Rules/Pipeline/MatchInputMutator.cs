#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The engine's one mutator: performs the change an already-judged-legal input calls for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It routes on the same phase and kind as <see cref="MatchInputValidator"/> and in the same
    /// order, which is what keeps the pair in step: every branch here has a counterpart there
    /// that established its preconditions, so nothing needs re-checking and nothing can be
    /// changed that was not approved.
    /// </para>
    /// <para>
    /// A concede changes nothing here. It is admissible everywhere (Requirements 4.12, 8.3) and
    /// resolved by the outcome judge, which runs later in the same pipeline and owns
    /// Requirement 8.3 for the whole match.
    /// </para>
    /// </remarks>
    public sealed class MatchInputMutator : IMatchInputMutator
    {
        public static readonly MatchInputMutator Instance = new MatchInputMutator();

        public void Execute(GameState state, MatchInput input, List<GameEvent> events)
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

            // 认输不在这处理
            if (input.Action != null && input.Action.Kind == ActionKind.Concede)
            {
                return;
            }

            if (state.Phase == MatchPhase.Mulligan)
            {
                MulliganRules.Execute(state, input, events);
                return;
            }

            // Assert(state.Phase == MatchPhase.Action)

            // Seam for tasks 6.3 (turn loop), 6.4 (draw, fatigue, burn) and 6.5 (minion
            // placement and attack resolution). Unreachable today: the validator judges no
            // action-phase input legal yet except a concede, which returned above, so nothing
            // gets this far.
            throw new NotImplementedException(
                "Action phase mutation is tasks 6.3 to 6.5; " + input + " cannot be applied yet.");
        }
    }
}
