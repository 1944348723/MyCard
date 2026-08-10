#nullable enable
using System;
using MyCard.Core.Effects;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The engine's one validator: routes an input by what it is and what phase the match is in,
    /// and answers with the rule it breaks or <see cref="RejectReason.None"/> when it is legal.
    /// </summary>
    public sealed class MatchInputValidator : IMatchInputValidator
    {
        /// <summary>The shared instance, using the default target selector.</summary>
        public static readonly MatchInputValidator Instance = new MatchInputValidator();

        private readonly ITargetSelector _targetSelector;

        public MatchInputValidator()
            : this(TargetSelector.Instance)
        {
        }

        /// <summary>
        /// A validator judging target legality through <paramref name="targetSelector"/>, for
        /// task 7.2 to substitute the full selector and for tests that need to observe the
        /// target check in isolation.
        /// </summary>
        public MatchInputValidator(ITargetSelector targetSelector)
        {
            _targetSelector = targetSelector ?? throw new ArgumentNullException(nameof(targetSelector));
        }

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
                    return ValidateDuringActionPhase(state, input, _targetSelector);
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
        /// settled here; the rest is <see cref="ActionPhaseRules"/>'.
        /// </summary>
        /// <remarks>
        /// The stale cases are answered here rather than in the action phase rules because they
        /// are the mulligan's own rules seen from the other side of the phase boundary: a
        /// submission is bounded to the countdown (Requirement 4.6) and the phase ends exactly
        /// once (Requirement 4.8), so both are illegal replacements rather than illegal plays.
        /// </remarks>
        private static RejectReason ValidateDuringActionPhase(
            GameState state, MatchInput input, ITargetSelector targetSelector)
        {
            if (input.Action != null && input.Action.Kind == ActionKind.SubmitMulligan)
            {
                return RejectReason.IllegalMulligan;
            }

            if (input.Timer != null && input.Timer.Kind == TimerKind.MulliganDeadline)
            {
                return RejectReason.IllegalMulligan;
            }

            return ActionPhaseRules.Validate(state, input, targetSelector);
        }
    }
}
