#nullable enable
using System;

namespace MyCard.Core.Rules
{
    public sealed class MatchInput
    {
        /// <summary>
        /// Milliseconds since the match began, stamped by the host.
        /// </summary>
        public long MatchClockMs { get; }
        public PlayerAction? Action { get; }
        public TimerExpiry? Timer { get; }
        public bool IsAction => Action != null;
        public bool IsTimer => Timer != null;

        public MatchInput(long matchClockMs, PlayerAction? action, TimerExpiry? timer)
        {
            if (matchClockMs < 0L)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(matchClockMs), matchClockMs,
                    "The match clock starts at 0 and never runs backwards.");
            }

            if ((action == null) == (timer == null))
            {
                throw new ArgumentException(
                    "A match input carries exactly one of an action and a timer expiry.",
                    action == null ? nameof(action) : nameof(timer));
            }

            MatchClockMs = matchClockMs;
            Action = action;
            Timer = timer;
        }

        public static MatchInput OfAction(long matchClockMs, PlayerAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return new MatchInput(matchClockMs, action, null);
        }

        public static MatchInput OfTimer(long matchClockMs, TimerExpiry timer)
        {
            if (timer == null)
            {
                throw new ArgumentNullException(nameof(timer));
            }

            return new MatchInput(matchClockMs, null, timer);
        }

        public override string ToString()
        {
            return "@" + MatchClockMs + "ms " + (Action != null ? Action.ToString() : Timer!.ToString());
        }
    }
}
