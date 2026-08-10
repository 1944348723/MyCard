#nullable enable
using System;
using MyCard.Core.Rng;

namespace MyCard.Core.Match
{
    /// <summary>
    /// The complete snapshot of a match at one moment: both sides, whose turn it is, the
    /// match clock, the outcome and the match's random source.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the engine's single authoritative object (Requirement 10.1). The engine works
    /// the "clone, mutate the clone, swap it in only if the action was accepted" flow, so a
    /// rejected action leaves the live state untouched field for field (Requirement 10.3) —
    /// which is why <see cref="Clone"/> must be a genuinely deep copy, right down to the
    /// random generator's stream position.
    /// </para>
    /// <para>
    /// The instance ID and zone entry sequence counters live here rather than in a static or
    /// a GUID factory, and <see cref="Clone"/> copies them. A clone therefore continues the
    /// same numbering instead of re-minting IDs, which is what lets a replay of the same
    /// seed and inputs come out equal field for field (Requirements 4.9, 15.6).
    /// </para>
    /// </remarks>
    public sealed class GameState
    {
        public string MatchId { get; }
        public ulong Seed => Random.Seed;
        public MatchRandom Random { get; }
        public PlayerState First { get; }
        public PlayerState Second { get; }

        /// <summary>
        /// The card definitions this match is played against: the pool both decks were built
        /// from, plus the cards the engine mints itself.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A rule cannot judge an action from the instances alone. A card in hand carries its
        /// current attack and health but not its mana cost or its declared legal target set, and
        /// Requirements 5.7, 7.3 and 7.4 are all stated against those. So the state carries the
        /// lookup rather than every rule being handed a pool separately.
        /// </para>
        /// <para>
        /// Static for the whole match and shared by every clone: it is what the match is played
        /// against, not part of what changes as it is played. Hence it is excluded from
        /// <see cref="StructuralEquals"/> — a replay reconstructs the state from the same setup
        /// and therefore the same pool, so comparing catalogs would assert something the setup
        /// already fixes.
        /// </para>
        /// </remarks>
        public ICardCatalog Catalog { get; }
        public MatchPhase Phase { get; internal set; }
        public PlayerSide CurrentTurn { get; internal set; }

        /// <summary>Turn count, 1 once the mulligan ends.</summary>
        public int TurnNumber { get; internal set; }

        /// <summary>
        /// Milliseconds since the match began, stamped on each input by the host. The engine
        /// never reads a clock API itself, so the whole match stays replayable
        /// </summary>
        public long MatchClockMs { get; internal set; }

        /// <summary>
        /// When the current phase's timer expires: the 30 second mulligan
        /// or the 75 second action phase. An action arriving after it is rejected.
        /// </summary>
        public long PhaseDeadlineMs { get; internal set; }

        public MatchOutcome Outcome { get; internal set; }
        public EndReason EndReason { get; internal set; }
        public bool IsFinished => Phase == MatchPhase.Finished;

        private int _nextInstanceId;
        private int _nextZoneEntrySeq;

        /// <param name="catalog">
        /// The card definitions this match is played against. Defaults to
        /// <see cref="MatchCardCatalog.Empty"/>, which holds only the engine-minted cards — good
        /// enough for a state that is never asked to judge an action, while a state built through
        /// <see cref="MyCard.Core.Rules.MatchFactory"/> always gets the real pool.
        /// </param>
        public GameState(
            string matchId,
            MatchRandom random,
            PlayerState first,
            PlayerState second,
            ICardCatalog? catalog = null)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("A match ID must not be empty.", nameof(matchId));
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            if (first == null)
            {
                throw new ArgumentNullException(nameof(first));
            }

            if (second == null)
            {
                throw new ArgumentNullException(nameof(second));
            }

            if (first.Side != PlayerSide.First)
            {
                throw new ArgumentException(
                    "The first player's state is marked " + first.Side + ".", nameof(first));
            }

            if (second.Side != PlayerSide.Second)
            {
                throw new ArgumentException(
                    "The second player's state is marked " + second.Side + ".", nameof(second));
            }

            MatchId = matchId;
            Random = random;
            First = first;
            Second = second;
            Catalog = catalog ?? MatchCardCatalog.Empty;
            Phase = MatchPhase.Mulligan;
            CurrentTurn = PlayerSide.First;
            TurnNumber = 0;
            Outcome = MatchOutcome.None;
            EndReason = EndReason.None;
            _nextInstanceId = MatchLimits.FirstCardInstanceId;
            _nextZoneEntrySeq = MatchLimits.FirstZoneEntrySeq;
        }

