using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Events;
using MyCard.Core.Match;
using MyCard.Core.Rules;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the replacement phase as the engine drives it (tasks 5.3 and 6.1),
    /// covering Requirements 4.6, 4.7, 4.8, 4.10, 4.11, 4.12 and 10.3.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Everything goes through <see cref="RulesEngine.Apply"/> rather than calling
    /// <see cref="MulliganRules"/> directly, because the behaviour under test is the engine's:
    /// the phase rules judge and change, but it is the engine that clones, runs the pipeline and
    /// swaps the state in, and "a rejection leaves the state unchanged" is a claim about that
    /// swap (Requirement 10.3).
    /// </para>
    /// <para>
    /// Every match comes out of <see cref="RulesEngine.CreateMatch(MatchSetup)"/> rather than
    /// being hand-assembled: the mulligan rules read the opening hand to decide what is eligible
    /// (Requirement 4.6), so a fixture that invented a hand would be testing the fixture's idea
    /// of an opening rather than the one the engine produces.
    /// </para>
    /// </remarks>
    public class MulliganRulesTests
    {
        private const long BeforeDeadline = 5_000L;

        private static RulesEngine Engine(ulong seed = 20240617UL)
        {
            return RulesEngine.StartMatch(MatchSetups.Setup(seed));
        }

        /// <summary>The instance IDs in <paramref name="side"/>'s hand, coin included.</summary>
        private static List<int> HandIds(GameState state, PlayerSide side)
        {
            return state.PlayerOf(side).Hand.Select(c => c.InstanceId).ToList();
        }

        /// <summary>The hand plus draw pile instance IDs, sorted — the multiset 4.10 conserves.</summary>
        private static List<int> HandAndPileIds(GameState state, PlayerSide side)
        {
            PlayerState player = state.PlayerOf(side);
            return player.Hand.Concat(player.DrawPile)
                .Select(c => c.InstanceId).OrderBy(id => id).ToList();
        }

        private static IReadOnlyList<int> Eligible(RulesEngine engine, PlayerSide side)
        {
            return MulliganRules.EligibleInstanceIds(engine.State, side);
        }

        private static ApplyResult Submit(
            RulesEngine engine, PlayerSide side, long clockMs, params int[] instanceIds)
        {
            return engine.Apply(
                MatchInput.OfAction(clockMs, PlayerAction.SubmitMulligan(side, 1, instanceIds)));
        }

        private static ApplyResult Deadline(RulesEngine engine, long clockMs)
        {
            return engine.Apply(MatchInput.OfTimer(clockMs, TimerExpiry.MulliganDeadline()));
        }

        /// <summary>
        /// Asserts <paramref name="input"/> is refused for <paramref name="expected"/>, produces
        /// no events, and leaves the state equal field for field (Requirements 4.11, 10.3).
        /// </summary>
        private static void AssertRejectedAndUnchanged(
            RulesEngine engine, MatchInput input, RejectReason expected)
        {
            GameState before = engine.State.Clone();
            GameState live = engine.State;

            ApplyResult result = engine.Apply(input);

            Assert.False(result.Accepted);
            Assert.Equal(expected, result.Reason);
            Assert.Empty(result.Events);

            // The engine never swapped its state, and the state it holds was never touched.
            Assert.Same(live, engine.State);
            Assert.True(before.StructuralEquals(engine.State));
        }

        [Fact]
        public void A_New_Match_Starts_A_30_Second_Countdown_With_No_Submissions()
        {
            GameState state = Engine().State;

            Assert.Equal(MatchPhase.Mulligan, state.Phase);
            Assert.Equal(0, state.TurnNumber);
            Assert.Equal(0L, state.MatchClockMs);
            Assert.Equal(30_000L, MatchLimits.MulliganDurationMs);
            Assert.Equal(MatchLimits.MulliganDurationMs, state.PhaseDeadlineMs);
            Assert.False(state.First.MulliganSubmitted);
            Assert.False(state.Second.MulliganSubmitted);
            Assert.False(MulliganRules.BothSidesSubmitted(state));
        }

        [Fact]
        public void Eligible_Cards_Are_The_Opening_Draw_Without_The_Compensation_Card()
        {
            RulesEngine engine = Engine();
            GameState state = engine.State;

            // The first player drew 3 and holds no coin; the second drew 4 and holds one
            // (Requirements 4.4, 4.5), which Requirement 4.6 excludes from the selection.
            Assert.Equal(3, Eligible(engine, PlayerSide.First).Count);

            IReadOnlyList<int> secondEligible = Eligible(engine, PlayerSide.Second);
            Assert.Equal(4, secondEligible.Count);
            Assert.Equal(5, state.Second.Hand.Count);

            int coinId = state.Second.Hand.Single(c => c.IsCoin).InstanceId;
            Assert.DoesNotContain(coinId, secondEligible);
        }

        [Fact]
        public void A_Legal_Submission_Keeps_The_Hand_Size_And_Conserves_The_Card_Multiset()
        {
            RulesEngine engine = Engine();
            GameState before = engine.State.Clone();

            List<int> replaced = Eligible(engine, PlayerSide.First).Take(2).ToList();

            ApplyResult result = Submit(engine, PlayerSide.First, BeforeDeadline, replaced.ToArray());

            Assert.True(result.Accepted);
            Assert.Equal(RejectReason.None, result.Reason);

            GameState state = engine.State;

            // Requirement 4.10: the hand is the size it was, and hand plus draw pile still hold
            // exactly the same instances.
            Assert.Equal(before.First.Hand.Count, state.First.Hand.Count);
            Assert.Equal(before.First.DrawPile.Count, state.First.DrawPile.Count);
            Assert.Equal(
                HandAndPileIds(before, PlayerSide.First), HandAndPileIds(state, PlayerSide.First));

            // The replaced cards left the hand for the draw pile.
            foreach (int id in replaced)
            {
                CardInstance card = state.FindInstance(id)!;
                Assert.Equal(ZoneKind.DrawPile, card.Zone);
                Assert.Contains(card, state.First.DrawPile);
            }

            Assert.True(state.First.MulliganSubmitted);
            Assert.False(state.Second.MulliganSubmitted);
            Assert.True(StateInvariants.Check(state));

            // The opponent was not touched.
            Assert.True(before.Second.FieldsEqual(state.Second));
        }

        [Fact]
        public void Replacing_Every_Drawn_Card_Is_Legal_And_Can_Return_A_Card_Just_Put_Back()
        {
            RulesEngine engine = Engine();
            GameState before = engine.State.Clone();

            int[] all = Eligible(engine, PlayerSide.First).ToArray();
            Assert.Equal(3, all.Length);

            Assert.True(Submit(engine, PlayerSide.First, BeforeDeadline, all).Accepted);

            GameState state = engine.State;
            Assert.Equal(3, state.First.Hand.Count);
            Assert.Equal(
                HandAndPileIds(before, PlayerSide.First), HandAndPileIds(state, PlayerSide.First));

            // Return-then-shuffle-then-draw means a returned card is back in the pool it is
            // drawn from, so the new hand may legitimately contain one of the replaced cards.
            // What must not happen is a card being in two places, or vanishing.
            Assert.Equal(30, state.First.Hand.Count + state.First.DrawPile.Count);
            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void Submitting_Zero_Cards_Is_An_Effective_Submission_That_Keeps_The_Hand()
        {
            RulesEngine engine = Engine();
            List<int> handBefore = HandIds(engine.State, PlayerSide.First);

            ApplyResult result = Submit(engine, PlayerSide.First, BeforeDeadline);

            Assert.True(result.Accepted);
            Assert.Equal(handBefore, HandIds(engine.State, PlayerSide.First));
            Assert.True(engine.State.First.MulliganSubmitted);
        }

        [Fact]
        public void A_Card_Outside_The_Submitters_Hand_Is_Refused()
        {
            RulesEngine engine = Engine();

            // The opponent's card.
            int opponentCard = Eligible(engine, PlayerSide.Second)[0];
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline,
                    PlayerAction.SubmitMulligan(PlayerSide.First, 1, opponentCard)),
                RejectReason.IllegalMulligan);

            // One of the submitter's own cards, but still in its draw pile.
            int ownPileCard = engine.State.First.DrawPile[0].InstanceId;
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline, PlayerAction.SubmitMulligan(PlayerSide.First, 1, ownPileCard)),
                RejectReason.IllegalMulligan);
        }

        [Fact]
        public void The_Compensation_Card_Cannot_Be_Replaced()
        {
            RulesEngine engine = Engine();
            int coinId = engine.State.Second.Hand.Single(c => c.IsCoin).InstanceId;

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline, PlayerAction.SubmitMulligan(PlayerSide.Second, 1, coinId)),
                RejectReason.IllegalMulligan);
        }

        [Fact]
        public void A_Repeated_Card_In_One_Submission_Is_Refused()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.First)[0];

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline, PlayerAction.SubmitMulligan(PlayerSide.First, 1, card, card)),
                RejectReason.IllegalMulligan);
        }

        [Fact]
        public void A_Second_Submission_From_The_Same_Side_Is_Refused()
        {
            RulesEngine engine = Engine();
            int first = Eligible(engine, PlayerSide.First)[0];

            Assert.True(Submit(engine, PlayerSide.First, BeforeDeadline, first).Accepted);

            int stillHeld = Eligible(engine, PlayerSide.First)[0];
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline + 1L,
                    PlayerAction.SubmitMulligan(PlayerSide.First, 2, stillHeld)),
                RejectReason.MulliganAlreadySubmitted);
        }

        [Fact]
        public void An_Instance_Id_No_Card_Carries_Is_Refused_As_Unknown()
        {
            RulesEngine engine = Engine();

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline,
                    PlayerAction.SubmitMulligan(
                        PlayerSide.First, 1, engine.State.NextInstanceId + 99)),
                RejectReason.UnknownInstance);
        }

        [Fact]
        public void Both_Sides_Submitting_Ends_The_Phase_At_Turn_One_Of_The_First_Player()
        {
            RulesEngine engine = Engine();

            int firstCard = Eligible(engine, PlayerSide.First)[0];
            Assert.True(Submit(engine, PlayerSide.First, BeforeDeadline, firstCard).Accepted);

            // Still in the mulligan phase: only one side has submitted.
            Assert.Equal(MatchPhase.Mulligan, engine.State.Phase);
            Assert.Equal(0, engine.State.TurnNumber);

            int secondCard = Eligible(engine, PlayerSide.Second)[0];
            Assert.True(Submit(engine, PlayerSide.Second, BeforeDeadline + 1L, secondCard).Accepted);

            // Requirement 4.8: whichever comes first ends the phase; here it is both submissions,
            // well before the countdown.
            GameState state = engine.State;
            Assert.Equal(MatchPhase.Action, state.Phase);
            Assert.Equal(PlayerSide.First, state.CurrentTurn);
            Assert.Equal(1, state.TurnNumber);
            Assert.True(MulliganRules.BothSidesSubmitted(state));
            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void The_Countdown_Running_Out_Replaces_Nothing_And_Ends_The_Phase()
        {
            RulesEngine engine = Engine();
            List<int> firstHand = HandIds(engine.State, PlayerSide.First);
            List<int> secondHand = HandIds(engine.State, PlayerSide.Second);

            ApplyResult result = Deadline(engine, MatchLimits.MulliganDurationMs);

            Assert.True(result.Accepted);

            GameState state = engine.State;

            // Requirement 4.7: neither side submitted, so both keep their hands exactly.
            Assert.Equal(firstHand, HandIds(state, PlayerSide.First));
            Assert.Equal(secondHand, HandIds(state, PlayerSide.Second));

            Assert.Equal(MatchPhase.Action, state.Phase);
            Assert.Equal(PlayerSide.First, state.CurrentTurn);
            Assert.Equal(1, state.TurnNumber);
            Assert.True(MulliganRules.BothSidesSubmitted(state));
        }

        [Fact]
        public void The_Countdown_Leaves_An_Already_Submitted_Side_Alone()
        {
            RulesEngine engine = Engine();

            int card = Eligible(engine, PlayerSide.First)[0];
            Assert.True(Submit(engine, PlayerSide.First, BeforeDeadline, card).Accepted);

            List<int> firstHandAfterMulligan = HandIds(engine.State, PlayerSide.First);
            List<int> secondHand = HandIds(engine.State, PlayerSide.Second);

            Assert.True(Deadline(engine, MatchLimits.MulliganDurationMs).Accepted);

            Assert.Equal(firstHandAfterMulligan, HandIds(engine.State, PlayerSide.First));
            Assert.Equal(secondHand, HandIds(engine.State, PlayerSide.Second));
            Assert.Equal(MatchPhase.Action, engine.State.Phase);
            Assert.Equal(1, engine.State.TurnNumber);
        }

        [Fact]
        public void A_Submission_At_Or_After_The_Countdown_Is_Refused()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.First)[0];

            // Requirement 4.6 bounds the submission to the countdown, and at the deadline
            // Requirement 4.7 has already settled the side at 0 replacements.
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    MatchLimits.MulliganDurationMs,
                    PlayerAction.SubmitMulligan(PlayerSide.First, 1, card)),
                RejectReason.IllegalMulligan);

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    MatchLimits.MulliganDurationMs + 5_000L,
                    PlayerAction.SubmitMulligan(PlayerSide.First, 1, card)),
                RejectReason.IllegalMulligan);
        }

        [Fact]
        public void A_Countdown_Reported_Early_Is_Refused_So_The_Phase_Runs_Its_30_Seconds()
        {
            RulesEngine engine = Engine();

            // A countdown that is not yet due is not this phase's business, and acting on it
            // would cut Requirement 4.6's 30 seconds short.
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfTimer(
                    MatchLimits.MulliganDurationMs - 1L, TimerExpiry.MulliganDeadline()),
                RejectReason.TimerNotDue);
        }

        [Fact]
        public void A_Submission_After_The_Phase_Ended_Is_Refused()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.First)[0];

            Assert.True(Deadline(engine, MatchLimits.MulliganDurationMs).Accepted);
            Assert.Equal(MatchPhase.Action, engine.State.Phase);

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    MatchLimits.MulliganDurationMs + 1L,
                    PlayerAction.SubmitMulligan(PlayerSide.First, 2, card)),
                RejectReason.IllegalMulligan);

            // And a second countdown report cannot re-end a phase Requirement 4.8 ends once.
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfTimer(
                    MatchLimits.MulliganDurationMs + 1L, TimerExpiry.MulliganDeadline()),
                RejectReason.IllegalMulligan);
        }

        [Theory]
        [InlineData(ActionKind.PlayCard)]
        [InlineData(ActionKind.MinionAttack)]
        [InlineData(ActionKind.UseHeroPower)]
        [InlineData(ActionKind.EndTurn)]
        public void Every_Action_Other_Than_Mulligan_And_Concede_Is_Refused_In_The_Phase(
            ActionKind kind)
        {
            RulesEngine engine = Engine();

            // Requirement 4.12: the submitter is told the match has not reached the action phase.
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline,
                    new PlayerAction(
                        kind,
                        PlayerSide.First,
                        1,
                        sourceInstanceId: engine.State.First.Hand[0].InstanceId,
                        boardIndex: 0)),
                RejectReason.NotInActionPhase);
        }

        [Fact]
        public void A_Concede_Is_Admissible_During_The_Phase_And_Changes_Nothing_But_The_Clock()
        {
            RulesEngine engine = Engine();
            GameState before = engine.State.Clone();

            // Requirement 4.12 exempts a concede, so the phase must not refuse it. Turning it
            // into a loss is the outcome judge's job (Requirement 8.3, task 7.5), so until that
            // lands nothing about the phase changes here.
            ApplyResult result = engine.Apply(
                MatchInput.OfAction(BeforeDeadline, PlayerAction.Concede(PlayerSide.Second, 1)));

            Assert.True(result.Accepted);
            Assert.Empty(result.Events);
            Assert.Equal(MatchPhase.Mulligan, engine.State.Phase);
            Assert.Equal(BeforeDeadline, engine.State.MatchClockMs);

            // Nothing but the clock: line the clocks up and the two states agree field for field.
            before.MatchClockMs = BeforeDeadline;
            Assert.True(before.StructuralEquals(engine.State));
        }

        [Fact]
        public void A_Turn_Timer_Cannot_Fire_Before_The_Match_Has_A_Turn()
        {
            RulesEngine engine = Engine();

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfTimer(
                    BeforeDeadline, new TimerExpiry(TimerKind.TurnDeadline, PlayerSide.First)),
                RejectReason.NotInActionPhase);
        }

        [Fact]
        public void An_Accepted_Input_Advances_The_Match_Clock()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.First)[0];

            Assert.True(Submit(engine, PlayerSide.First, 12_345L, card).Accepted);

            Assert.Equal(12_345L, engine.State.MatchClockMs);
        }

        [Fact]
        public void An_Accepted_Submission_Reports_Which_Side_Replaced_How_Many_Cards()
        {
            RulesEngine engine = Engine();
            int[] cards = Eligible(engine, PlayerSide.Second).Take(2).ToArray();

            ApplyResult result = Submit(engine, PlayerSide.Second, BeforeDeadline, cards);

            GameEvent resolved = Assert.Single(result.Events);
            Assert.Equal(GameEventKind.MulliganResolved, resolved.Kind);
            Assert.Equal(1, resolved.CausedByActionSeq);

            // Requirement 10.7: a client reducer rebuilds its view from events, so the event has
            // to say whose replacement was settled and how many cards it swapped.
            var payload = Assert.IsType<MulliganResolvedPayload>(resolved.Payload);
            Assert.Equal(PlayerSide.Second, payload.Side);
            Assert.Equal(2, payload.ReplacedCount);
        }

        [Fact]
        public void The_Countdown_Reports_One_Event_Per_Side_It_Settled_Replacing_Nothing()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.Second)[0];
            Assert.True(Submit(engine, PlayerSide.Second, BeforeDeadline, card).Accepted);

            ApplyResult result = Deadline(engine, MatchLimits.MulliganDurationMs);

            // Only the side that never submitted is settled by the countdown.
            GameEvent resolved = Assert.Single(result.Events);
            Assert.Equal(GameEventKind.MulliganResolved, resolved.Kind);
            Assert.Equal(GameEvent.NoCausingAction, resolved.CausedByActionSeq);

            var payload = Assert.IsType<MulliganResolvedPayload>(resolved.Payload);
            Assert.Equal(PlayerSide.First, payload.Side);
            Assert.Equal(0, payload.ReplacedCount);
        }

        [Fact]
        public void The_Same_Seed_And_Submissions_Replay_Field_For_Field()
        {
            RulesEngine left = Engine(777UL);
            RulesEngine right = Engine(777UL);
            Assert.True(left.State.StructuralEquals(right.State));

            int[] leftIds = Eligible(left, PlayerSide.First).Take(2).ToArray();
            int[] rightIds = Eligible(right, PlayerSide.First).Take(2).ToArray();
            Assert.Equal(leftIds, rightIds);

            Assert.True(Submit(left, PlayerSide.First, BeforeDeadline, leftIds).Accepted);
            Assert.True(Submit(right, PlayerSide.First, BeforeDeadline, rightIds).Accepted);

            // Requirement 4.9: the reshuffle came from the match's own random source, so two
            // runs of the same seed and inputs agree down to the stream position.
            Assert.True(left.State.StructuralEquals(right.State));
        }

        [Fact]
        public void The_Order_A_Selection_Is_Listed_In_Does_Not_Change_The_Result()
        {
            RulesEngine ascending = Engine(31UL);
            RulesEngine descending = Engine(31UL);

            int[] ids = Eligible(ascending, PlayerSide.First).ToArray();

            Assert.True(Submit(ascending, PlayerSide.First, BeforeDeadline, ids).Accepted);
            Assert.True(
                Submit(descending, PlayerSide.First, BeforeDeadline, ids.Reverse().ToArray())
                    .Accepted);

            Assert.True(ascending.State.StructuralEquals(descending.State));
        }

        [Fact]
        public void A_Finished_Match_Refuses_Mulligan_Input()
        {
            RulesEngine engine = Engine();
            int card = Eligible(engine, PlayerSide.First)[0];
            engine.State.Phase = MatchPhase.Finished;

            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(
                    BeforeDeadline, PlayerAction.SubmitMulligan(PlayerSide.First, 1, card)),
                RejectReason.MatchFinished);
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfTimer(MatchLimits.MulliganDurationMs, TimerExpiry.MulliganDeadline()),
                RejectReason.MatchFinished);
            AssertRejectedAndUnchanged(
                engine,
                MatchInput.OfAction(BeforeDeadline, PlayerAction.Concede(PlayerSide.First, 1)),
                RejectReason.MatchFinished);
        }
    }
}
