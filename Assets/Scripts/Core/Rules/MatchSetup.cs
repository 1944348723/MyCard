#nullable enable
using System;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using MyCard.Core.Match;
using MyCard.Core.Rng;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// Which of the two players a <see cref="MatchSetup"/> describes, before the engine's coin
    /// flip turns that into a <see cref="PlayerSide"/>.
    /// </summary>
    public enum MatchPlayerLabel
    {
        A = 0,
        B = 1,
    }

    /// <summary>
    /// Everything <see cref="MatchFactory.CreateMatch(MatchSetup)"/> needs to build the
    /// opening state of a match: the match ID, the random seed, the card pool both decks were
    /// built against, and the two decks.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The two decks are named A and B rather than first and second on purpose. Requirement
    /// 4.3 has the engine, not the host, pick which side goes first, so a setup that already
    /// said "this one is the first player" would either be ignored or would move the coin
    /// flip outside the match's random source and break replayability (Requirement 4.9).
    /// <see cref="MatchFactory.CreateMatch(MatchSetup, out PlayerSide)"/> reports the side A
    /// was assigned to, which is what a host needs to route each player's actions.
    /// </para>
    /// <para>
    /// The setup carries no clock: the engine never reads a clock API, and match time enters
    /// through the timestamps on <c>MatchInput</c>, so a match always starts at
    /// <c>MatchClockMs</c> 0.
    /// </para>
    /// <para>
    /// Legality of the decks is the host's business — <c>Deck_Validator</c> answers
    /// Requirement 3.x before matchmaking pairs anyone. The factory still insists on 30
    /// cards, because Requirement 4.2 defines the opening draw pile as exactly 30 instances
    /// and every later count (27 and 26 after the opening draw) is stated against it.
    /// </para>
    /// </remarks>
    public sealed class MatchSetup
    {
        public string MatchId { get; }
        public ulong Seed { get; }
        public CardPool Pool { get; }
        public Deck DeckA { get; }
        public Deck DeckB { get; }
        public ulong RandomStream { get; }

        /// <param name="matchId">The match identifier, non-empty.</param>
        /// <param name="seed">
        /// The seed of the match's single random source (Requirement 4.9). The same seed with
        /// the same decks and the same inputs replays field for field.
        /// </param>
        /// <param name="pool">The pool both decks name their cards from.</param>
        /// <param name="deckA">One player's deck; exactly 30 cards.</param>
        /// <param name="deckB">The other player's deck; exactly 30 cards.</param>
        /// <param name="randomStream">
        /// The PCG stream selector. Left at <see cref="MatchRandom.DefaultStream"/> in normal
        /// play; exposed so a test can vary the stream while keeping the seed fixed.
        /// </param>
        public MatchSetup(
            string matchId,
            ulong seed,
            CardPool pool,
            Deck deckA,
            Deck deckB,
            ulong randomStream = MatchRandom.DefaultStream)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("A match ID must not be empty.", nameof(matchId));
            }

            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            if (deckA == null)
            {
                throw new ArgumentNullException(nameof(deckA));
            }

            if (deckB == null)
            {
                throw new ArgumentNullException(nameof(deckB));
            }

            MatchId = matchId;
            Seed = seed;
            Pool = pool;
            DeckA = deckA;
            DeckB = deckB;
            RandomStream = randomStream;
        }


        /// <summary>The deck of whichever of A and B this setup labels with <paramref name="label"/>.</summary>
        public Deck DeckOf(MatchPlayerLabel label)
        {
            switch (label)
            {
                case MatchPlayerLabel.A:
                    return DeckA;
                case MatchPlayerLabel.B:
                    return DeckB;
                default:
                    throw new ArgumentOutOfRangeException(nameof(label), label, "Undefined player label.");
            }
        }

        public override string ToString()
        {
            return MatchId + " (seed " + Seed + ", " + DeckA.Class + " vs " + DeckB.Class + ")";
        }
    }
}