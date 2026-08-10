#nullable enable
using System;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The engine's one validator: routes an input by what it is and what phase the match is in,
    /// and answers with the rule it breaks or <see cref="RejectReason.None"/> when it is legal.
    /// </summary>
    public sealed class MatchInputValidator : IMatchInputValidator
    {
        public static readonly MatchInputValidator Instance = new MatchInputValidator();

        public RejectReason Validate(GameState state, MatchInput input)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (state.Phase == MatchPhase.Finished)
            {
                return RejectReason.MatchFinished;
            }

            // Mulligan和Action阶段都可以认输
            if (input.Action != null && input.Action.Kind == ActionKind.Concede)
            {
                return RejectReason.None;
            }

            switch (state.Phase)
            {
                case MatchPhase.Mulligan:
                    return ValidateDuringMulligan(state, input);
                case MatchPhase.Action:
                    return ValidateDuringActionPhase(state, input);
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(state), state.Phase, "Undefined match phase.");
            }
        }

        private static RejectReason ValidateDuringMulligan(GameState state, MatchInput input)
        {
            // 1.TimerExpiry
            if (input.Timer != null)
            {
                if (input.Timer.Kind != TimerKind.MulliganDeadline)
                {
                    return RejectReason.NotInActionPhase;
                }

                return input.MatchClockMs >= state.PhaseDeadlineMs
                    ? RejectReason.None
                    : RejectReason.TimerNotDue;
            }

            // 2.PlayerAction
            PlayerAction action = input.Action!;
            if (action.Kind != ActionKind.SubmitMulligan)
            {
                // Mulligan阶段只能SubmitMulligan和Concede，而Concede提前校验了，不会到这里
                return RejectReason.NotInActionPhase;
            }

            return MulliganRules.ValidateSubmission(state, input.MatchClockMs, action);
        }

        /// <summary>
        /// Judges an input arriving during the action phase. Stale replacement-phase inputs are
        /// settled here; everything else is task 6.2's.
        /// </summary>
        /// <remarks>
        /// The stale cases are answered here rather than left to 6.2 because they are the
        /// mulligan's own rules seen from the other side of the phase boundary: a submission is
        /// bounded to the countdown (Requirement 4.6) and the phase ends exactly once
        /// (Requirement 4.8), so both are illegal replacements rather than illegal plays.
        /// </remarks>
        private static RejectReason ValidateDuringActionPhase(GameState state, MatchInput input)
        {
            if (input.Action != null && input.Action.Kind == ActionKind.SubmitMulligan)
            {
                return RejectReason.IllegalMulligan;
            }

            if (input.Timer != null && input.Timer.Kind == TimerKind.MulliganDeadline)
            {
                return RejectReason.IllegalMulligan;
            }

            // Seam for task 6.2, which owns the action phase validator: current turn, the 75
            // second deadline, mana, board capacity, target legality, taunt priority, attacker
            // eligibility and hero power use (Requirements 5.7, 5.8, 5.14, 6.2, 6.8, 6.9, 6.13,
            // 6.14, 6.15, 7.3, 7.4).
            //
            // Deliberately a throw rather than a reason or a fall-through to None. Answering
            // None would approve an unjudged action, which is the failure mode this one-entry-
            // point validator exists to prevent; answering some existing reason would report a
            // rule that was not the one at issue. Neither can be reached from a state the
            // engine builds today, since the action phase is only entered when the mulligan ends
            // and no action-phase input is admissible before task 6.2 defines its rules.
            throw new NotImplementedException(
                "The action phase validator is task 6.2; " + input + " cannot be judged yet.");
        }
    }
}
