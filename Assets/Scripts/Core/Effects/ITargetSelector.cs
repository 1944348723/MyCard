#nullable enable
using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Match;

namespace MyCard.Core.Effects
{
    /// <summary>
    /// Turns a <see cref="TargetRule"/> plus a <see cref="GameState"/> into the concrete set of
    /// instance IDs a card may be played at (Requirements 7.3, 7.4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The single source of truth for "what may this be aimed at". Three callers ask that
    /// question and all three must get the same answer: the validator, which refuses an action
    /// aimed outside the set (Requirement 7.4); the client, which highlights exactly the legal
    /// targets and nothing else (Requirement 14.5); and the legal action enumerator that the AI
    /// picks from (Requirement 12.2). Any of them reimplementing the rule is how the three drift
    /// apart, so none of them may.
    /// </para>
    /// <para>
    /// An interface rather than a concrete class because task 7.2 owns the full selector, once
    /// effect scripts can declare rules richer than "which side, which kind" — think "a damaged
    /// minion" or "a minion with taunt". This is the seam the validator needs today; the shape of
    /// the question does not change when the answer gets richer.
    /// </para>
    /// </remarks>
    public interface ITargetSelector
    {
        /// <summary>
        /// The instance IDs <paramref name="side"/> may aim a card ruled by
        /// <paramref name="rule"/> at, in a stable order. Empty when the rule takes no target,
        /// and legitimately empty when it requires one but nothing on the board qualifies —
        /// which is playable, not illegal (Requirement 7.5).
        /// </summary>
        IReadOnlyList<int> LegalTargets(GameState state, PlayerSide side, TargetRule rule);

        /// <summary>
        /// Whether <paramref name="targetInstanceId"/> is in
        /// <see cref="LegalTargets(GameState, PlayerSide, TargetRule)"/>.
        /// </summary>
        /// <remarks>
        /// Answers the same question as membership in the enumerated set, so that the validator's
        /// single check and the client's highlighted set cannot disagree.
        /// </remarks>
        bool IsLegalTarget(
            GameState state, PlayerSide side, TargetRule rule, int targetInstanceId);
    }
}
