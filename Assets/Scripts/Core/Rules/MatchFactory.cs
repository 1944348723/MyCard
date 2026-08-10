#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using MyCard.Core.Match;
using MyCard.Core.Rng;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// Builds the opening <see cref="GameState"/> of a match (Requirement 4): two heroes at
    /// 30 health with no mana, both decks expanded into 30 uniquely identified card instances
    /// and shuffled, a first player chosen by a fair coin flip, the opening hands drawn, and
    /// the mana crystal compensation card handed to the second player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every random decision is drawn from the state's own <see cref="MatchRandom"/>, in a
    /// fixed order: the coin flip first, then A's shuffle, then B's. That order is part of the
    /// contract, not an implementation detail — Requirement 4.9 asks the same seed and inputs
    /// to replay field for field, which only holds while the draws happen in the same
    /// sequence. Nothing here reads a clock, a GUID or a global random source.
    /// </para>
    /// <para>
    /// <see cref="RulesEngine.CreateMatch(MatchSetup)"/> composes the two, so the factory knows
    /// nothing about the phase rules and the phase rules know nothing about the factory.
    /// Consequently the state this returns is not yet ready to receive inputs — go through the
    /// engine rather than calling this directly.
    /// </para>
    /// </remarks>
    public static class MatchFactory
    {
        /// <summary>
        /// The opening state of the match described by <paramref name="setup"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="setup"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// A deck does not hold exactly 30 cards, names a card the pool does not have, or
        /// belongs to a class the pool has no hero power for.
        /// </exception>
        public static GameState CreateMatch(MatchSetup setup)
        {
            return CreateMatch(setup, out _);
        }

        /// <summary>
        /// The opening state, reporting through <paramref name="sideOfPlayerA"/> which side the
        /// coin flip put <see cref="MatchSetup.DeckA"/>'s player on. A host needs that mapping
        /// to route each player's actions and to label the match log (Requirement 15.2).
        /// </summary>
        public static GameState CreateMatch(MatchSetup setup, out PlayerSide sideOfPlayerA)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            RequireFullDeck(setup.DeckA, nameof(setup.DeckA));
            RequireFullDeck(setup.DeckB, nameof(setup.DeckB));

            string heroPowerA = ResolveHeroPowerCardId(setup.Pool, setup.DeckA.Class);
            string heroPowerB = ResolveHeroPowerCardId(setup.Pool, setup.DeckB.Class);

            var random = new MatchRandom(setup.Seed, setup.RandomStream);
            sideOfPlayerA = random.NextBool() ? PlayerSide.First : PlayerSide.Second;
            PlayerSide sideOfPlayerB = MatchLimits.Opponent(sideOfPlayerA);

            Deck deckOfFirst = sideOfPlayerA == PlayerSide.First ? setup.DeckA : setup.DeckB;
            Deck deckOfSecond = sideOfPlayerA == PlayerSide.First ? setup.DeckB : setup.DeckA;
            string heroPowerOfFirst = sideOfPlayerA == PlayerSide.First ? heroPowerA : heroPowerB;
            string heroPowerOfSecond = sideOfPlayerA == PlayerSide.First ? heroPowerB : heroPowerA;

            var first = new PlayerState(
                PlayerSide.First,
                new HeroState(PlayerSide.First, deckOfFirst.Class, heroPowerOfFirst));
            var second = new PlayerState(
                PlayerSide.Second,
                new HeroState(PlayerSide.Second, deckOfSecond.Class, heroPowerOfSecond));

            var state = new GameState(
                setup.MatchId, random, first, second, new MatchCardCatalog(setup.Pool));

            FillDrawPile(state, sideOfPlayerA, setup.DeckA, setup.Pool);
            FillDrawPile(state, sideOfPlayerB, setup.DeckB, setup.Pool);

            Draw(state, PlayerSide.First, MatchLimits.FirstPlayerOpeningDrawCount);
            Draw(state, PlayerSide.Second, MatchLimits.SecondPlayerOpeningDrawCount);

            AddCompensationCard(state, PlayerSide.Second);

            if (!StateInvariants.Check(state))
            {
                IReadOnlyList<InvariantViolation> violations = StateInvariants.Collect(state);
                throw new InvalidOperationException(
                    "The opening state broke a match invariant: "
                        + (violations.Count > 0 ? violations[0].ToString() : "unknown") + ".");
            }

            return state;
        }

        /// <summary>
        /// The hero power card ID belonging to <paramref name="heroClass"/> (Requirement 4.1).
        /// </summary>
        /// <remarks>
        /// Resolved from the pool rather than from a hard-coded table so that the card data
        /// file stays the single source of truth (Requirement 1.4). The pool is scanned in its
        /// card ID order, and exactly one match is required: two hero powers for one class
        /// would make the choice arbitrary, which a deterministic engine cannot afford.
        /// </remarks>
        /// <exception cref="ArgumentException">
        /// The pool holds no hero power for the class, or holds more than one.
        /// </exception>
        public static string ResolveHeroPowerCardId(CardPool pool, HeroClass heroClass)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            if (!CardLimits.IsDefinedHeroClass(heroClass))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(heroClass), heroClass, "Undefined hero class.");
            }

            string? found = null;
            IReadOnlyList<CardDefinition> cards = pool.Cards;
            for (int i = 0; i < cards.Count; i++)
            {
                CardDefinition card = cards[i];
                if (card.Type != CardType.HeroPower || card.Class != heroClass)
                {
                    continue;
                }

                if (found != null)
                {
                    throw new ArgumentException(
                        "The pool holds more than one hero power for " + heroClass + " ('"
                            + found + "' and '" + card.CardId + "'), so the choice would be "
                            + "arbitrary.", nameof(pool));
                }

                found = card.CardId;
            }

            if (found == null)
            {
                throw new ArgumentException(
                    "The pool holds no hero power for " + heroClass + ".", nameof(pool));
            }

            return found;
        }

        /// <summary>
        /// Expands <paramref name="deck"/> into 30 card instances and shuffles them into
        /// <paramref name="side"/>'s draw pile (Requirement 4.2).
        /// </summary>
        /// <remarks>
        /// Minting happens in deck order and the shuffle comes afterwards, so instance IDs
        /// carry no information about where a card ended up. Numbering the pile top to bottom
        /// instead would leak the deck's order to anyone who can see an instance ID, and the
        /// opponent can see the IDs of cards in hand (Requirement 10.6).
        /// </remarks>
        private static void FillDrawPile(GameState state, PlayerSide side, Deck deck, CardPool pool)
        {
            List<CardInstance> pile = state.PlayerOf(side).DrawPile;

            IReadOnlyList<DeckEntry> entries = deck.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                DeckEntry entry = entries[i];
                if (!pool.TryGet(entry.CardId, out CardDefinition? definition))
                {
                    throw new ArgumentException(
                        "Card '" + entry.CardId + "' is not in the pool, so it cannot be dealt.",
                        nameof(deck));
                }

                for (int copy = 0; copy < entry.Copies; copy++)
                {
                    pile.Add(new CardInstance(
                        state.AllocateInstanceId(),
                        definition.CardId,
                        side,
                        ZoneKind.DrawPile,
                        state.AllocateZoneEntrySeq(),
                        definition.BaseAttack ?? 0,
                        definition.BaseHealth ?? 0));
                }
            }

            state.Random.Shuffle(pile);
        }

        /// <summary>
        /// Moves <paramref name="count"/> cards from the top of <paramref name="side"/>'s draw
        /// pile to its hand (Requirement 4.4). Index 0 is the top of the pile.
        /// </summary>
        /// <remarks>
        /// The opening draw needs neither the fatigue rule nor the burn rule of Requirements
        /// 5.4 and 5.5: a full 30-card pile cannot run out over 4 draws, and a hand of at most
        /// 5 cannot overflow. Those belong to the turn start draw.
        /// </remarks>
        private static void Draw(GameState state, PlayerSide side, int count)
        {
            PlayerState player = state.PlayerOf(side);
            List<CardInstance> pile = player.DrawPile;

            for (int i = 0; i < count; i++)
            {
                CardInstance card = pile[0];
                pile.RemoveAt(0);
                card.Zone = ZoneKind.Hand;
                card.ZoneEntrySeq = state.AllocateZoneEntrySeq();
                player.Hand.Add(card);
            }
        }

        /// <summary>
        /// Mints the mana crystal compensation card into <paramref name="side"/>'s hand
        /// (Requirement 4.5). It is created, not drawn, so the draw pile is untouched.
        /// </summary>
        private static void AddCompensationCard(GameState state, PlayerSide side)
        {
            PlayerState player = state.PlayerOf(side);
            player.Hand.Add(new CardInstance(
                state.AllocateInstanceId(),
                MatchCards.CoinCardId,
                side,
                ZoneKind.Hand,
                state.AllocateZoneEntrySeq(),
                currentAttack: 0,
                currentHealth: 0,
                isCoin: true));
        }

        private static void RequireFullDeck(Deck deck, string parameterName)
        {
            if (deck.TotalCopies != DeckLimits.RequiredTotalCopies)
            {
                throw new ArgumentException(
                    "A match needs a deck of exactly " + DeckLimits.RequiredTotalCopies
                        + " cards; this one holds " + deck.TotalCopies + ".", parameterName);
            }
        }
    }
}
