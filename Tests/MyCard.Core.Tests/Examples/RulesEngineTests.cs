using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;
using MyCard.Core.Rules;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="RulesEngine"/> (task 6.1): how a match is composed, the order
    /// the pipeline stages run in, and what the engine guarantees about its state across an
    /// accepted, a rejected and a broken input (Requirement 10.3).
    /// </summary>
    /// <remarks>
    /// The stage tests use recording stand-ins rather than the real rules, because what is under
    /// test is the pipeline itself: which stages run, in what order, and what the engine does with
    /// the state around them. Driving them through the mulligan rules instead would make these
    /// tests fail for reasons belonging to Requirement 4.
    /// </remarks>
    public class RulesEngineTests
    {
        /// <summary>Records the stage that ran, so the pipeline's order can be asserted.</summary>
        private sealed class StageLog
        {
            public List<string> Entries { get; } = new List<string>();
        }

        private sealed class RecordingValidator : IMatchInputValidator
        {
            private readonly StageLog _log;
            private readonly RejectReason _reason;

            public RecordingValidator(StageLog log, RejectReason reason = RejectReason.None)
            {
                _log = log;
                _reason = reason;
            }

            public RejectReason Validate(GameState state, MatchInput input)
            {
                _log.Entries.Add("validate");
                return _reason;
            }
        }

        private sealed class RecordingMutator : IMatchInputMutator
        {
            private readonly StageLog _log;
            private readonly Action<GameState>? _change;

            public RecordingMutator(StageLog log, Action<GameState>? change = null)
            {
                _log = log;
                _change = change;
            }

            public void Execute(GameState state, MatchInput input, List<GameEvent> events)
            {
                _log.Entries.Add("mutate");
                events.Add(new GameEvent(GameEventKind.TurnStarted));
                _change?.Invoke(state);
            }
        }

        private sealed class RecordingEffectResolver : IEffectResolver
        {
            private readonly StageLog _log;

            public RecordingEffectResolver(StageLog log)
            {
                _log = log;
            }

            public void Drain(GameState state, List<GameEvent> events)
            {
                _log.Entries.Add("effects");
            }
        }

        private sealed class RecordingDeathProcessor : IDeathProcessor
        {
            private readonly StageLog _log;

            public RecordingDeathProcessor(StageLog log)
            {
                _log = log;
            }

            public void RunToFixpoint(GameState state, List<GameEvent> events)
            {
                _log.Entries.Add("deaths");
            }
        }

        private sealed class RecordingOutcomeJudge : IOutcomeJudge
        {
            private readonly StageLog _log;

            public RecordingOutcomeJudge(StageLog log)
            {
                _log = log;
            }

            public void Evaluate(GameState state, MatchInput input, List<GameEvent> events)
            {
                _log.Entries.Add("outcome");
            }
        }

        private static RulesEngine WithStages(
            StageLog log,
            RejectReason reason = RejectReason.None,
            Action<GameState>? change = null)
        {
            return new RulesEngine(
                RulesEngine.CreateMatch(MatchSetups.Setup()),
                new RecordingValidator(log, reason),
                new RecordingMutator(log, change),
                new RecordingEffectResolver(log),
                new RecordingDeathProcessor(log),
                new RecordingOutcomeJudge(log));
        }

        private static MatchInput SomeInput(long clockMs = 1_000L)
        {
            return MatchInput.OfAction(clockMs, PlayerAction.SubmitMulligan(PlayerSide.First, 1));
        }

        [Fact]
        public void Creating_A_Match_Deals_It_And_Opens_The_Replacement_Phase()
        {
            // The factory deals and the phase rules open the countdown; the engine composes the
            // two, so a match built through it is ready to receive inputs (Requirements 4.4, 4.6).
            GameState state = RulesEngine.CreateMatch(MatchSetups.Setup());

            Assert.Equal(MatchPhase.Mulligan, state.Phase);
            Assert.Equal(0, state.TurnNumber);
            Assert.Equal(MatchLimits.MulliganDurationMs, state.PhaseDeadlineMs);
            Assert.Equal(3, state.First.Hand.Count);
            Assert.Equal(5, state.Second.Hand.Count);
            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void Creating_A_Match_Reports_Which_Side_The_Coin_Flip_Gave_Deck_A()
        {
            // The host needs the mapping to route each player's actions (Requirement 15.2), and
            // composing the phase open must not lose it.
            GameState state = RulesEngine.CreateMatch(MatchSetups.Setup(4242UL), out PlayerSide sideOfA);

            Assert.True(MatchLimits.IsDefinedPlayerSide(sideOfA));
            Assert.Equal(MatchSetups.ClassA, state.PlayerOf(sideOfA).Hero.Class);
            Assert.Equal(MatchLimits.MulliganDurationMs, state.PhaseDeadlineMs);
        }

        [Fact]
        public void An_Engine_Started_From_A_Setup_Holds_The_Opening_State()
        {
            RulesEngine engine = RulesEngine.StartMatch(MatchSetups.Setup(99UL));

            Assert.True(
                RulesEngine.CreateMatch(MatchSetups.Setup(99UL)).StructuralEquals(engine.State));
        }

        [Fact]
        public void An_Accepted_Input_Runs_The_Stages_In_The_Designed_Order()
        {
            var log = new StageLog();
            RulesEngine engine = WithStages(log);

            ApplyResult result = engine.Apply(SomeInput());

            Assert.True(result.Accepted);
            Assert.Equal(
                new[] { "validate", "mutate", "effects", "deaths", "outcome" }, log.Entries);

            // The events the stages produced come back with the acceptance.
            GameEvent produced = Assert.Single(result.Events);
            Assert.Equal(GameEventKind.TurnStarted, produced.Kind);
        }

        [Fact]
        public void A_Rejected_Input_Stops_After_Validation_And_Changes_Nothing()
        {
            var log = new StageLog();
            RulesEngine engine = WithStages(log, RejectReason.NotYourTurn);
            GameState before = engine.State.Clone();
            GameState live = engine.State;

            ApplyResult result = engine.Apply(SomeInput());

            // Requirement 10.3: no later stage ran, no events, and the state is untouched right
            // down to the match clock — the rejected input's timestamp was not recorded.
            Assert.False(result.Accepted);
            Assert.Equal(RejectReason.NotYourTurn, result.Reason);
            Assert.Empty(result.Events);
            Assert.Equal(new[] { "validate" }, log.Entries);
            Assert.Same(live, engine.State);
            Assert.True(before.StructuralEquals(engine.State));
        }

        [Fact]
        public void An_Accepted_Input_Leaves_The_State_A_Caller_Already_Held_Untouched()
        {
            var log = new StageLog();
            RulesEngine engine = WithStages(log);
            GameState held = engine.State;
            long clockBefore = held.MatchClockMs;

            Assert.True(engine.Apply(SomeInput(7_000L)).Accepted);

            // The engine swaps a fresh state in rather than editing in place, so a snapshot handed
            // out earlier still describes the moment it was taken.
            Assert.NotSame(held, engine.State);
            Assert.Equal(clockBefore, held.MatchClockMs);
            Assert.Equal(7_000L, engine.State.MatchClockMs);
        }

        [Fact]
        public void A_Stage_That_Breaks_An_Invariant_Stops_The_Match_Instead_Of_Publishing_It()
        {
            var log = new StageLog();

            // Overfills the hand, which Requirement 7.13 forbids at 10 cards.
            RulesEngine engine = WithStages(
                log,
                change: state =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);
                    }
                });

            GameState before = engine.State.Clone();

            Assert.Throws<InvalidOperationException>(() => engine.Apply(SomeInput()));

            // The broken candidate was never swapped in, so the match is still coherent.
            Assert.True(before.StructuralEquals(engine.State));
            Assert.True(StateInvariants.Check(engine.State));
        }

        [Fact]
        public void An_Action_Phase_Input_Is_Judged_But_Cannot_Yet_Be_Applied()
        {
            RulesEngine engine = RulesEngine.StartMatch(MatchSetups.Setup());
            Assert.True(
                engine.Apply(
                    MatchInput.OfTimer(
                        MatchLimits.MulliganDurationMs, TimerExpiry.MulliganDeadline()))
                    .Accepted);
            Assert.Equal(MatchPhase.Action, engine.State.Phase);

            // Task 6.2 landed, so the validator judges action-phase inputs rather than refusing to
            // look at them. The turn countdown has not been started yet — the turn loop of task 6.3
            // starts it after the turn start steps (Requirement 5.10) — so reporting it as reached
            // is premature.
            ApplyResult premature = engine.Apply(
                MatchInput.OfTimer(
                    60_000L, new TimerExpiry(TimerKind.TurnDeadline, PlayerSide.First)));
            Assert.False(premature.Accepted);
            Assert.Equal(RejectReason.TimerNotDue, premature.Reason);

            // Guards the seam tasks 6.3 to 6.5 fill: an input the validator now accepts reaches a
            // mutator that cannot yet perform it. Delete this assertion when the turn loop lands.
            Assert.Throws<NotImplementedException>(
                () => engine.Apply(
                    MatchInput.OfAction(
                        40_000L,
                        new PlayerAction(ActionKind.EndTurn, PlayerSide.First, 1))));

            // Neither input moved the match on.
            Assert.Equal(MatchLimits.MulliganDurationMs, engine.State.MatchClockMs);
        }

        [Fact]
        public void The_Engine_Rejects_Malformed_Construction_And_Input()
        {
            GameState state = RulesEngine.CreateMatch(MatchSetups.Setup());

            Assert.Throws<ArgumentNullException>(() => new RulesEngine(null!));
            Assert.Throws<ArgumentNullException>(() => new RulesEngine(
                state,
                null!,
                MatchInputMutator.Instance,
                PendingEffectResolver.Instance,
                PendingDeathProcessor.Instance,
                PendingOutcomeJudge.Instance));
            Assert.Throws<ArgumentNullException>(() => new RulesEngine(state).Apply(null!));
        }
    }
}
