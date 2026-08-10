#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The replacement (mulligan) phase of Requirements 4.6 through 4.12: opening the 30 second
    /// countdown, judging and executing a replacement submission, treating a countdown that
    /// ran out as "replaced 0 cards", and ending the phase into turn 1 of the first player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are rules, not a pipeline: they judge and they change, and they never decide when
    /// they are consulted or swap a state in. <see cref="RulesEngine"/> owns the state and the
    /// order of the stages, and its validator and mutator route an input here when the match is
    /// in this phase. That is why nothing in this class takes a state by reference — the state
    /// swap is the engine's private field assignment, so a rejected submission leaves the hand,
    /// the draw pile and the random stream exactly as they were (Requirements 4.11, 10.3).
    /// </para>
    /// <para>
    /// The split mirrors the engine's stages. <see cref="ValidateSubmission"/> only reads, so the
    /// legal action enumerator and the AI can ask "would this be accepted?" without applying
    /// anything, and both answers come from one body of rules rather than two that could
    /// disagree. <see cref="Execute"/> only changes, and may assume everything the validator
    /// established.
    /// </para>
    /// <para>
    /// Nothing here reads a clock. The countdown is a comparison between the timestamp the host
    /// stamped on the input and <c>GameState.PhaseDeadlineMs</c>, and the countdown reaching its
    /// end arrives as a <see cref="TimerExpiry"/> input like any other. The reshuffle draws from
    /// the state's own <c>MatchRandom</c>, so the same seed and inputs replay field for field
    /// (Requirement 4.9).
    /// </para>
    /// </remarks>
    public static class MulliganRules
    {
        /// <summary>
        /// Opens the replacement phase over a freshly dealt state: both sides pending, turn count
        /// 0, and the 30 second countdown running from the current match clock (Requirement 4.6).
        /// </summary>
        /// <remarks>
        /// Called by <see cref="RulesEngine.CreateMatch(MatchSetup)"/> once the opening draw is
        /// done, which is when Requirement 4.6 starts the countdown. The engine composes the two
        /// steps so that this class and <see cref="MatchFactory"/> stay independent of each other.
        /// </remarks>
        public static void Begin(GameState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            state.Phase = MatchPhase.Mulligan;
            state.TurnNumber = 0;
            state.PhaseDeadlineMs = state.MatchClockMs + MatchLimits.MulliganDurationMs;
            state.First.MulliganSubmitted = false;
            state.Second.MulliganSubmitted = false;
        }

        /// <summary>
        /// Judges a replacement submission against Requirement 4.11, answering
        /// <see cref="RejectReason.None"/> when it is legal: it must arrive within the countdown,
        /// the side must not already have an effective submission, and the selection must name
        /// only distinct cards that are in that side's own hand and are not the compensation card.
        /// </summary>
        /// <remarks>
        /// Pure: <paramref name="state"/> is only read. The caller has already established that
        /// the match is in this phase and that <paramref name="action"/> is a
        /// <see cref="ActionKind.SubmitMulligan"/>.
        /// </remarks>
        public static RejectReason ValidateSubmission(
            GameState state, long matchClockMs, PlayerAction action)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (matchClockMs >= state.PhaseDeadlineMs)
            {
                return RejectReason.IllegalMulligan;
            }

            PlayerState player = state.PlayerOf(action.Side);
            if (player.MulliganSubmitted)
            {
                return RejectReason.MulliganAlreadySubmitted;
            }

            IReadOnlyList<int> ids = action.MulliganInstanceIds;

            for (int i = 0; i < ids.Count; i++)
            {
                int instanceId = ids[i];

                for (int j = 0; j < i; j++)
                {
                    if (ids[j] == instanceId)
                    {
                        return RejectReason.IllegalMulligan;
                    }
                }

                CardInstance? card = state.FindInstance(instanceId);
                if (card == null)
                {
                    return RejectReason.UnknownInstance;
                }

                if (card.Owner != action.Side || card.Zone != ZoneKind.Hand || card.IsCoin)
                {
                    return RejectReason.IllegalMulligan;
                }
            }

            return RejectReason.None;
        }

        /// <summary>
        /// Performs the change <paramref name="input"/> calls for, on a state the engine has
        /// cloned and whose input the validator has already accepted.
        /// </summary>
        /// <remarks>
        /// Routes on the same two cases the validator admitted during this phase: a replacement
        /// submission, and the phase's own countdown. Anything else reaching here is a concede,
        /// which changes nothing — it is admissible during the phase (Requirement 4.12) but
        /// resolved by the outcome judge, which owns Requirement 8.3 for the whole match.
        /// </remarks>
        public static void Execute(GameState state, MatchInput input, List<GameEvent> events)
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

            if (input.Timer != null && input.Timer.Kind == TimerKind.MulliganDeadline)
            {
                ExecuteDeadline(state, events);
                return;
            }

            if (input.Action != null && input.Action.Kind == ActionKind.SubmitMulligan)
            {
                ExecuteSubmission(state, input.Action, events);
            }
        }

        /// <summary>
        /// The cards <paramref name="side"/> may name in a submission: the cards it drew at the
        /// start of the match, excluding the mana crystal compensation card (Requirement 4.6).
        /// </summary>
        /// <remarks>
        /// Read off the hand rather than remembered from the opening draw, because during this
        /// phase the hand <em>is</em> the opening draw: no card enters or leaves it except
        /// through a replacement, which swaps a card for another equally eligible one.
        /// </remarks>
        public static IReadOnlyList<int> EligibleInstanceIds(GameState state, PlayerSide side)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            List<CardInstance> hand = state.PlayerOf(side).Hand;
            var ids = new List<int>(hand.Count);
            for (int i = 0; i < hand.Count; i++)
            {
                CardInstance card = hand[i];
                if (!card.IsCoin)
                {
                    ids.Add(card.InstanceId);
                }
            }

            return ids;
        }

        /// <summary>
        /// Whether both sides now have an effective submission, which is one of the two ways
        /// Requirement 4.8 ends the phase.
        /// </summary>
        public static bool BothSidesSubmitted(GameState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return state.First.MulliganSubmitted && state.Second.MulliganSubmitted;
        }

        /// <summary>
        /// Executes an accepted submission (Requirement 4.10): the chosen cards go back into the
        /// draw pile, the pile is reshuffled, and the same number of cards is drawn from its
        /// top, leaving the hand the size it was.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The order matters and is the requirement's: return, then shuffle, then draw. Shuffling
        /// before the returns went in would keep a replaced card out of reach, and drawing before
        /// the shuffle would deal the old top of the pile.
        /// </para>
        /// <para>
        /// The returns are taken by descending hand index, so the cards that stay keep their
        /// relative order and the resulting state does not depend on the order the client happened
        /// to list its selection in. Two submissions naming the same set of cards therefore
        /// produce equal states, which a replay of a reordered log needs (Requirement 4.9).
        /// </para>
        /// </remarks>
        private static void ExecuteSubmission(
            GameState state, PlayerAction action, List<GameEvent> events)
        {
            PlayerState player = state.PlayerOf(action.Side);
            IReadOnlyList<int> ids = action.MulliganInstanceIds;

            var indices = new List<int>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                indices.Add(IndexInHand(player, ids[i]));
            }

            indices.Sort();

            // 从手牌移到抽牌区
            for (int i = indices.Count - 1; i >= 0; i--)
            {
                CardInstance card = player.Hand[indices[i]];
                player.Hand.RemoveAt(indices[i]);
                card.Zone = ZoneKind.DrawPile;
                card.ZoneEntrySeq = state.AllocateZoneEntrySeq();
                player.DrawPile.Add(card);
            }

            // Reshuffled on every accepted submission, including one that named no cards:
            // Requirement 4.10 ties the reshuffle to the submission being accepted, not to the
            // selection being non-empty.
            state.Random.Shuffle(player.DrawPile);

            // 抽牌
            for (int i = 0; i < ids.Count; i++)
            {
                CardInstance drawn = player.DrawPile[0];
                player.DrawPile.RemoveAt(0);
                drawn.Zone = ZoneKind.Hand;
                drawn.ZoneEntrySeq = state.AllocateZoneEntrySeq();
                player.Hand.Add(drawn);
            }

            player.MulliganSubmitted = true;
            events.Add(new GameEvent(
                GameEventKind.MulliganResolved,
                action.ActionSeq,
                new MulliganResolvedPayload(action.Side, ids.Count)));

            if (BothSidesSubmitted(state))
            {
                EndPhase(state);
            }
        }
        
        private static void ExecuteDeadline(GameState state, List<GameEvent> events)
        {
            for (int s = 0; s < 2; s++)
            {
                PlayerSide side = s == 0 ? PlayerSide.First : PlayerSide.Second;
                PlayerState player = state.PlayerOf(side);
                if (player.MulliganSubmitted)
                {
                    continue;
                }

                player.MulliganSubmitted = true;
                events.Add(new GameEvent(
                    GameEventKind.MulliganResolved,
                    GameEvent.NoCausingAction,
                    new MulliganResolvedPayload(side, replacedCount: 0)));
            }

            EndPhase(state);
        }

        /// <summary>
        /// Ends the replacement phase: the turn goes to the first player and the turn count
        /// becomes 1 (Requirement 4.8).
        /// </summary>
        /// <remarks>
        /// The phase deadline is cleared rather than set to the action phase's 75 seconds.
        /// Requirement 5.10 starts that countdown from the moment the turn start steps of
        /// Requirements 5.1 to 5.3 have all completed, and those steps have not run yet — the
        /// turn loop performs them and sets the deadline then (task 6.3). Leaving the mulligan's
        /// deadline in place instead would leave turn 1 already expired.
        /// </remarks>
        private static void EndPhase(GameState state)
        {
            state.Phase = MatchPhase.Action;
            state.CurrentTurn = PlayerSide.First;
            state.TurnNumber = 1;
            state.PhaseDeadlineMs = 0L;
        }

        private static int IndexInHand(PlayerState player, int instanceId)
        {
            List<CardInstance> hand = player.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    return i;
                }
            }

            // Unreachable: validation already established every named card is in this hand.
            throw new InvalidOperationException(
                "Instance " + instanceId + " is not in " + player.Side + "'s hand.");
        }
    }
}
