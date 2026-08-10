#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The engine's answer to one <see cref="MatchInput"/>: either accepted, with the events the
    /// input produced, or rejected, with the rule it broke.
    /// </summary>
    /// <remarks>
    /// A rejection carries an empty <see cref="Events"/> list, never a partial one. Requirement
    /// 10.3 asks a rejected input to leave the state unchanged field for field, and a client
    /// that had already been handed events for a rejected action would have shown a change the
    /// authoritative state never made.
    /// </remarks>
    public sealed class ApplyResult
    {
        private static readonly GameEvent[] NoEvents = new GameEvent[0];

        /// <summary>The shared result for a legal input that produced no events.</summary>
        private static readonly ApplyResult AcceptedWithoutEvents =
            new ApplyResult(true, RejectReason.None, NoEvents);

        public bool Accepted { get; }

        /// <summary>
        /// The rule the input broke, or <see cref="RejectReason.None"/> when it was accepted.
        /// </summary>
        public RejectReason Reason { get; }

        /// <summary>
        /// The events the input produced, in engine order. Empty whenever
        /// <see cref="Accepted"/> is false.
        /// </summary>
        public IReadOnlyList<GameEvent> Events { get; }

        private ApplyResult(bool accepted, RejectReason reason, IReadOnlyList<GameEvent> events)
        {
            Accepted = accepted;
            Reason = reason;
            Events = events;
        }

        /// <summary>An acceptance carrying <paramref name="events"/>.</summary>
        public static ApplyResult Accept(IReadOnlyList<GameEvent>? events = null)
        {
            if (events == null || events.Count == 0)
            {
                return AcceptedWithoutEvents;
            }

            return new ApplyResult(true, RejectReason.None, events);
        }

        /// <summary>A rejection naming <paramref name="reason"/>, carrying no events.</summary>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="reason"/> is <see cref="RejectReason.None"/>, which would describe a
        /// rejection without a violated rule.
        /// </exception>
        public static ApplyResult Reject(RejectReason reason)
        {
            if (reason == RejectReason.None)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reason), reason, "A rejection must name the rule that was broken.");
            }

            return new ApplyResult(false, reason, NoEvents);
        }

        public override string ToString()
        {
            return Accepted ? "Accepted (" + Events.Count + " events)" : "Rejected: " + Reason;
        }
    }
}
