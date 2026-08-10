#nullable enable
using System;

namespace MyCard.Core.Match
{
    /// <summary>
    /// The structural bounds a <c>Game_State</c> is built and checked against
    /// </summary>
    /// <remarks>
    /// Declared once here so that the state constructors, <see cref="StateInvariants"/>,
    /// the rules engine and the property-test generators all range-check against the same
    /// numbers. Requirement 7.13 asks every state the engine hands out to satisfy these
    /// bounds, which only stays checkable if the mutating code and the checker cannot drift
    /// apart.
    /// </remarks>
    public static class MatchLimits
    {
        /// <summary>A side's board holds at most 7 minions.</summary>
        public const int MaxBoardMinions = 7;

        /// <summary>A side's hand holds at most 10 cards.</summary>
        public const int MaxHandCards = 10;

        /// <summary>Mana crystals cap at 10.</summary>
        public const int MaxManaCrystals = 10;

        /// <summary>A hero starts at 30 health with 0 armor.</summary>
        public const int HeroStartingHealth = 30;

        /// <summary>
        /// The first player draws 3 cards at the start of the match (Requirement 4.4).
        /// </summary>
        public const int FirstPlayerOpeningDrawCount = 3;

        /// <summary>
        /// The second player draws 4 cards at the start of the match (Requirement 4.4), and
        /// additionally receives the mana crystal compensation card, which is not drawn from
        /// the draw pile (Requirement 4.5).
        /// </summary>
        public const int SecondPlayerOpeningDrawCount = 4;

        /// <summary>
        /// The replacement phase runs a 30 second countdown (Requirements 4.6, 4.8), in
        /// milliseconds to match <see cref="GameState.MatchClockMs"/>.
        /// </summary>
        /// <remarks>
        /// Named here rather than written at the one place the countdown is opened, because the
        /// mulligan rules, the client's countdown display and the test generators all have to
        /// agree on it; a literal at the call site is how those three drift apart.
        /// </remarks>
        public const long MulliganDurationMs = 30_000L;

        /// <summary>
        /// The instance ID of <see cref="PlayerSide.First"/>'s hero. Heroes get reserved IDs
        /// because an action targeting a hero carries its instance ID like any other target
        /// (see <c>PlayerAction.TargetInstanceId</c>), so heroes and cards must share one ID
        /// space without colliding.
        /// </summary>
        public const int FirstHeroInstanceId = 1;

        /// <summary>The instance ID of <see cref="PlayerSide.Second"/>'s hero.</summary>
        public const int SecondHeroInstanceId = 2;

        /// <summary>
        /// The first ID handed out to a <see cref="CardInstance"/>. Card IDs are allocated
        /// above the reserved hero IDs by <see cref="GameState.AllocateInstanceId"/>.
        /// </summary>
        public const int FirstCardInstanceId = 3;

        /// <summary>
        /// The first value handed out by <see cref="GameState.AllocateZoneEntrySeq"/>. Zone
        /// entry sequence numbers start at 1 so that 0 can mean "never entered a zone".
        /// </summary>
        public const int FirstZoneEntrySeq = 1;

        /// <summary>The four zones, in declaration order.</summary>
        /// <remarks>
        /// 显式列出实现保序
        /// </remarks>
        public static readonly ZoneKind[] AllZones =
        {
            ZoneKind.Hand,
            ZoneKind.Board,
            ZoneKind.DrawPile,
            ZoneKind.Graveyard
        };

        /// <summary>The reserved hero instance ID of <paramref name="side"/>.</summary>
        public static int HeroInstanceIdOf(PlayerSide side)
        {
            if (!IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            return side == PlayerSide.First ? FirstHeroInstanceId : SecondHeroInstanceId;
        }

        /// <summary>
        /// How many cards <paramref name="side"/> draws at the start of the match: 3 for the
        /// first player and 4 for the second (Requirement 4.4). The second player's mana
        /// crystal compensation card is not counted here, because it is not drawn from the
        /// draw pile (Requirement 4.5).
        /// </summary>
        public static int OpeningDrawCountOf(PlayerSide side)
        {
            if (!IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            return side == PlayerSide.First
                ? FirstPlayerOpeningDrawCount
                : SecondPlayerOpeningDrawCount;
        }

        /// <summary>Whether <paramref name="instanceId"/> is one of the reserved hero IDs.</summary>
        public static bool IsHeroInstanceId(int instanceId)
        {
            return instanceId == FirstHeroInstanceId || instanceId == SecondHeroInstanceId;
        }

        /// <summary>The other side of the match.</summary>
        public static PlayerSide Opponent(PlayerSide side)
        {
            if (!IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            return side == PlayerSide.First ? PlayerSide.Second : PlayerSide.First;
        }

        /// <summary>The card ceiling of <paramref name="zone"/>, or null where it is unbounded.</summary>
        /// <remarks>
        /// The draw pile and graveyard have no ceiling of their own: cards only reach them
        /// from a deck of 30 (Requirement 4.2) or by being generated, and Requirement 7.13
        /// bounds neither.
        /// </remarks>
        public static int? CapacityOf(ZoneKind zone)
        {
            switch (zone)
            {
                case ZoneKind.Hand:
                    return MaxHandCards;
                case ZoneKind.Board:
                    return MaxBoardMinions;
                case ZoneKind.DrawPile:
                case ZoneKind.Graveyard:
                    return null;
                default:
                    throw new ArgumentOutOfRangeException(nameof(zone), zone, "Undefined zone.");
            }
        }

        public static bool IsDefinedPlayerSide(PlayerSide side)
        {
            return side >= PlayerSide.First && side <= PlayerSide.Second;
        }

        public static bool IsDefinedZoneKind(ZoneKind zone)
        {
            return zone >= ZoneKind.Hand && zone <= ZoneKind.Graveyard;
        }

        public static bool IsDefinedMatchPhase(MatchPhase phase)
        {
            return phase >= MatchPhase.Mulligan && phase <= MatchPhase.Finished;
        }

        public static bool IsDefinedMatchOutcome(MatchOutcome outcome)
        {
            return outcome >= MatchOutcome.None && outcome <= MatchOutcome.Draw;
        }

        public static bool IsDefinedEndReason(EndReason reason)
        {
            return reason >= EndReason.None && reason <= EndReason.ServerError;
        }

        /// <summary>Whether <paramref name="status"/> carries only defined flags.</summary>
        public static bool IsDefinedStatusFlags(StatusFlags status)
        {
            const StatusFlags all = StatusFlags.Taunt | StatusFlags.Charge;
            return (status & ~all) == StatusFlags.None;
        }

        public static bool IsManaCrystalsValid(int manaCrystals)
        {
            return manaCrystals >= 0 && manaCrystals <= MaxManaCrystals;
        }
    }
}
