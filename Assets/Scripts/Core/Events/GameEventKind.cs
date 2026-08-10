#nullable enable

namespace MyCard.Core.Events
{
    /// <summary>
    /// What a <see cref="GameEvent"/> reports. The full set is declared up front so that the
    /// rules and the effect resolver name their events from one list rather than each growing
    /// its own.
    /// </summary>
    public enum GameEventKind
    {
        MatchStarted,

        /// <summary>
        /// A side's mulligan was settled — either by an accepted submission or by the 30 second
        /// countdown running out.
        /// </summary>
        MulliganResolved,

        TurnStarted,
        ManaCrystalGained,
        ManaSpent,
        CardDrawn,
        CardBurned,
        FatigueDamage,
        CardPlayed,
        MinionSummoned,
        MinionAttacked,
        DamageDealt,
        HealApplied,
        StatModified,
        StatusApplied,
        MinionDied,
        DeathrattleResolved,
        TargetInvalidated,
        TargetEffectSkipped,
        SummonSkippedBoardFull,
        ChainTruncated,
        HeroPowerUsed,
        TurnEnded,
        MatchFinished
    }
}
