using MyCard.Core.Match;
using MyCard.Core.Rules;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the action-phase operation validator (task 6.2), covering Requirements
    /// 5.7, 5.8, 5.14, 6.2, 6.8, 6.9, 6.13, 6.14, 6.15 and 7.5.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Everything goes through <see cref="MatchInputValidator.Validate"/> rather than
    /// <c>RulesEngine.Apply</c>. The validator is the whole of what task 6.2 delivers — a pure
    /// judgement over a state — and the mutator that would carry an accepted action-phase input
    /// out is task 6.3's seam, so applying one would throw rather than answer. Going through the
    /// validator rather than <c>ActionPhaseRules</c> also reaches
    /// <see cref="RejectReason.MatchFinished"/>, which the phase rules themselves never produce.
    /// </para>
    /// <para>
    /// The check order the validator runs in is itself part of the contract: a doubly-illegal
    /// input has to come back with the reason the player can act on, so the tests below pin which
    /// of two applicable rules wins wherever the two can overlap.
    /// </para>
    /// </remarks>
    public class ActionPhaseRulesTests
    {
        private const long BeforeDeadline = 5_000L;
        private const int Seq = 1;

        private static RejectReason Validate(GameState state, MatchInput input)
        {
            return MatchInputValidator.Instance.Validate(state, input);
        }

        private static MatchInput Play(
            PlayerSide side,
            int sourceInstanceId,
            int? boardIndex = null,
            int? targetInstanceId = null,
            long clockMs = BeforeDeadline)
        {
            return MatchInput.OfAction(
                clockMs,
                new PlayerAction(
                    ActionKind.PlayCard, side, Seq,
                    sourceInstanceId: sourceInstanceId,
                    targetInstanceId: targetInstanceId,
                    boardIndex: boardIndex));
        }

        private static MatchInput Attack(
            PlayerSide side, int attackerInstanceId, int targetInstanceId,
            long clockMs = BeforeDeadline)
        {
            return MatchInput.OfAction(
                clockMs,
                new PlayerAction(
                    ActionKind.MinionAttack, side, Seq,
                    sourceInstanceId: attackerInstanceId,
                    targetInstanceId: targetInstanceId));
        }

        private static MatchInput HeroPower(
            PlayerSide side, int? targetInstanceId = null, long clockMs = BeforeDeadline)
        {
            return MatchInput.OfAction(
                clockMs,
                new PlayerAction(
                    ActionKind.UseHeroPower, side, Seq, targetInstanceId: targetInstanceId));
        }

        private static MatchInput EndTurn(PlayerSide side, long clockMs = BeforeDeadline)
        {
            return MatchInput.OfAction(
                clockMs, new PlayerAction(ActionKind.EndTurn, side, Seq));
        }

        /// <summary>
        /// Asserts <paramref name="input"/> is refused for <paramref name="expected"/> and that
        /// judging it did not touch the state (Requirement 10.3).
        /// </summary>
        /// <remarks>
        /// The validator is meant to be a pure read, so this is a stronger claim than the engine's
        /// "a rejection is not swapped in": there is no clone to fall back on here, so any write
        /// the validator made would show up as a difference against the copy taken beforehand.
        /// </remarks>
        private static void AssertRejectedAndUnchanged(
            GameState state, MatchInput input, RejectReason expected)
        {
            GameState before = state.Clone();

            Assert.Equal(expected, Validate(state, input));
            Assert.True(before.StructuralEquals(state));
        }

        // ---- Whose turn it is, and whether it is still running ----------------------------

        [Fact]
        public void An_Action_From_The_Side_Not_On_Turn_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh(PlayerSide.First);
            CardInstance card = ActionPhaseStates.AddToHand(state, PlayerSide.Second);

            // Requirement 5.8. Checked before anything about the action itself, so the opponent
            // is never told what else was wrong with an action they could not take anyway.
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.Second, card.InstanceId, boardIndex: 0),
                RejectReason.NotYourTurn);
            Assert.Equal(RejectReason.NotYourTurn, Validate(state, EndTurn(PlayerSide.Second)));
        }

        [Fact]
        public void An_Action_At_Or_After_The_Turn_Countdown_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);

            // Requirement 5.14: once the countdown is reached the turn is over, whatever the
            // action would otherwise have been allowed to do.
            AssertRejectedAndUnchanged(
                state,
                Play(
                    PlayerSide.First, card.InstanceId, boardIndex: 0,
                    clockMs: ActionPhaseStates.TurnDeadlineMs),
                RejectReason.TurnAlreadyEnded);

            Assert.Equal(
                RejectReason.TurnAlreadyEnded,
                Validate(
                    state,
                    EndTurn(PlayerSide.First, ActionPhaseStates.TurnDeadlineMs + 5_000L)));
        }

        [Fact]
        public void A_Turn_With_No_Countdown_Running_Has_Not_Ended()
        {
            // A non-positive deadline means no countdown is running, not one that has already
            // elapsed — otherwise every action would be refused as late.
            GameState state = ActionPhaseStates.Fresh(phaseDeadlineMs: 0L);

            Assert.Equal(RejectReason.None, Validate(state, EndTurn(PlayerSide.First, 90_000L)));
        }

        [Fact]
        public void A_Finished_Match_Refuses_Action_Phase_Input()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);
            state.Phase = MatchPhase.Finished;

            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, card.InstanceId, boardIndex: 0),
                RejectReason.MatchFinished);
            Assert.Equal(RejectReason.MatchFinished, Validate(state, EndTurn(PlayerSide.First)));
        }

        // ---- Playing a card: cost, room and placement -------------------------------------

        [Fact]
        public void A_Card_The_Player_Does_Not_Hold_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh();

            // On the board rather than in hand: a known instance, just not a playable one.
            CardInstance onBoard = ActionPhaseStates.AddToBoard(state, PlayerSide.First);
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, onBoard.InstanceId, boardIndex: 0),
                RejectReason.HandNotContainCard);

            // The opponent's hand is not the current player's to play from either.
            CardInstance opponentCard = ActionPhaseStates.AddToHand(state, PlayerSide.Second);
            Assert.Equal(
                RejectReason.HandNotContainCard,
                Validate(state, Play(PlayerSide.First, opponentCard.InstanceId, boardIndex: 0)));
        }

        [Fact]
        public void An_Instance_Id_No_Card_Carries_Is_Refused_As_Unknown()
        {
            GameState state = ActionPhaseStates.Fresh();

            AssertRejectedAndUnchanged(
                state,
                Play(PlayerSide.First, ActionPhaseStates.UnknownInstanceId(state), boardIndex: 0),
                RejectReason.UnknownInstance);
        }

        [Fact]
        public void A_Card_Costing_More_Than_The_Player_Can_Spend_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.ExpensiveMinionCardId);
            state.First.AvailableMana = 8;

            // Requirement 5.7: 9 mana against 8 spendable.
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, card.InstanceId, boardIndex: 0),
                RejectReason.InsufficientMana);
        }

        [Fact]
        public void Temporary_Mana_Counts_Towards_A_Cards_Cost()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.MinionCardId);

            // Two crystals short on its own, made up by the compensation card's temporary mana:
            // what is spendable is available plus bonus, not available alone.
            state.First.AvailableMana = 1;
            state.First.BonusMana = 2;

            Assert.Equal(
                RejectReason.None,
                Validate(state, Play(PlayerSide.First, card.InstanceId, boardIndex: 0)));
        }

        [Fact]
        public void A_Minion_Is_Refused_When_The_Board_Is_Already_Full()
        {
            GameState state = ActionPhaseStates.Fresh();
            ActionPhaseStates.FillBoard(state, PlayerSide.First);
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);

            // Requirement 6.2. The index below is out of range as well, and the full board is
            // deliberately the reason given: there is no index that would help.
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, card.InstanceId, boardIndex: 99),
                RejectReason.BoardFull);

            Assert.Equal(
                RejectReason.BoardFull,
                Validate(state, Play(PlayerSide.First, card.InstanceId, boardIndex: 0)));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(3)]
        public void A_Board_Index_Outside_The_Insertion_Range_Is_Refused(int boardIndex)
        {
            GameState state = ActionPhaseStates.Fresh();
            ActionPhaseStates.AddToBoard(state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);
            ActionPhaseStates.AddToBoard(state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);

            // Requirement 6.13, with two minions out: 3 is past the last gap.
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, card.InstanceId, boardIndex: boardIndex),
                RejectReason.InvalidBoardIndex);
        }

        [Fact]
        public void Placing_A_Minion_At_The_Rightmost_Gap_Is_Legal()
        {
            GameState state = ActionPhaseStates.Fresh();
            ActionPhaseStates.AddToBoard(state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);
            ActionPhaseStates.AddToBoard(state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);
            CardInstance card = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FreeMinionCardId);

            // An index names the gap the minion is inserted into, not an occupied slot, so with
            // two minions out there are three legal gaps and the count itself is the last one.
            Assert.Equal(2, state.First.Board.Count);
            Assert.Equal(
                RejectReason.None,
                Validate(state, Play(PlayerSide.First, card.InstanceId, boardIndex: 2)));
        }

        // ---- Targets (Requirement 7.5) ----------------------------------------------------

        [Fact]
        public void A_Spell_Aimed_Somewhere_Its_Rule_Does_Not_Allow_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance spell = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.EnemyTargetSpellCardId);
            CardInstance ownMinion = ActionPhaseStates.AddToBoard(state, PlayerSide.First);

            // The spell must be aimed at something of the enemy's; a friendly minion is not it.
            AssertRejectedAndUnchanged(
                state,
                Play(PlayerSide.First, spell.InstanceId, targetInstanceId: ownMinion.InstanceId),
                RejectReason.InvalidTarget);
        }

        [Fact]
        public void A_Card_That_Takes_No_Target_Is_Refused_When_One_Is_Supplied()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance spell = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.UntargetedSpellCardId);
            CardInstance enemyMinion = ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            // A target that cannot mean anything is a mistake worth naming, not one to ignore.
            AssertRejectedAndUnchanged(
                state,
                Play(PlayerSide.First, spell.InstanceId, targetInstanceId: enemyMinion.InstanceId),
                RejectReason.InvalidTarget);
        }

        [Fact]
        public void A_Spell_Needing_A_Target_Is_Refused_While_Any_Legal_Target_Exists()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance spell = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.EnemyTargetSpellCardId);

            // Requirement 7.5 splits on whether anything could have been aimed at. The enemy hero
            // is always in play and this rule accepts a hero, so a legal target always exists and
            // omitting one is the player's mistake.
            AssertRejectedAndUnchanged(
                state, Play(PlayerSide.First, spell.InstanceId), RejectReason.InvalidTarget);
        }

        [Fact]
        public void A_Spell_With_No_Legal_Target_At_All_Is_Playable_Without_One()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance spell = ActionPhaseStates.AddToHand(
                state, PlayerSide.First, ActionPhaseStates.FriendlyMinionSpellCardId);

            // The other half of Requirement 7.5: this one wants a friendly minion, the board is
            // empty, so there is nothing to aim at and the card is cast targetless rather than
            // being unplayable.
            Assert.Empty(state.First.Board);
            Assert.Equal(RejectReason.None, Validate(state, Play(PlayerSide.First, spell.InstanceId)));
        }

        // ---- Attacking -------------------------------------------------------------------

        [Fact]
        public void A_Minion_With_No_Attack_Cannot_Attack()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(state, PlayerSide.First, attack: 0);
            CardInstance target = ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            // Requirement 6.9. Nothing would happen, so the attack is refused rather than run.
            AssertRejectedAndUnchanged(
                state, Attack(PlayerSide.First, attacker.InstanceId, target.InstanceId),
                RejectReason.AttackerCannotAttack);
        }

        [Fact]
        public void A_Minion_Not_Yet_Ready_Cannot_Attack()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(
                state, PlayerSide.First, canAttack: false);
            CardInstance target = ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            // The turn it was summoned (Requirement 6.5), unless it was given haste.
            AssertRejectedAndUnchanged(
                state, Attack(PlayerSide.First, attacker.InstanceId, target.InstanceId),
                RejectReason.AttackerCannotAttack);
        }

        [Fact]
        public void A_Minion_That_Already_Attacked_This_Turn_Cannot_Attack_Again()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(
                state, PlayerSide.First, attacksThisTurn: 1);
            CardInstance target = ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            Assert.Equal(
                RejectReason.AttackerCannotAttack,
                Validate(state, Attack(PlayerSide.First, attacker.InstanceId, target.InstanceId)));
        }

        [Fact]
        public void A_Minion_Cannot_Attack_Its_Own_Side()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(state, PlayerSide.First);
            CardInstance ally = ActionPhaseStates.AddToBoard(state, PlayerSide.First);

            // Requirement 6.14, for a friendly minion and for the player's own hero.
            AssertRejectedAndUnchanged(
                state, Attack(PlayerSide.First, attacker.InstanceId, ally.InstanceId),
                RejectReason.TargetIsOwn);

            Assert.Equal(
                RejectReason.TargetIsOwn,
                Validate(
                    state,
                    Attack(PlayerSide.First, attacker.InstanceId, state.First.Hero.InstanceId)));
        }

        [Fact]
        public void A_Taunt_Minion_Must_Be_Attacked_Before_Anything_Behind_It()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(state, PlayerSide.First);
            CardInstance taunt = ActionPhaseStates.AddToBoard(state, PlayerSide.Second, taunt: true);
            CardInstance behind = ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            // Requirement 6.8: the minion behind it and the enemy hero are both covered.
            AssertRejectedAndUnchanged(
                state, Attack(PlayerSide.First, attacker.InstanceId, behind.InstanceId),
                RejectReason.MustAttackTaunt);

            Assert.Equal(
                RejectReason.MustAttackTaunt,
                Validate(
                    state,
                    Attack(PlayerSide.First, attacker.InstanceId, state.Second.Hero.InstanceId)));

            // And the taunt itself is exactly what the player is allowed to hit.
            Assert.Equal(
                RejectReason.None,
                Validate(state, Attack(PlayerSide.First, attacker.InstanceId, taunt.InstanceId)));
        }

        [Fact]
        public void Attacking_The_Enemy_Hero_Is_Legal_With_No_Taunt_In_The_Way()
        {
            GameState state = ActionPhaseStates.Fresh();
            CardInstance attacker = ActionPhaseStates.AddToBoard(state, PlayerSide.First);
            ActionPhaseStates.AddToBoard(state, PlayerSide.Second);

            Assert.Equal(
                RejectReason.None,
                Validate(
                    state,
                    Attack(PlayerSide.First, attacker.InstanceId, state.Second.Hero.InstanceId)));
        }

        // ---- Hero power and turn end -----------------------------------------------------

        [Fact]
        public void A_Hero_Power_Already_Used_This_Turn_Is_Refused_Before_Its_Cost_Is_Weighed()
        {
            GameState state = ActionPhaseStates.Fresh();
            state.First.HeroPowerUsesThisTurn = 1;
            state.First.AvailableMana = 0;

            // Requirement 6.15. Both rules apply, and the once-per-turn limit is the one that
            // matters: more mana would not make a second use legal.
            AssertRejectedAndUnchanged(
                state, HeroPower(PlayerSide.First), RejectReason.HeroPowerAlreadyUsed);
        }

        [Fact]
        public void An_Unused_Hero_Power_Still_Has_To_Be_Paid_For()
        {
            GameState state = ActionPhaseStates.Fresh();
            state.First.AvailableMana = 1;

            Assert.Equal(0, state.First.HeroPowerUsesThisTurn);
            Assert.Equal(
                RejectReason.InsufficientMana, Validate(state, HeroPower(PlayerSide.First)));
        }

        [Fact]
        public void An_Affordable_Unused_Hero_Power_Is_Legal()
        {
            GameState state = ActionPhaseStates.Fresh();

            // The first player's power takes no target, so none is supplied.
            Assert.Equal(RejectReason.None, Validate(state, HeroPower(PlayerSide.First)));
        }

        [Fact]
        public void Ending_The_Turn_Is_Always_Available_To_The_Player_On_Turn()
        {
            GameState state = ActionPhaseStates.Fresh();

            // Requirement 5.13: nothing about the board or hand can make it illegal.
            Assert.Equal(RejectReason.None, Validate(state, EndTurn(PlayerSide.First)));

            ActionPhaseStates.FillBoard(state, PlayerSide.First);
            state.First.AvailableMana = 0;
            Assert.Equal(RejectReason.None, Validate(state, EndTurn(PlayerSide.First)));
        }

        [Fact]
        public void A_Turn_Countdown_Reported_Before_It_Is_Due_Is_Refused()
        {
            GameState state = ActionPhaseStates.Fresh();

            // Reported early, so acting on it would cut Requirement 5.10's 75 seconds short.
            AssertRejectedAndUnchanged(
                state,
                MatchInput.OfTimer(
                    ActionPhaseStates.TurnDeadlineMs - 1L,
                    new TimerExpiry(TimerKind.TurnDeadline, PlayerSide.First)),
                RejectReason.TimerNotDue);
        }

        [Fact]
        public void A_Turn_Countdown_That_Is_Due_Is_Accepted()
        {
            GameState state = ActionPhaseStates.Fresh();

            Assert.Equal(
                RejectReason.None,
                Validate(
                    state,
                    MatchInput.OfTimer(
                        ActionPhaseStates.TurnDeadlineMs,
                        new TimerExpiry(TimerKind.TurnDeadline, PlayerSide.First))));
        }
    }
}