        // Clone用
        private GameState(GameState source)
        {
            MatchId = source.MatchId;
            Random = source.Random.Clone();
            First = source.First.Clone();
            Second = source.Second.Clone();

            // Shared, not copied: the catalog is immutable static card data, so a clone that
            // duplicated it would only cost memory.
            Catalog = source.Catalog;
            Phase = source.Phase;
            CurrentTurn = source.CurrentTurn;
            TurnNumber = source.TurnNumber;
            MatchClockMs = source.MatchClockMs;
            PhaseDeadlineMs = source.PhaseDeadlineMs;
            Outcome = source.Outcome;
            EndReason = source.EndReason;
            _nextInstanceId = source._nextInstanceId;
            _nextZoneEntrySeq = source._nextZoneEntrySeq;
        }

        /// <summary>The state of <paramref name="side"/>.</summary>
        public PlayerState PlayerOf(PlayerSide side)
        {
            switch (side)
            {
                case PlayerSide.First:
                    return First;
                case PlayerSide.Second:
                    return Second;
                default:
                    throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }
        }

        public PlayerState OpponentOf(PlayerSide side)
        {
            return PlayerOf(MatchLimits.Opponent(side));
        }

        public PlayerState CurrentPlayer => PlayerOf(CurrentTurn);

        /// <summary>
        /// Hands out the next card instance ID. Monotonic and never reused, so an ID
        /// identifies one card for the whole match even after it changes zone.
        /// </summary>
        internal int AllocateInstanceId()
        {
            int id = _nextInstanceId;
            _nextInstanceId++;
            return id;
        }

        /// <summary>
        /// Hands out the next zone entry sequence number, stamped on a card each time it
        /// enters a zone. Ordering triggers and deathrattles by it (Requirements 6.10, 7.8)
        /// only works while the numbering is match-global and monotonic.
        /// </summary>
        internal int AllocateZoneEntrySeq()
        {
            int seq = _nextZoneEntrySeq;
            _nextZoneEntrySeq++;
            return seq;
        }

        /// <summary>The ID <see cref="AllocateInstanceId"/> will hand out next.</summary>
        public int NextInstanceId => _nextInstanceId;

        /// <summary>The sequence <see cref="AllocateZoneEntrySeq"/> will hand out next.</summary>
        public int NextZoneEntrySeq => _nextZoneEntrySeq;

        public HeroState? FindHero(int instanceId)
        {
            if (instanceId == First.Hero.InstanceId)
            {
                return First.Hero;
            }

            if (instanceId == Second.Hero.InstanceId)
            {
                return Second.Hero;
            }

            return null;
        }

        public CardInstance? FindInstance(int instanceId)
        {
            return First.FindInstance(instanceId) ?? Second.FindInstance(instanceId);
        }

        /// <summary>
        /// A deep copy. Every reachable object is copied — both player states, both heroes,
        /// every card in every zone, the random generator and the ID counters — so mutating
        /// the copy can never be observed through the original.
        /// </summary>
        public GameState Clone()
        {
            return new GameState(this);
        }

        /// <summary>
        /// Field-for-field comparison of two states, used by the property tests and by
        /// replay verification.
        /// </summary>
        /// <remarks>
        /// Covers zone contents in order, every card field, both heroes, the clock and phase
        /// deadline, the outcome, the ID counters and the random source's stream position.
        /// The counters are included on purpose: two states holding identical cards but
        /// poised to hand out different next IDs would diverge on the following draw, so
        /// calling them equal would let a replay mismatch through.
        /// </remarks>
        public bool StructuralEquals(GameState? other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            if (other == null)
            {
                return false;
            }

            return string.Equals(MatchId, other.MatchId, StringComparison.Ordinal)
                && Phase == other.Phase
                && CurrentTurn == other.CurrentTurn
                && TurnNumber == other.TurnNumber
                && MatchClockMs == other.MatchClockMs
                && PhaseDeadlineMs == other.PhaseDeadlineMs
                && Outcome == other.Outcome
                && EndReason == other.EndReason
                && _nextInstanceId == other._nextInstanceId
                && _nextZoneEntrySeq == other._nextZoneEntrySeq
                && Random.StateEquals(other.Random)
                && First.FieldsEqual(other.First)
                && Second.FieldsEqual(other.Second);
        }

        public override string ToString()
        {
            return MatchId + " [" + Phase + ", turn " + TurnNumber + " of " + CurrentTurn
                + ", outcome " + Outcome + "]";
        }
    }
}
