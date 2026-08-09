using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using MyCard.Core.Match;
using MyCard.Core.Rng;
using MyCard.Core.Rules;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="MatchFactory.CreateMatch(MatchSetup)"/> (task 5.2), covering
    /// Requirements 4.1 through 4.5.
    /// </summary>
    /// <remarks>
    /// The card multiset conservation of Requirement 4.2 is asserted over hand plus draw pile
    /// together rather than over the pile alone: by the time the state is observable the
    /// opening draw has already moved cards across, so the deck's 30 cards are only
    /// recoverable from the union. The compensation card is excluded from that comparison
    /// precisely because Requirement 4.5 says it does not come from the deck.
    /// </remarks>
    public class MatchFactoryTests
    {
        private static GameState Create(ulong seed = 20240617UL)
        {
            return MatchFactory.CreateMatch(MatchSetups.Setup(seed));
        }

        /// <summary>The 30 card IDs a deck expands to, one entry per copy.</summary>
        private static List<string> ExpectedCardIds(Deck deck)
        {
            var ids = new List<string>();
            foreach (DeckEntry entry in deck.Entries)
            {
                for (int i = 0; i < entry.Copies; i++)
                {
                    ids.Add(entry.CardId);
                }
            }

            return ids;
        }

        private static List<string> SortedIds(IEnumerable<string> ids)
        {
            return ids.OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        [Fact]
        public void Both_Heroes_Start_At_30_Health_No_Armor_And_No_Mana()
        {
            GameState state = Create();

            foreach (PlayerSide side in new[] { PlayerSide.First, PlayerSide.Second })
            {
                PlayerState player = state.PlayerOf(side);

                Assert.Equal(MatchLimits.HeroStartingHealth, player.Hero.CurrentHealth);
                Assert.Equal(MatchLimits.HeroStartingHealth, player.Hero.MaxHealth);
                Assert.Equal(0, player.Hero.Armor);
                Assert.False(player.Hero.IsDown);

                Assert.Equal(0, player.ManaCrystals);
                Assert.Equal(0, player.AvailableMana);
                Assert.Equal(0, player.BonusMana);
                Assert.Equal(0, player.SpendableMana);
            }
        }

        [Fact]
        public void Each_Hero_Carries_The_Hero_Power_Of_Its_Deck_Class()
        {
            GameState state = MatchFactory.CreateMatch(MatchSetups.Setup(), out PlayerSide sideOfA);

            PlayerState playerA = state.PlayerOf(sideOfA);
            PlayerState playerB = state.OpponentOf(sideOfA);

            Assert.Equal(MatchSetups.ClassA, playerA.Hero.Class);
            Assert.Equal(MatchSetups.HeroPowerA, playerA.Hero.HeroPowerCardId);
            Assert.Equal(MatchSetups.ClassB, playerB.Hero.Class);
            Assert.Equal(MatchSetups.HeroPowerB, playerB.Hero.HeroPowerCardId);
        }

        [Fact]
        public void Hero_Power_Resolution_Requires_Exactly_One_Per_Class()
        {
            CardPool pool = MatchSetups.Pool();

            Assert.Equal(
                MatchSetups.HeroPowerA, MatchFactory.ResolveHeroPowerCardId(pool, MatchSetups.ClassA));

            // Neutral has no hero power in the pool, and neither has an unused class.
            Assert.Throws<ArgumentException>(
                () => MatchFactory.ResolveHeroPowerCardId(pool, HeroClass.Neutral));
            Assert.Throws<ArgumentException>(
                () => MatchFactory.ResolveHeroPowerCardId(pool, HeroClass.Priest));

            var twoPowers = new CardPool(pool.Cards.Append(new CardDefinition(
                "warrior_hero_power_other", "另一个", string.Empty, 2, CardType.HeroPower,
                Rarity.Basic, MatchSetups.ClassA, "hero_power.warrior.other")));
            Assert.Throws<ArgumentException>(
                () => MatchFactory.ResolveHeroPowerCardId(twoPowers, MatchSetups.ClassA));
        }

        [Fact]
        public void Hand_Plus_Draw_Pile_Is_Exactly_The_Deck_Expanded_To_30_Cards()
        {
            MatchSetup setup = MatchSetups.Setup();
            GameState state = MatchFactory.CreateMatch(setup, out PlayerSide sideOfA);

            foreach (MatchPlayerLabel label in new[] { MatchPlayerLabel.A, MatchPlayerLabel.B })
            {
                PlayerSide side = label == MatchPlayerLabel.A
                    ? sideOfA
                    : MatchLimits.Opponent(sideOfA);
                PlayerState player = state.PlayerOf(side);

                // The compensation card is not from the deck (Requirement 4.5).
                List<string> dealt = player.Hand.Where(c => !c.IsCoin).Select(c => c.CardId)
                    .Concat(player.DrawPile.Select(c => c.CardId)).ToList();

                Assert.Equal(DeckLimits.RequiredTotalCopies, dealt.Count);
                Assert.Equal(SortedIds(ExpectedCardIds(setup.DeckOf(label))), SortedIds(dealt));
            }
        }

        [Fact]
        public void Opening_Draw_Leaves_3_And_27_For_First_And_5_And_26_For_Second()
        {
            GameState state = Create();

            PlayerState first = state.First;
            PlayerState second = state.Second;

            Assert.Equal(MatchLimits.FirstPlayerOpeningDrawCount, first.Hand.Count);
            Assert.Equal(27, first.DrawPile.Count);

            // 4 drawn plus the compensation card (Requirement 4.5), off a pile of 26.
            Assert.Equal(MatchLimits.SecondPlayerOpeningDrawCount + 1, second.Hand.Count);
            Assert.Equal(26, second.DrawPile.Count);
        }

        [Fact]
        public void Only_The_Second_Player_Holds_A_Single_Compensation_Card()
        {
            GameState state = Create();

            Assert.DoesNotContain(state.First.Hand, c => c.IsCoin);

            CardInstance coin = Assert.Single(state.Second.Hand, c => c.IsCoin);
            Assert.Equal(MatchCards.CoinCardId, coin.CardId);
            Assert.Equal(PlayerSide.Second, coin.Owner);
            Assert.Equal(ZoneKind.Hand, coin.Zone);

            // The compensation card exists nowhere else, in particular not in either pile.
            foreach (PlayerSide side in new[] { PlayerSide.First, PlayerSide.Second })
            {
                PlayerState player = state.PlayerOf(side);
                Assert.DoesNotContain(player.DrawPile, c => c.IsCoin);
                Assert.DoesNotContain(player.Graveyard, c => c.IsCoin);
                Assert.DoesNotContain(player.Board, c => c.IsCoin);
            }
        }

        [Fact]
        public void Boards_And_Graveyards_Start_Empty_And_Every_Instance_Id_Is_Unique()
        {
            GameState state = Create();

            var ids = new List<int>();
            foreach (PlayerSide side in new[] { PlayerSide.First, PlayerSide.Second })
            {
                PlayerState player = state.PlayerOf(side);
                Assert.Empty(player.Board);
                Assert.Empty(player.Graveyard);

                foreach (ZoneKind zone in MatchLimits.AllZones)
                {
                    foreach (CardInstance card in player.ZoneList(zone))
                    {
                        Assert.Equal(zone, card.Zone);
                        Assert.Equal(side, card.Owner);
                        ids.Add(card.InstanceId);
                    }
                }
            }

            Assert.Equal(61, ids.Count); // 30 + 30 dealt, plus the compensation card.
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.DoesNotContain(MatchLimits.FirstHeroInstanceId, ids);
            Assert.DoesNotContain(MatchLimits.SecondHeroInstanceId, ids);
            Assert.True(StateInvariants.Check(state));
        }

        [Fact]
        public void Minion_Instances_Carry_Their_Definition_Stats()
        {
            MatchSetup setup = MatchSetups.Setup();
            GameState state = MatchFactory.CreateMatch(setup);

            foreach (PlayerSide side in new[] { PlayerSide.First, PlayerSide.Second })
            {
                PlayerState player = state.PlayerOf(side);
                foreach (CardInstance card in player.Hand.Concat(player.DrawPile))
                {
                    if (card.IsCoin)
                    {
                        continue;
                    }

                    CardDefinition definition = setup.Pool.GetById(card.CardId);
                    Assert.Equal(definition.BaseAttack ?? 0, card.CurrentAttack);
                    Assert.Equal(definition.BaseHealth ?? 0, card.CurrentHealth);
                    Assert.Equal(definition.BaseHealth ?? 0, card.MaxHealth);
                    Assert.Equal(StatusFlags.None, card.Status);
                    Assert.False(card.CanAttack);
                    Assert.Equal(0, card.AttacksThisTurn);
                }
            }
        }

        [Fact]
        public void The_Match_Starts_In_The_Mulligan_Phase_At_Turn_Zero()
        {
            GameState state = Create();

            Assert.Equal(MatchPhase.Mulligan, state.Phase);
            Assert.Equal(0, state.TurnNumber);
            Assert.Equal(0L, state.MatchClockMs);
            Assert.Equal(MatchOutcome.None, state.Outcome);
            Assert.Equal(EndReason.None, state.EndReason);
            Assert.False(state.IsFinished);
            Assert.Equal("match-1", state.MatchId);
            Assert.Equal(20240617UL, state.Seed);
        }

        [Fact]
        public void The_Same_Seed_And_Decks_Produce_A_Field_For_Field_Equal_State()
        {
            GameState a = MatchFactory.CreateMatch(MatchSetups.Setup(4242UL), out PlayerSide sideA);
            GameState b = MatchFactory.CreateMatch(MatchSetups.Setup(4242UL), out PlayerSide sideB);

            Assert.Equal(sideA, sideB);
            Assert.True(a.StructuralEquals(b));
        }

        [Fact]
        public void A_Different_Seed_Produces_A_Different_Shuffle()
        {
            GameState a = Create(1UL);
            GameState b = Create(2UL);

            Assert.False(a.StructuralEquals(b));
        }

        [Fact]
        public void The_Draw_Pile_Is_Shuffled_Rather_Than_Left_In_Deck_Order()
        {
            // The odds of a fair shuffle reproducing deck order are 1 in 30!/2^15, so a pile
            // whose remaining cards still follow it means the shuffle never ran.
            MatchSetup setup = MatchSetups.Setup();
            GameState state = MatchFactory.CreateMatch(setup, out PlayerSide sideOfA);

            List<string> deckOrder = ExpectedCardIds(setup.DeckA);
            List<string> dealtOrder = state.PlayerOf(sideOfA).Hand.Select(c => c.CardId)
                .Concat(state.PlayerOf(sideOfA).DrawPile.Select(c => c.CardId)).ToList();

            Assert.NotEqual(deckOrder, dealtOrder);
        }

        [Fact]
        public void Both_Sides_Get_Chosen_As_First_Player_Across_Seeds()
        {
            int aWentFirst = 0;
            const int trials = 200;
            for (ulong seed = 0; seed < trials; seed++)
            {
                MatchFactory.CreateMatch(MatchSetups.Setup(seed), out PlayerSide sideOfA);
                if (sideOfA == PlayerSide.First)
                {
                    aWentFirst++;
                }
            }

            // Requirement 4.3 asks for exactly 50%; the distribution itself is asserted over
            // 10000 seeds by the AI self-play example tests (task 10.8). Here it is enough
            // that neither side is hard-wired.
            Assert.InRange(aWentFirst, 1, trials - 1);
        }

        [Fact]
        public void The_First_Player_Choice_Consumes_The_Random_Stream_Before_The_Shuffles()
        {
            // The coin flip is the very first draw of the match, so it must agree with a fresh
            // generator on the same seed. This pins the draw order Requirement 4.9 depends on.
            for (ulong seed = 0; seed < 32; seed++)
            {
                var reference = new MatchRandom(seed);
                PlayerSide expected = reference.NextBool() ? PlayerSide.First : PlayerSide.Second;

                MatchFactory.CreateMatch(MatchSetups.Setup(seed), out PlayerSide sideOfA);

                Assert.Equal(expected, sideOfA);
            }
        }

        [Fact]
        public void A_Deck_That_Is_Not_30_Cards_Is_Rejected()
        {
            CardPool pool = MatchSetups.Pool();
            Deck full = MatchSetups.Deck(MatchSetups.ClassA);
            Deck short29 = full.WithEntries(
                full.Entries.Take(14).Append(new DeckEntry("wa_card_14", 1)));
            Assert.Equal(29, short29.TotalCopies);

            Assert.Throws<ArgumentException>(() => MatchFactory.CreateMatch(
                new MatchSetup("m", 1UL, pool, short29, MatchSetups.Deck(MatchSetups.ClassB))));
            Assert.Throws<ArgumentException>(() => MatchFactory.CreateMatch(
                new MatchSetup("m", 1UL, pool, MatchSetups.Deck(MatchSetups.ClassA), short29)));
        }

        [Fact]
        public void A_Deck_Naming_A_Card_Outside_The_Pool_Is_Rejected()
        {
            CardPool pool = MatchSetups.Pool();
            Deck deck = MatchSetups.Deck(MatchSetups.ClassA);
            Deck withGhost = deck.WithEntries(
                deck.Entries.Take(14).Append(new DeckEntry("ghost_card", 2)));

            Assert.Throws<ArgumentException>(() => MatchFactory.CreateMatch(
                new MatchSetup("m", 1UL, pool, withGhost, MatchSetups.Deck(MatchSetups.ClassB))));
        }

        [Fact]
        public void Setup_And_Factory_Reject_Null_Arguments()
        {
            CardPool pool = MatchSetups.Pool();
            Deck deck = MatchSetups.Deck(MatchSetups.ClassA);

            Assert.Throws<ArgumentNullException>(() => MatchFactory.CreateMatch(null!));
            Assert.Throws<ArgumentException>(() => new MatchSetup(" ", 1UL, pool, deck, deck));
            Assert.Throws<ArgumentNullException>(() => new MatchSetup("m", 1UL, null!, deck, deck));
            Assert.Throws<ArgumentNullException>(() => new MatchSetup("m", 1UL, pool, null!, deck));
            Assert.Throws<ArgumentNullException>(() => new MatchSetup("m", 1UL, pool, deck, null!));
            Assert.Throws<ArgumentNullException>(
                () => MatchFactory.ResolveHeroPowerCardId(null!, HeroClass.Mage));
        }

        [Fact]
        public void The_Compensation_Card_Definition_Costs_Nothing()
        {
            CardDefinition coin = MatchCards.CoinDefinition();

            Assert.Equal(MatchCards.CoinCardId, coin.CardId);
            Assert.Equal(0, coin.ManaCost);
            Assert.Equal(CardType.Spell, coin.Type);
            Assert.Equal(HeroClass.Neutral, coin.Class);

            // It is minted by the engine, never dealt from a pool (Requirement 4.5), so it must
            // not be a collectible card in the pool the decks are built from.
            Assert.False(MatchSetups.Pool().Contains(MatchCards.CoinCardId));
        }
    }
}
