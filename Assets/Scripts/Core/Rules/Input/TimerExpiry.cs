#nullable enable
using System;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The other half of <see cref="MatchInput"/>: a countdown reaching its end, submitted by
    /// the host as a discrete input rather than discovered by the engine reading a clock.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is what keeps timeouts replayable. The host stamps
    /// <see cref="MatchInput.MatchClockMs"/>, the match log records it (Requirement 15.2), and
    /// a replay of the same log reproduces the timeout at the same point (Requirements 4.9,
    /// 15.6). An engine that called <c>DateTime.Now</c> instead could never replay a mulligan
    /// that ran out of time.
    /// </para>
    /// <para>
    /// <see cref="Side"/> is null for a countdown that belongs to the match rather than to one
    /// player. The mulligan countdown is such a timer: Requirement 4.6 starts one countdown for
    /// both sides, and Requirement 4.8 ends the phase once, so it is not per-side even though
    /// its effect (Requirement 4.7) is evaluated for each side separately.
    /// </para>
    /// </remarks>
    public sealed class TimerExpiry
    {
        public TimerKind Kind { get; }

        /// <summary>
        /// The side the countdown belongs to, or null where it belongs to the match as a whole.
        /// </summary>
        public PlayerSide? Side { get; }

        public TimerExpiry(TimerKind kind, PlayerSide? side = null)
        {
            if (side.HasValue && !MatchLimits.IsDefinedPlayerSide(side.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            Kind = kind;
            Side = side;
        }

        /// <summary>
        /// The 30 second mulligan countdown reaching its end. It carries
        /// no side, because one countdown covers both.
        /// </summary>
        public static TimerExpiry MulliganDeadline()
        {
            return new TimerExpiry(TimerKind.MulliganDeadline);
        }

        public override string ToString()
        {
            return Side.HasValue ? Kind + " (" + Side.Value + ")" : Kind.ToString();
        }
    }
}
