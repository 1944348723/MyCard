#nullable enable
using System;
using MyCard.Core.Match;

namespace MyCard.Core.Events
{
    /// <summary>
    /// The detail of a <see cref="GameEventKind.MulliganResolved"/>: whose replacement was
    /// settled, and how many cards it replaced (Requirements 4.7, 4.10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both fields are needed by a client that rebuilds its view from events. The side, because
    /// the phase raises one of these per player and an event that did not say which would be
    /// unattributable. The count, because it is what the opponent is allowed to know: the
    /// identities of replaced cards are hidden information (Requirement 10.6), but how many were
    /// swapped is visible to both, and the client needs it to animate the right number of cards.
    /// </para>
    /// <para>
    /// A count of 0 is the ordinary outcome of two different situations — a submission that named
    /// no cards, and a side the countdown settled without one (Requirement 4.7) — and the two are
    /// deliberately not distinguished here, because Requirement 4.7 defines the timeout as
    /// replacing 0 cards rather than as a different kind of outcome. A consumer that needs to
    /// tell them apart reads <see cref="GameEvent.CausedByActionSeq"/>, which is
    /// <see cref="GameEvent.NoCausingAction"/> only for the timeout.
    /// </para>
    /// </remarks>
    public sealed class MulliganResolvedPayload : EventPayload
    {
        /// <summary>The side whose replacement was settled.</summary>
        public PlayerSide Side { get; }

        /// <summary>
        /// How many cards were returned to the draw pile and redrawn; 0 when the side replaced
        /// nothing.
        /// </summary>
        public int ReplacedCount { get; }

        public MulliganResolvedPayload(PlayerSide side, int replacedCount)
        {
            if (!MatchLimits.IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            if (replacedCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(replacedCount), replacedCount,
                    "A replacement count is the number of cards swapped, so it is never negative.");
            }

            Side = side;
            ReplacedCount = replacedCount;
        }

        public override string ToString()
        {
            return Side + " replaced " + ReplacedCount + " cards";
        }
    }
}
