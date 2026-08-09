using System;
using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Match;
using MyCard.Core.Rng;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the match state data structures (task 5.1).
    /// The engine speculates on <c>Clone()</c> and swaps the result in only when an action is
    /// accepted, so a shallow copy would let a rejected action leak changes into the live
    /// state (Requirement 10.3); and replay verification compares states field for field
    /// (Requirement 15.6), so <c>StructuralEquals</c> must not overlook a field. These cover
    /// both.
    /// </summary>
    public class GameStateTests
    {
        [Fact]
        public void Clone_Is_Structurally_Equal_To_The_Original()
        {
            GameState original = MatchStates.Populated();

            GameState clone = original.Clone();

            Assert.True(original.StructuralEquals(clone));
            Assert.True(clone.StructuralEquals(original));
        }

        [Fact]
        public void Clone_Copies_Every_Card_Rather_Than_Sharing_It()
        {
            GameState original = MatchStates.Populated();

            GameState clone = original.Clone();

            for (int s = 0; s < 2; s++)
            {
                PlayerSide side = s == 0 ? PlayerSide.First : PlayerSide.Second;
                Assert.NotSame(original.PlayerOf(side), clone.PlayerOf(side));
                Assert.NotSame(original.PlayerOf(side).Hero, clone.PlayerOf(side).Hero);

                foreach (ZoneKind zone in MatchLimits.AllZones)
                {
                    List<CardInstance> before = original.PlayerOf(side).ZoneList(zone);
                    List<CardInstance> after = clone.PlayerOf(side).ZoneList(zone);

                    Assert.NotSame(before, after);
                    Assert.Equal(before.Count, after.Count);
                    for (int i = 0; i < before.Count; i++)
                    {
                        Assert.NotSame(before[i], after[i]);
                        Assert.True(before[i].FieldsEqual(after[i]));
                    }
                }
            }
        }

        [Fact]
        public void Mutating_A_Clone_Never_Touches_The_Original()
        {
            GameState original = MatchStates.Populated();
            GameState reference = original.Clone();

            GameState clone = original.Clone();
            clone.Phase = MatchPhase.Finished;
            clone.CurrentTurn = PlayerSide.First;
            clone.TurnNumber = 99;
            clone.MatchClockMs = 1_000_000L;
            clone.PhaseDeadlineMs = 2_000_000L;
            clone.Outcome = MatchOutcome.Draw;
            clone.EndReason = EndReason.BothHeroesDown;
            clone.First.ManaCrystals = 10;
            clone.First.AvailableMana = 10;
            clone.First.BonusMana = 0;
            clone.First.FatigueCount = 7;
            clone.First.HeroPowerUsesThisTurn = 0;
            clone.First.IsDisconnected = true;
            clone.First.Hero.CurrentHealth = 1;
            clone.First.Hero.Armor = 0;
            clone.First.Board[0].CurrentHealth = 1;
            clone.First.Board[0].Status = StatusFlags.None;
            clone.First.Hand.Clear();
            clone.Second.Board.Clear();
            clone.Second.DrawPile.RemoveAt(0);
            MatchStates.AddCard(clone, PlayerSide.Second, ZoneKind.Hand);
            clone.Random.NextUInt32();

            // The original must still match the snapshot taken before the clone was touched.
            Assert.True(original.StructuralEquals(reference));
            Assert.False(original.StructuralEquals(clone));
        }

        [Fact]
        public void Clone_Copies_The_Random_Stream_Position_Without_Advancing_It()
        {
            GameState original = MatchStates.Populated();

            GameState clone = original.Clone();
            for (int i = 0; i < 50; i++)
            {
                clone.Random.NextUInt32();
            }

            // Drawing 50 values from the clone left the original's stream where it was, which
            // is what keeps a rejected action from consuming randomness (Requirement 10.3).
            GameState untouched = MatchStates.Populated();
            Assert.True(original.Random.StateEquals(untouched.Random));
            Assert.False(original.StructuralEquals(clone));
        }

        [Fact]
        public void Clone_Continues_The_Id_Counters_Instead_Of_Reminting()
        {
            GameState original = MatchStates.Populated();
            int nextId = original.NextInstanceId;
            int nextSeq = original.NextZoneEntrySeq;

            GameState clone = original.Clone();

            Assert.Equal(nextId, clone.NextInstanceId);
            Assert.Equal(nextSeq, clone.NextZoneEntrySeq);

            // A card minted on the clone gets the ID the original would have handed out, so a
            // replay of the same inputs numbers cards identically (Requirement 4.9).
            CardInstance minted = MatchStates.AddCard(clone, PlayerSide.First, ZoneKind.Hand);
            Assert.Equal(nextId, minted.InstanceId);
            Assert.Equal(nextSeq, minted.ZoneEntrySeq);
        }

        [Fact]
        public void Instance_Ids_And_Zone_Entry_Sequences_Are_Monotonic_And_Unique()
        {
            GameState state = MatchStates.Empty();
            var ids = new HashSet<int>();
            int previousSeq = 0;

            for (int i = 0; i < 30; i++)
            {
                CardInstance card = MatchStates.AddCard(state, PlayerSide.First, ZoneKind.DrawPile);

                Assert.True(ids.Add(card.InstanceId), "Instance IDs must never repeat.");
                Assert.True(card.ZoneEntrySeq > previousSeq, "Zone entry sequences must increase.");
                Assert.False(
                    MatchLimits.IsHeroInstanceId(card.InstanceId),
                    "A card must never take a reserved hero instance ID.");

                previousSeq = card.ZoneEntrySeq;
            }
        }

        [Fact]
        public void StructuralEquals_Is_Reflexive_And_Rejects_Null()
        {
            GameState state = MatchStates.Populated();

            Assert.True(state.StructuralEquals(state));
            Assert.False(state.StructuralEquals(null));
        }

        [Fact]
        public void Two_Independently_Built_Identical_States_Are_Structurally_Equal()
        {
            // Equality is by value, not by reference: replay builds a second state from the
            // same seed and inputs and compares it against the logged one.
            Assert.True(MatchStates.Populated().StructuralEquals(MatchStates.Populated()));
        }

        /// <summary>
        /// Every mutation below changes exactly one field of an otherwise identical state, so
        /// each case pins down one field <c>StructuralEquals</c> must be reading. A field
        /// left out of the comparison shows up here as a state that compares equal after
        /// being changed.
        /// </summary>
        public static TheoryData<string> MutationNames()
        {
            var names = new TheoryData<string>();
            foreach (string name in Mutations.Keys)
            {
                names.Add(name);
            }

            return names;
        }

        private static readonly Dictionary<string, Action<GameState>> Mutations =
            new Dictionary<string, Action<GameState>>(StringComparer.Ordinal)
            {
                { "Phase", s => s.Phase = MatchPhase.Finished },
                { "CurrentTurn", s => s.CurrentTurn = PlayerSide.First },
                { "TurnNumber", s => s.TurnNumber += 1 },
                { "MatchClockMs", s => s.MatchClockMs += 1L },
                { "PhaseDeadlineMs", s => s.PhaseDeadlineMs += 1L },
                { "Outcome", s => s.Outcome = MatchOutcome.FirstWins },
                { "EndReason", s => s.EndReason = EndReason.Concede },
                { "RandomStreamPosition", s => s.Random.NextUInt32() },
                { "NextInstanceId", s => s.AllocateInstanceId() },
                { "NextZoneEntrySeq", s => s.AllocateZoneEntrySeq() },

                { "ManaCrystals", s => s.First.ManaCrystals += 1 },
                { "AvailableMana", s => s.First.AvailableMana -= 1 },
                { "BonusMana", s => s.First.BonusMana += 1 },
                { "FatigueCount", s => s.First.FatigueCount += 1 },
                { "HeroPowerUsesThisTurn", s => s.First.HeroPowerUsesThisTurn = 0 },
                { "MulliganSubmitted", s => s.First.MulliganSubmitted = false },
                { "IsDisconnected", s => s.First.IsDisconnected = true },

                { "HeroCurrentHealth", s => s.First.Hero.CurrentHealth -= 1 },
                { "HeroMaxHealth", s => s.First.Hero.MaxHealth += 1 },
                { "HeroArmor", s => s.First.Hero.Armor += 1 },

                { "CardZone", s => s.First.Hand[0].Zone = ZoneKind.Graveyard },
                { "CardZoneEntrySeq", s => s.First.Hand[0].ZoneEntrySeq += 1 },
                { "CardCurrentAttack", s => s.First.Board[0].CurrentAttack += 1 },
                { "CardCurrentHealth", s => s.First.Board[0].CurrentHealth -= 1 },
                { "CardMaxHealth", s => s.First.Board[0].MaxHealth += 1 },
                { "CardAttacksThisTurn", s => s.First.Board[0].AttacksThisTurn += 1 },
                { "CardCanAttack", s => s.First.Board[0].CanAttack = !s.First.Board[0].CanAttack },
                { "CardStatus", s => s.First.Board[0].Status |= StatusFlags.Charge },

                { "HandCount", s => s.First.Hand.RemoveAt(0) },
                { "BoardCount", s => s.First.Board.RemoveAt(0) },
                { "DrawPileCount", s => s.First.DrawPile.RemoveAt(0) },
                { "GraveyardCount", s => s.First.Graveyard.RemoveAt(0) },
                {
                    "BoardOrder",
                    s =>
                    {
                        // Same cards, swapped left-to-right: board index is the rules-visible
                        // layout (Requirement 6.1), so this is a different state.
                        CardInstance head = s.First.Board[0];
                        s.First.Board[0] = s.First.Board[1];
                        s.First.Board[1] = head;
                    }
                },
                {
                    "DrawPileOrder",
                    s =>
                    {
                        // Index 0 is the top of the deck, so the order decides what is drawn
                        // next (Requirement 5.3).
                        CardInstance top = s.First.DrawPile[0];
                        s.First.DrawPile[0] = s.First.DrawPile[1];
                        s.First.DrawPile[1] = top;
                    }
                },
                { "SecondSideCard", s => s.Second.Board[0].CurrentHealth -= 1 },
                { "SecondSideHero", s => s.Second.Hero.Armor += 1 }
            };

        [Theory]
        [MemberData(nameof(MutationNames))]
        public void StructuralEquals_Detects_A_Change_To_Any_Field(string mutation)
        {
            GameState original = MatchStates.Populated();
            GameState changed = MatchStates.Populated();

            Assert.True(
                original.StructuralEquals(changed),
                "The two fixtures must start out equal, otherwise this proves nothing.");

            Mutations[mutation](changed);

            Assert.False(
                original.StructuralEquals(changed),
                "StructuralEquals overlooked a change to " + mutation + ".");
            Assert.False(changed.StructuralEquals(original), "Comparison must be symmetric.");
        }

        [Fact]
        public void StructuralEquals_Compares_MatchId_And_Seed()
        {
            GameState a = MatchStates.Empty("match-a", 1UL);

            Assert.False(a.StructuralEquals(MatchStates.Empty("match-b", 1UL)));
            Assert.False(a.StructuralEquals(MatchStates.Empty("match-a", 2UL)));
            Assert.True(a.StructuralEquals(MatchStates.Empty("match-a", 1UL)));
        }

        [Fact]
        public void Seed_Is_Reported_From_The_Random_Source()
        {
            GameState state = MatchStates.Empty("match-1", 4242UL);

            Assert.Equal(4242UL, state.Seed);
        }

        [Fact]
        public void Heroes_Start_At_Thirty_Health_With_No_Armor()
        {
            // Requirement 4.1's opening values, which CreateMatch (task 5.2) relies on.
            GameState state = MatchStates.Empty();

            foreach (PlayerSide side in new[] { PlayerSide.First, PlayerSide.Second })
            {
                HeroState hero = state.PlayerOf(side).Hero;
                Assert.Equal(MatchLimits.HeroStartingHealth, hero.CurrentHealth);
                Assert.Equal(MatchLimits.HeroStartingHealth, hero.MaxHealth);
                Assert.Equal(0, hero.Armor);
                Assert.False(hero.IsDown);
                Assert.Equal(side, hero.Owner);
                Assert.Equal(MatchLimits.HeroInstanceIdOf(side), hero.InstanceId);
            }

            Assert.NotEqual(state.First.Hero.InstanceId, state.Second.Hero.InstanceId);
        }

        [Fact]
        public void Lookups_Find_Cards_And_Heroes_By_Instance_Id()
        {
            GameState state = MatchStates.Populated();
            CardInstance card = state.Second.Board[1];

            Assert.Same(card, state.FindInstance(card.InstanceId));
            Assert.Same(state.First.Hero, state.FindHero(MatchLimits.FirstHeroInstanceId));
            Assert.Same(state.Second.Hero, state.FindHero(MatchLimits.SecondHeroInstanceId));
            Assert.Null(state.FindHero(card.InstanceId));
            Assert.Null(state.FindInstance(MatchLimits.FirstHeroInstanceId));
            Assert.Null(state.FindInstance(999_999));
        }

        [Fact]
        public void Spendable_Mana_Adds_The_Coins_Bonus_To_Crystal_Mana()
        {
            // The split is what keeps "available mana never exceeds the crystal cap"
            // (Requirement 7.13) true after the Coin is played (Requirement 4.5).
            GameState state = MatchStates.Empty();
            state.First.ManaCrystals = 3;
            state.First.AvailableMana = 3;
            state.First.BonusMana = 1;

            Assert.Equal(4, state.First.SpendableMana);
            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void Opponent_And_Current_Player_Resolve_Both_Ways()
        {
            GameState state = MatchStates.Empty();
            state.CurrentTurn = PlayerSide.Second;

            Assert.Same(state.Second, state.CurrentPlayer);
            Assert.Same(state.Second, state.OpponentOf(PlayerSide.First));
            Assert.Same(state.First, state.OpponentOf(PlayerSide.Second));
            Assert.Equal(PlayerSide.Second, MatchLimits.Opponent(PlayerSide.First));
            Assert.Equal(PlayerSide.First, MatchLimits.Opponent(PlayerSide.Second));
        }

        [Fact]
        public void A_New_State_Starts_In_The_Mulligan_Phase_Before_Turn_One()
        {
            GameState state = MatchStates.Empty();

            Assert.Equal(MatchPhase.Mulligan, state.Phase);
            Assert.Equal(0, state.TurnNumber);
            Assert.Equal(MatchOutcome.None, state.Outcome);
            Assert.Equal(EndReason.None, state.EndReason);
            Assert.False(state.IsFinished);
        }

        [Fact]
        public void Constructor_Rejects_A_Missing_Match_Id_Or_Random_Source()
        {
            var first = new PlayerState(
                PlayerSide.First,
                new HeroState(PlayerSide.First, HeroClass.Warrior, MatchStates.FirstHeroPowerCardId));
            var second = new PlayerState(
                PlayerSide.Second,
                new HeroState(PlayerSide.Second, HeroClass.Mage, MatchStates.SecondHeroPowerCardId));

            Assert.Throws<ArgumentException>(
                () => new GameState("  ", new MatchRandom(1UL), first, second));
            Assert.Throws<ArgumentNullException>(() => new GameState("m", null!, first, second));
        }

        [Fact]
        public void Constructor_Rejects_Sides_Given_In_The_Wrong_Slots()
        {
            var first = new PlayerState(
                PlayerSide.First,
                new HeroState(PlayerSide.First, HeroClass.Warrior, MatchStates.FirstHeroPowerCardId));
            var second = new PlayerState(
                PlayerSide.Second,
                new HeroState(PlayerSide.Second, HeroClass.Mage, MatchStates.SecondHeroPowerCardId));

            Assert.Throws<ArgumentException>(
                () => new GameState("m", new MatchRandom(1UL), second, first));
        }

        [Fact]
        public void A_Player_State_Rejects_A_Hero_Belonging_To_The_Other_Side()
        {
            var strayHero = new HeroState(
                PlayerSide.Second, HeroClass.Mage, MatchStates.SecondHeroPowerCardId);

            Assert.Throws<ArgumentException>(() => new PlayerState(PlayerSide.First, strayHero));
        }

        [Fact]
        public void A_Card_Instance_May_Not_Take_A_Reserved_Hero_Id()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new CardInstance(
                    MatchLimits.FirstHeroInstanceId,
                    MatchStates.MinionCardId,
                    PlayerSide.First,
                    ZoneKind.Hand,
                    1,
                    2,
                    3));
        }

        [Fact]
        public void A_Card_Instance_Starts_Unable_To_Attack_With_Full_Health()
        {
            GameState state = MatchStates.Empty();

            CardInstance card = MatchStates.AddCard(
                state, PlayerSide.First, ZoneKind.Board, attack: 2, health: 3);

            Assert.Equal(3, card.CurrentHealth);
            Assert.Equal(3, card.MaxHealth);
            Assert.Equal(0, card.AttacksThisTurn);
            Assert.False(card.CanAttack);
            Assert.Equal(StatusFlags.None, card.Status);
            Assert.False(card.HasStatus(StatusFlags.Taunt));
            Assert.False(card.IsDead);
            Assert.False(card.IsCoin);
        }

        [Fact]
        public void Status_Flags_Are_Tested_Individually()
        {
            GameState state = MatchStates.Empty();
            CardInstance card = MatchStates.AddCard(state, PlayerSide.First, ZoneKind.Board);

            card.Status = StatusFlags.Taunt | StatusFlags.Charge;

            Assert.True(card.HasStatus(StatusFlags.Taunt));
            Assert.True(card.HasStatus(StatusFlags.Charge));
            Assert.True(MatchLimits.IsDefinedStatusFlags(card.Status));
        }

        [Fact]
        public void Zone_Capacities_Match_The_Requirement_Bounds()
        {
            Assert.Equal(MatchLimits.MaxHandCards, MatchLimits.CapacityOf(ZoneKind.Hand));
            Assert.Equal(MatchLimits.MaxBoardMinions, MatchLimits.CapacityOf(ZoneKind.Board));
            Assert.Null(MatchLimits.CapacityOf(ZoneKind.DrawPile));
            Assert.Null(MatchLimits.CapacityOf(ZoneKind.Graveyard));
        }
    }
}
