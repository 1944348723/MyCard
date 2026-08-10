#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Effects;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// Judges an input arriving during the action phase: whether it comes from the side whose
    /// turn it is, whether the turn is still running, and whether the specific play, attack or
    /// hero power use is legal.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read-only throughout. It answers with the rule an input breaks and changes nothing, which
    /// is what lets the legal action enumerator and the AI ask "would this be accepted?" without
    /// applying anything (task 6.6), and what makes "a rejected input leaves the state unchanged"
    /// structural rather than something each branch has to remember (Requirement 10.3). The
    /// matching changes belong to tasks 6.3 through 6.5.
    /// </para>
    /// <para>
    /// The checks run general to specific: the match, then the turn, then the clock, then the
    /// particular action. The order is observable, because it decides which reason a doubly
    /// illegal input is refused for, and the requirements themselves are layered the same way —
    /// Requirement 5.8 refuses an action from the wrong side without ever reaching its cost, and
    /// Requirement 5.14 refuses one that arrived after the turn ended without reaching its
    /// target. A client that submitted a stale action gets told the turn ended, not that its
    /// target was wrong.
    /// </para>
    /// <para>
    /// Nothing here reads a clock. The turn countdown is a comparison between the timestamp the
    /// host stamped on the input and <see cref="GameState.PhaseDeadlineMs"/>, so a match replays
    /// its timeouts from the log (Requirements 4.9, 15.6).
    /// </para>
    /// </remarks>
    public static class ActionPhaseRules
    {
        /// <summary>
        /// The rule <paramref name="input"/> breaks, or <see cref="RejectReason.None"/> when it
        /// is legal.
        /// </summary>
        /// <remarks>
        /// The caller has already established that the match is in the action phase and is not
        /// finished, and that the input is not a concede (admissible everywhere, Requirement 8.3)
        /// nor a stale mulligan input.
        /// </remarks>
        public static RejectReason Validate(
            GameState state, MatchInput input, ITargetSelector targetSelector)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (targetSelector == null)
            {
                throw new ArgumentNullException(nameof(targetSelector));
            }

            if (input.Timer != null)
            {
                return ValidateTimer(state, input.MatchClockMs, input.Timer);
            }

            return ValidateAction(state, input.MatchClockMs, input.Action!, targetSelector);
        }

        /// <summary>
        /// Judges a countdown reported as reached during the action phase: the 75 second turn
        /// countdown (Requirement 5.10) or the automatic end of a disconnected side's turn
        /// (Requirement 11.2).
        /// </summary>
        /// <remarks>
        /// Both are refused as <see cref="RejectReason.TimerNotDue"/> when they cannot be acted
        /// on, because both can only be reported by the host and neither is something a player
        /// can cause — see the remarks on that member.
        /// </remarks>
        private static RejectReason ValidateTimer(
            GameState state, long matchClockMs, TimerExpiry timer)
        {
            switch (timer.Kind)
            {
                case TimerKind.TurnDeadline:
                    // A countdown belongs to the turn that is running. One reported for the side
                    // that is waiting is stale — its turn ended, and with it its countdown.
                    if (timer.Side.HasValue && timer.Side.Value != state.CurrentTurn)
                    {
                        return RejectReason.TimerNotDue;
                    }

                    return IsTurnDeadlineReached(state, matchClockMs)
                        ? RejectReason.None
                        : RejectReason.TimerNotDue;

                case TimerKind.DisconnectedTurnAutoEnd:
                    // Requirement 11.2 ends the turn of a side that is both disconnected and the
                    // current turn holder. For anyone else there is no such countdown to reach.
                    if (!timer.Side.HasValue
                        || timer.Side.Value != state.CurrentTurn
                        || !state.CurrentPlayer.IsDisconnected)
                    {
                        return RejectReason.TimerNotDue;
                    }

                    return RejectReason.None;

                case TimerKind.MulliganDeadline:
                    // Settled by the caller before reaching here: during the action phase this is
                    // a stale replacement-phase input.
                    return RejectReason.IllegalMulligan;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(timer), timer.Kind, "Undefined timer kind.");
            }
        }

        private static RejectReason ValidateAction(
            GameState state,
            long matchClockMs,
            PlayerAction action,
            ITargetSelector targetSelector)
        {
            // Requirement 5.8 for playing, attacking and using a hero power; Requirement 5.14
            // covers ending the turn, which only the side holding it can do either.
            if (action.Side != state.CurrentTurn)
            {
                return RejectReason.NotYourTurn;
            }

            // Requirement 5.14: an action that arrived after the turn's countdown had run out is
            // refused, whatever else is right about it.
            if (IsTurnDeadlineReached(state, matchClockMs))
            {
                return RejectReason.TurnAlreadyEnded;
            }

            switch (action.Kind)
            {
                case ActionKind.PlayCard:
                    return ValidatePlayCard(state, action, targetSelector);
                case ActionKind.MinionAttack:
                    return ValidateAttack(state, action);
                case ActionKind.UseHeroPower:
                    return ValidateHeroPower(state, action, targetSelector);
                case ActionKind.EndTurn:
                    // Nothing further to establish: the side holds the turn and the turn is still
                    // running, which is all Requirement 5.9 asks of it.
                    return RejectReason.None;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(action), action.Kind,
                        "Undefined action kind for the action phase.");
            }
        }

        /// <summary>
        /// Judges playing a card from hand: the card must be in the submitter's hand, affordable
        /// (Requirement 5.7), placeable if it is a minion (Requirements 6.2, 6.13) and aimed
        /// legally if it takes a target (Requirements 7.3, 7.4).
        /// </summary>
        /// <remarks>
        /// Cost is checked before placement and before the target, which is what Requirement 5.7
        /// describes: it refuses the action for insufficient mana without reference to anything
        /// else about it. Requirements 6.2 and 6.13 then both insist no mana is deducted when they
        /// refuse — trivially satisfied here, since this stage deducts nothing at all.
        /// </remarks>
        private static RejectReason ValidatePlayCard(
            GameState state, PlayerAction action, ITargetSelector targetSelector)
        {
            PlayerState player = state.PlayerOf(action.Side);

            if (!action.SourceInstanceId.HasValue)
            {
                return RejectReason.UnknownInstance;
            }

            int sourceId = action.SourceInstanceId.Value;
            CardInstance? card = state.FindInstance(sourceId);
            if (card == null)
            {
                return RejectReason.UnknownInstance;
            }

            // One reason covers both "someone else's card" and "your card, but not in your hand":
            // in either case the submitter does not hold it.
            if (card.Owner != action.Side || card.Zone != ZoneKind.Hand)
            {
                return RejectReason.HandNotContainCard;
            }

            CardDefinition definition = state.Catalog.Require(card.CardId);

            // Requirement 5.7. Bonus mana counts: it is spendable, it just lives outside the
            // crystal budget so that Requirement 7.13's cap stays stateable.
            if (player.SpendableMana < definition.ManaCost)
            {
                return RejectReason.InsufficientMana;
            }

            if (definition.Type == CardType.Minion)
            {
                RejectReason placement = ValidateMinionPlacement(player, action);
                if (placement != RejectReason.None)
                {
                    return placement;
                }
            }

            return ValidateTarget(state, action, definition.TargetRule, targetSelector);
        }

        /// <summary>
        /// Judges where a minion would go: the board must have room (Requirement 6.2) and the
        /// index must be within 0..board count (Requirement 6.13).
        /// </summary>
        /// <remarks>
        /// The upper bound is the count itself, not count - 1: the index says which gap the minion
        /// is inserted into, so with 3 minions on the board index 3 means "to the right of them
        /// all", which is a legal placement.
        /// <para>
        /// A full board is reported as <see cref="RejectReason.BoardFull"/> even when the index is
        /// also out of range, because that is the reason the play cannot happen at all — no index
        /// would have made it legal.
        /// </para>
        /// </remarks>
        private static RejectReason ValidateMinionPlacement(PlayerState player, PlayerAction action)
        {
            if (player.Board.Count >= MatchLimits.MaxBoardMinions)
            {
                return RejectReason.BoardFull;
            }

            if (!action.BoardIndex.HasValue)
            {
                return RejectReason.InvalidBoardIndex;
            }

            int index = action.BoardIndex.Value;
            if (index < 0 || index > player.Board.Count)
            {
                return RejectReason.InvalidBoardIndex;
            }

            return RejectReason.None;
        }

        /// <summary>
        /// Judges a minion's attack: the attacker must be the submitter's own minion on the board
        /// and able to attack (Requirement 6.9), the target must be an enemy entity in play
        /// (Requirement 6.14), and a taunt on the defending board must be respected
        /// (Requirement 6.8).
        /// </summary>
        /// <remarks>
        /// Taunt is checked last. An attack aimed at the attacker's own side is refused as
        /// <see cref="RejectReason.TargetIsOwn"/> rather than for ignoring a taunt, because the
        /// taunt rule is about which of the <em>defender's</em> units may be attacked and does not
        /// arise until the target is on the defending side at all.
        /// </remarks>
        private static RejectReason ValidateAttack(GameState state, PlayerAction action)
        {
            if (!action.SourceInstanceId.HasValue || !action.TargetInstanceId.HasValue)
            {
                return RejectReason.UnknownInstance;
            }

            int attackerId = action.SourceInstanceId.Value;

            // A hero cannot be an attacker: only a minion attacks (Requirement 6.6), and weapons
            // are out of scope for this action kind.
            if (MatchLimits.IsHeroInstanceId(attackerId))
            {
                return RejectReason.AttackerCannotAttack;
            }

            CardInstance? attacker = state.FindInstance(attackerId);
            if (attacker == null)
            {
                return RejectReason.UnknownInstance;
            }

            // Someone else's minion, or one that is not in play, cannot be sent to attack.
            if (attacker.Owner != action.Side || attacker.Zone != ZoneKind.Board)
            {
                return RejectReason.AttackerCannotAttack;
            }

            // Requirement 6.9, all three clauses.
            if (attacker.CurrentAttack <= 0
                || !attacker.CanAttack
                || attacker.AttacksThisTurn >= 1)
            {
                return RejectReason.AttackerCannotAttack;
            }

            int targetId = action.TargetInstanceId.Value;
            PlayerSide defendingSide = MatchLimits.Opponent(action.Side);

            HeroState? targetHero = state.FindHero(targetId);
            if (targetHero != null)
            {
                // Requirement 6.14: the attacker's own hero is not a target.
                if (targetHero.Owner == action.Side)
                {
                    return RejectReason.TargetIsOwn;
                }

                return HasTaunt(state, defendingSide)
                    ? RejectReason.MustAttackTaunt
                    : RejectReason.None;
            }

            CardInstance? targetMinion = state.FindInstance(targetId);
            if (targetMinion == null)
            {
                return RejectReason.UnknownInstance;
            }

            // Requirement 6.14: the attacker's own minions are not targets.
            if (targetMinion.Owner == action.Side)
            {
                return RejectReason.TargetIsOwn;
            }

            // An enemy card that is not on the board is not in play, so it is not attackable.
            if (targetMinion.Zone != ZoneKind.Board)
            {
                return RejectReason.InvalidTarget;
            }

            // Requirement 6.8: with a taunt on the defending board, only a taunt may be attacked.
            if (!targetMinion.HasStatus(StatusFlags.Taunt) && HasTaunt(state, defendingSide))
            {
                return RejectReason.MustAttackTaunt;
            }

            return RejectReason.None;
        }

        /// <summary>
        /// Judges using the hero power: at most once per turn (Requirement 6.15), affordable
        /// (Requirement 5.7), and aimed legally if it takes a target (Requirements 7.3, 7.4).
        /// </summary>
        /// <remarks>
        /// The once-per-turn check comes before the cost. Requirement 6.15 refuses a second use
        /// outright — no amount of mana makes it legal — so that is the more fundamental reason,
        /// and it is the one the client needs in order to grey the button out rather than
        /// suggesting the player wait for mana.
        /// </remarks>
        private static RejectReason ValidateHeroPower(
            GameState state, PlayerAction action, ITargetSelector targetSelector)
        {
            PlayerState player = state.PlayerOf(action.Side);

            if (player.HeroPowerUsesThisTurn >= 1)
            {
                return RejectReason.HeroPowerAlreadyUsed;
            }

            CardDefinition definition = state.Catalog.Require(player.Hero.HeroPowerCardId);

            if (player.SpendableMana < definition.ManaCost)
            {
                return RejectReason.InsufficientMana;
            }

            return ValidateTarget(state, action, definition.TargetRule, targetSelector);
        }

        /// <summary>
        /// Judges the target of a play or a hero power use against
        /// <paramref name="rule"/> (Requirements 7.3, 7.4).
        /// </summary>
        /// <remarks>
        /// Three cases, and the third is the one worth spelling out.
        /// <list type="bullet">
        /// <item>
        /// A card that takes no target must carry none. A target on it would mean the client and
        /// the engine disagree about what the card does, and silently ignoring it would hide that.
        /// </item>
        /// <item>
        /// A card that takes one and carries one is checked against the selector — the same set
        /// the client highlighted from (Requirement 14.5), so the two cannot disagree.
        /// </item>
        /// <item>
        /// A card that takes one and carries none is legal exactly when the legal set is empty.
        /// Requirement 7.5 makes such a card playable for its untargeted effects, so refusing it
        /// would strand a card in hand that the rules say may be played; and a client that omitted
        /// the target while a legal one existed is refused, since a targeted effect would
        /// otherwise be skipped without the rules ever allowing it.
        /// </item>
        /// </list>
        /// </remarks>
        private static RejectReason ValidateTarget(
            GameState state,
            PlayerAction action,
            TargetRule rule,
            ITargetSelector targetSelector)
        {
            if (!rule.RequiresTarget)
            {
                return action.TargetInstanceId.HasValue
                    ? RejectReason.InvalidTarget
                    : RejectReason.None;
            }

            if (!action.TargetInstanceId.HasValue)
            {
                IReadOnlyList<int> legal = targetSelector.LegalTargets(state, action.Side, rule);
                return legal.Count == 0 ? RejectReason.None : RejectReason.InvalidTarget;
            }

            int targetId = action.TargetInstanceId.Value;

            // An ID that names nothing at all is reported apart from one that names something
            // ineligible: the first is a malformed submission, the second a rule violation.
            if (state.FindHero(targetId) == null && state.FindInstance(targetId) == null)
            {
                return RejectReason.UnknownInstance;
            }

            if (!targetSelector.IsLegalTarget(state, action.Side, rule, targetId))
            {
                return RejectReason.InvalidTarget;
            }

            return RejectReason.None;
        }

        /// <summary>
        /// Whether the turn's countdown has been reached at <paramref name="matchClockMs"/>.
        /// </summary>
        /// <remarks>
        /// A deadline of 0 or below means no countdown is running yet, and nothing has expired.
        /// That is the state the replacement phase hands over in: it ends into turn 1 without
        /// setting a turn deadline, because Requirement 5.10 starts the 75 seconds only once the
        /// turn start steps of Requirements 5.1 to 5.3 have completed, and the turn loop (task
        /// 6.3) performs those and sets the deadline then. Treating 0 as "already expired" would
        /// refuse every action of turn 1 as <see cref="RejectReason.TurnAlreadyEnded"/>.
        /// </remarks>
        private static bool IsTurnDeadlineReached(GameState state, long matchClockMs)
        {
            return state.PhaseDeadlineMs > 0L && matchClockMs >= state.PhaseDeadlineMs;
        }

        /// <summary>
        /// Whether <paramref name="side"/> has at least one taunt minion on its board
        /// (Requirement 6.8).
        /// </summary>
        private static bool HasTaunt(GameState state, PlayerSide side)
        {
            List<CardInstance> board = state.PlayerOf(side).Board;
            for (int i = 0; i < board.Count; i++)
            {
                if (board[i].HasStatus(StatusFlags.Taunt))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
