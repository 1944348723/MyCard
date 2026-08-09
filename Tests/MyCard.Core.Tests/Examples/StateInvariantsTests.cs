using System;
using System.Collections.Generic;
using MyCard.Core.Match;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the Requirement 7.13 invariant checker (task 5.1): each side's board
    /// holds at most 7 minions, each side's hand at most 10 cards, available mana never
    /// exceeds the crystal cap, every card instance is in exactly one zone, and no minion
    /// sits on a board at 0 health or below. One failure case per invariant, plus the case
    /// that pins down the board-only reading of the health rule. Property 24 later covers the
    /// same invariants over arbitrary reachable states.
    /// </summary>
    public class StateInvariantsTests
    {
        private static InvariantViolation Single(GameState state)
        {
            IReadOnlyList<InvariantViolation> violations = StateInvariants.Collect(state);

            Assert.Single(violations);
            return violations[0];
        }

        [Fact]
        public void A_Well_Formed_State_Satisfies_Every_Invariant()
        {
            GameState state = MatchStates.Populated();

            Assert.True(StateInvariants.Check(state));
            Assert.Empty(StateInvariants.Collect(state));
        }

        [Fact]
        public void An_Empty_State_Satisfies_Every_Invariant()
        {
            Assert.True(StateInvariants.Check(MatchStates.Empty()));
        }

        [Fact]
        public void A_Full_Board_And_Full_Hand_Are_Still_Legal()
        {
            // The bounds are inclusive: 7 minions and 10 cards are the legal maximums.
            GameState state = MatchStates.Empty();
            for (int i = 0; i < MatchLimits.MaxBoardMinions; i++)
            {
                MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Board);
            }

            for (int i = 0; i < MatchLimits.MaxHandCards; i++)
            {
                MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);
            }

            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void An_Eighth_Minion_On_A_Board_Breaks_The_Board_Limit()
        {
            GameState state = MatchStates.Empty();
            for (int i = 0; i < MatchLimits.MaxBoardMinions + 1; i++)
            {
                MatchStates.AddCard(state, PlayerSide.Second, ZoneKind.Board);
            }

            Assert.False(StateInvariants.Check(state));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.BoardOverflow, violation.Kind);
            Assert.Equal(PlayerSide.Second, violation.Side);
        }

        [Fact]
        public void An_Eleventh_Card_In_A_Hand_Breaks_The_Hand_Limit()
        {
            GameState state = MatchStates.Empty();
            for (int i = 0; i < MatchLimits.MaxHandCards + 1; i++)
            {
                MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);
            }

            Assert.False(StateInvariants.Check(state));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.HandOverflow, violation.Kind);
            Assert.Equal(PlayerSide.First, violation.Side);
        }

        [Fact]
        public void Available_Mana_Above_The_Crystal_Cap_Breaks_The_Mana_Invariant()
        {
            GameState state = MatchStates.Empty();
            state.First.ManaCrystals = 3;
            state.First.AvailableMana = 4;

            Assert.False(StateInvariants.Check(state));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.AvailableManaExceedsCrystals, violation.Kind);
            Assert.Equal(PlayerSide.First, violation.Side);
        }

        [Fact]
        public void Bonus_Mana_Above_The_Crystal_Cap_Is_Legal()
        {
            // This is the reason AvailableMana and BonusMana are separate fields: the Coin
            // hands out an eleventh point of mana (Requirement 4.5) without making the
            // Requirement 7.13 mana invariant false.
            GameState state = MatchStates.Empty();
            state.First.ManaCrystals = MatchLimits.MaxManaCrystals;
            state.First.AvailableMana = MatchLimits.MaxManaCrystals;
            state.First.BonusMana = 1;

            Assert.True(StateInvariants.Check(state));
            Assert.Equal(MatchLimits.MaxManaCrystals + 1, state.First.SpendableMana);
        }

        [Fact]
        public void The_Same_Instance_In_Two_Zones_Breaks_The_Exactly_One_Zone_Invariant()
        {
            GameState state = MatchStates.Empty();
            MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);

            // The very card that is already in hand, filed a second time.
            state.First.DrawPile.Add(state.First.Hand[0]);

            Assert.False(StateInvariants.Check(state));

            IReadOnlyList<InvariantViolation> violations = StateInvariants.Collect(state);
            Assert.Contains(
                violations,
                v => v.Kind == InvariantViolationKind.DuplicateInstanceId
                    && v.InstanceId == state.First.Hand[0].InstanceId);
        }

        [Fact]
        public void Two_Cards_Sharing_An_Instance_Id_Break_The_Exactly_One_Zone_Invariant()
        {
            GameState state = MatchStates.Empty();
            CardInstance card = MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);

            // A distinct object carrying an ID already in use: this is the shape a botched
            // "copy a card" effect would produce.
            state.Second.Hand.Add(
                new CardInstance(
                    card.InstanceId,
                    MatchStates.MinionCardId,
                    PlayerSide.Second,
                    ZoneKind.Hand,
                    state.AllocateZoneEntrySeq(),
                    2,
                    3));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.DuplicateInstanceId, violation.Kind);
            Assert.Equal(card.InstanceId, violation.InstanceId);
        }

        [Fact]
        public void A_Cards_Zone_Field_Disagreeing_With_Its_List_Is_A_Zone_Mismatch()
        {
            GameState state = MatchStates.Empty();
            CardInstance card = MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Hand);

            // The shape a half-finished move leaves behind: filed in hand, marked as on board.
            card.Zone = ZoneKind.Board;

            Assert.False(StateInvariants.Check(state));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.ZoneMismatch, violation.Kind);
            Assert.Equal(card.InstanceId, violation.InstanceId);
        }

        [Fact]
        public void A_Card_Filed_Under_The_Wrong_Side_Is_An_Owner_Mismatch()
        {
            GameState state = MatchStates.Empty();
            CardInstance card = MatchStates.NewCard(
                state, PlayerSide.First, ZoneKind.Hand);

            state.Second.Hand.Add(card);

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.OwnerMismatch, violation.Kind);
            Assert.Equal(PlayerSide.Second, violation.Side);
            Assert.Equal(card.InstanceId, violation.InstanceId);
        }

        [Fact]
        public void A_Null_Zone_Entry_Is_Reported_Rather_Than_Thrown()
        {
            GameState state = MatchStates.Empty();
            state.First.Hand.Add(null!);

            Assert.False(StateInvariants.Check(state));
            Assert.Equal(InvariantViolationKind.NullInstance, Single(state).Kind);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-4)]
        public void A_Minion_On_The_Board_At_Or_Below_Zero_Health_Breaks_The_Health_Invariant(
            int health)
        {
            GameState state = MatchStates.Empty();
            CardInstance minion = MatchStates.AddCard(
                state, PlayerSide.Second, ZoneKind.Board, attack: 2, health: 3);

            minion.CurrentHealth = health;

            Assert.False(StateInvariants.Check(state));

            InvariantViolation violation = Single(state);
            Assert.Equal(InvariantViolationKind.DeadMinionOnBoard, violation.Kind);
            Assert.Equal(PlayerSide.Second, violation.Side);
            Assert.Equal(minion.InstanceId, violation.InstanceId);
            Assert.True(minion.IsDead);
        }

        [Fact]
        public void A_Dead_Minion_Resting_In_The_Graveyard_Is_Legal()
        {
            // The health rule is checked on boards only. After the death resolution fixpoint
            // of Requirement 7.12 a killed minion sits in the graveyard still holding the
            // health that killed it, so flagging that would report the engine's correct
            // steady state as a fault.
            GameState state = MatchStates.Empty();
            CardInstance corpse = MatchStates.AddCard(
                state, PlayerSide.First, ZoneKind.Graveyard, attack: 2, health: 3);

            corpse.CurrentHealth = -7;

            Assert.True(StateInvariants.Check(state));
            Assert.Empty(StateInvariants.Collect(state));
        }

        [Fact]
        public void A_Zero_Health_Spell_In_Hand_Or_Deck_Is_Legal()
        {
            // A spell has no health of its own in the card data (Requirement 1.2 gives base
            // health to minions only), so it carries 0 from the moment it is created. Reading
            // the health rule across all zones would make the opening hand illegal.
            GameState state = MatchStates.Empty();
            MatchStates.AddCard(
                state, PlayerSide.First, ZoneKind.Hand, MatchStates.SpellCardId, 0, 0);
            MatchStates.AddCard(
                state, PlayerSide.First, ZoneKind.DrawPile, MatchStates.SpellCardId, 0, 0);
            MatchStates.AddCard(
                state, PlayerSide.Second, ZoneKind.Hand, MatchStates.CoinCardId, 0, 0, isCoin: true);

            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void Collect_Reports_Every_Broken_Invariant_At_Once()
        {
            GameState state = MatchStates.Empty();
            for (int i = 0; i < MatchLimits.MaxBoardMinions + 1; i++)
            {
                MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Board);
            }

            state.First.Board[0].CurrentHealth = 0;
            state.Second.ManaCrystals = 1;
            state.Second.AvailableMana = 5;

            IReadOnlyList<InvariantViolation> violations = StateInvariants.Collect(state);

            Assert.Contains(violations, v => v.Kind == InvariantViolationKind.BoardOverflow);
            Assert.Contains(violations, v => v.Kind == InvariantViolationKind.DeadMinionOnBoard);
            Assert.Contains(
                violations, v => v.Kind == InvariantViolationKind.AvailableManaExceedsCrystals);
            Assert.False(StateInvariants.Check(state));
        }

        [Fact]
        public void Violations_Carry_A_Description()
        {
            GameState state = MatchStates.Empty();
            state.First.ManaCrystals = 0;
            state.First.AvailableMana = 2;

            InvariantViolation violation = Single(state);

            Assert.False(string.IsNullOrWhiteSpace(violation.Description));
            Assert.Contains("AvailableManaExceedsCrystals", violation.ToString());
        }

        [Fact]
        public void Both_Entry_Points_Reject_A_Null_State()
        {
            Assert.Throws<ArgumentNullException>(() => StateInvariants.Check(null!));
            Assert.Throws<ArgumentNullException>(() => StateInvariants.Collect(null!));
        }

        [Fact]
        public void Cloning_A_Broken_State_Preserves_The_Same_Violations()
        {
            // Clone must be faithful, not corrective: the engine asserts invariants after
            // mutating a clone, so a clone that quietly repaired a fault would hide bugs.
            GameState state = MatchStates.Empty();
            MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Board, attack: 1, health: 3)
                .CurrentHealth = 0;

            IReadOnlyList<InvariantViolation> original = StateInvariants.Collect(state);
            IReadOnlyList<InvariantViolation> clone = StateInvariants.Collect(state.Clone());

            Assert.Equal(original.Count, clone.Count);
            for (int i = 0; i < original.Count; i++)
            {
                Assert.Equal(original[i].Kind, clone[i].Kind);
                Assert.Equal(original[i].Side, clone[i].Side);
                Assert.Equal(original[i].InstanceId, clone[i].InstanceId);
            }
        }
    }
}
