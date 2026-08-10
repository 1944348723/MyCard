#nullable enable

namespace MyCard.Core.Rules
{
    /// <summary>
    /// Why the engine refused a <see cref="MatchInput"/>. An illegal action is ordinary
    /// control flow, not an exception: the engine answers with a reason and leaves the state
    /// untouched field for field (Requirement 10.3).
    /// </summary>
    /// <remarks>
    /// The member set is the contract the host relays to the submitting client, so each value
    /// names the rule that was broken rather than describing a failure in general. Requirement
    /// 10.3 asks the rejection to identify the violated rule, and the client turns it into the
    /// specific prompt Requirements 3.6 and 14.6 call for.
    /// </remarks>
    public enum RejectReason
    {
        /// <summary>No violation: the input is legal.</summary>
        None,

        NotYourTurn,

        /// <summary>
        /// The match has not reached the action phase, so the input is not admissible yet: an
        /// action other than a replacement submission or a concede arriving during the
        /// replacement phase (Requirement 4.12), or a countdown that is not the one this phase
        /// is running.
        /// </summary>
        NotInActionPhase,

        TurnAlreadyEnded,
        MatchFinished,
        InsufficientMana,
        BoardFull,
        HandNotContainCard,
        InvalidBoardIndex,
        InvalidTarget,
        MustAttackTaunt,
        AttackerCannotAttack,
        TargetIsOwn,
        HeroPowerAlreadyUsed,

        /// <summary>
        /// The mulligan selection is not legal: it names a card outside the submitter's hand,
        /// names the mana crystal compensation card, repeats a card, or arrived after the
        /// 30 second countdown had already run out (Requirements 4.6, 4.11).
        /// </summary>
        IllegalMulligan,
        MulliganAlreadySubmitted,
        UnknownInstance,

        /// <summary>
        /// A countdown was reported as reached before <c>GameState.PhaseDeadlineMs</c>. This is a
        /// host defect, not a player mistake: no client can cause it, so it is kept apart from
        /// <see cref="NotInActionPhase"/> rather than folded into it — the phase and the kind of
        /// timer both match, and only the deadline has not arrived.
        /// </summary>
        /// <remarks>
        /// Acting on the report would cut the phase short. For the replacement phase that means
        /// ending before the 30 seconds Requirement 4.6 promises and silently converting a side's
        /// pending submission into "replaced 0 cards". The judgement applies to every
        /// <see cref="TimerKind"/>, not just the replacement countdown: the 75 second turn
        /// countdown (Requirement 5.10) and the disconnect auto-end (Requirement 11.2) reach the
        /// same case when the host reports them early.
        /// <para>
        /// A rejection rather than an exception is deliberate. Unexpected exceptions end the match
        /// abnormally (Requirement 15.8), which is too costly a price for scheduler jitter; a
        /// rejection is recoverable and the host can log it.
        /// </para>
        /// </remarks>
        TimerNotDue
    }
}
