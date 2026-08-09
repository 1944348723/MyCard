using MyCard.Core.Cards;
using MyCard.Core.Match;
using MyCard.Core.Rng;

namespace MyCard.Core.Tests.Fakes
{
    /// <summary>
    /// Builds <see cref="GameState"/> fixtures for the match state tests.
    /// </summary>
    /// <remarks>
    /// Hand-assembled rather than produced by <c>MatchFactory.CreateMatch</c> on purpose:
    /// these fixtures reach past the engine and write zones directly, including states no
    /// legal play could reach, which is exactly what the invariant checker has to cope with.
    /// Its whole job is to catch a state some code path assembled wrongly. Opening states
    /// built the legitimate way are covered by <c>MatchFactoryTests</c>.
    /// </remarks>
    internal static class MatchStates
    {
        public const string MinionCardId = "neutral_river_croc";
        public const string SpellCardId = "mage_fireball";
        public const string CoinCardId = MatchCards.CoinCardId;
        public const string FirstHeroPowerCardId = "warrior_armor_up";
        public const string SecondHeroPowerCardId = "mage_fireblast";

        /// <summary>An empty but well-formed state: two heroes at full health, no cards anywhere.</summary>
        public static GameState Empty(string matchId = "match-1", ulong seed = 20240617UL)
        {
            var first = new PlayerState(
                PlayerSide.First,
                new HeroState(PlayerSide.First, HeroClass.Warrior, FirstHeroPowerCardId));
            var second = new PlayerState(
                PlayerSide.Second,
                new HeroState(PlayerSide.Second, HeroClass.Mage, SecondHeroPowerCardId));

            return new GameState(matchId, new MatchRandom(seed), first, second);
        }

        /// <summary>
        /// A state with cards in every zone on both sides, mana part-spent and a couple of
        /// status flags set, so a clone or a comparison has something to get wrong.
        /// </summary>
        public static GameState Populated()
        {
            GameState state = Empty();

            for (int s = 0; s < 2; s++)
            {
                PlayerSide side = s == 0 ? PlayerSide.First : PlayerSide.Second;
                PlayerState player = state.PlayerOf(side);

                player.ManaCrystals = 4;
                player.AvailableMana = 3;
                player.BonusMana = 1;
                player.FatigueCount = 1;
                player.HeroPowerUsesThisTurn = 1;
                player.MulliganSubmitted = true;
                player.Hero.CurrentHealth = 27;
                player.Hero.Armor = 2;

                AddCard(state, side, ZoneKind.Hand);
                AddCard(state, side, ZoneKind.Hand, SpellCardId, attack: 0, health: 0);

                CardInstance taunter = AddCard(state, side, ZoneKind.Board, attack: 3, health: 5);
                taunter.Status = StatusFlags.Taunt;
                taunter.CanAttack = true;

                CardInstance charger = AddCard(state, side, ZoneKind.Board, attack: 2, health: 1);
                charger.Status = StatusFlags.Charge;
                charger.AttacksThisTurn = 1;

                AddCard(state, side, ZoneKind.DrawPile);
                AddCard(state, side, ZoneKind.DrawPile, SpellCardId, attack: 0, health: 0);

                // A minion that already died: it rests here at 0 health, which the board-only
                // health invariant must not flag.
                AddCard(state, side, ZoneKind.Graveyard, attack: 1, health: 0);
            }

            state.Phase = MatchPhase.Action;
            state.CurrentTurn = PlayerSide.Second;
            state.TurnNumber = 4;
            state.MatchClockMs = 91_000L;
            state.PhaseDeadlineMs = 166_000L;

            // Move the random stream off its starting position so a clone that re-seeded
            // instead of copying would be caught.
            state.Random.NextUInt32();

            return state;
        }

        /// <summary>
        /// Creates a card instance through the state's counters and appends it to
        /// <paramref name="zone"/>.
        /// </summary>
        public static CardInstance AddCard(
            GameState state,
            PlayerSide side,
            ZoneKind zone,
            string cardId = MinionCardId,
            int attack = 2,
            int health = 3,
            bool isCoin = false)
        {
            CardInstance card = NewCard(state, side, zone, cardId, attack, health, isCoin);
            state.PlayerOf(side).ZoneList(zone).Add(card);
            return card;
        }

        /// <summary>
        /// Creates a card instance without filing it into a zone, for fixtures that need to
        /// put it somewhere inconsistent on purpose.
        /// </summary>
        public static CardInstance NewCard(
            GameState state,
            PlayerSide side,
            ZoneKind zone,
            string cardId = MinionCardId,
            int attack = 2,
            int health = 3,
            bool isCoin = false)
        {
            return new CardInstance(
                state.AllocateInstanceId(),
                cardId,
                side,
                zone,
                state.AllocateZoneEntrySeq(),
                attack,
                health,
                isCoin);
        }
    }
}
