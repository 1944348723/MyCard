#nullable enable

namespace MyCard.Core.Events
{
    /// <summary>
    /// One state change produced by the rules engine, in the order it happened. Events drive
    /// the client's presentation and the match log.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Sequence"/> has an internal setter because numbering belongs to the engine,
    /// not to whoever creates the event: Requirement 10.5 asks the numbers handed to a client
    /// to run 1, 2, … N without gaps, which only the component that publishes the whole batch
    /// can guarantee. The rules code builds events in order and the engine stamps them.
    /// </para>
    /// <para>
    /// <see cref="CausedByActionSeq"/> ties an event back to the submission that produced it,
    /// which the match log needs in order to record which action caused which event
    /// (Requirement 15.3). A timer-driven event carries <see cref="NoCausingAction"/>.
    /// </para>
    /// <para>
    /// <strong>Deviation from design.md.</strong> The design declares <c>EventPayload Payload</c>
    /// as always present. It is nullable here, because the payload types are introduced with the
    /// rules that raise them (task 9.1 owns the complete model) and a kind whose payload has not
    /// been designed yet is better described by "no payload" than by an empty stand-in object a
    /// reducer might try to read. Kinds that carry detail today carry it for real.
    /// </para>
    /// </remarks>
    public sealed class GameEvent
    {
        /// <summary>
        /// <see cref="CausedByActionSeq"/> for an event no player action caused — one raised by
        /// a countdown running out, such as the end of the mulligan phase.
        /// </summary>
        public const int NoCausingAction = 0;

        /// <summary>
        /// This event's position in the match's event sequence, from 1, contiguous
        /// (Requirement 10.5). 0 until the engine stamps it.
        /// </summary>
        public int Sequence { get; internal set; }

        /// <summary>
        /// The <c>PlayerAction.ActionSeq</c> of the submission that caused this event, or
        /// <see cref="NoCausingAction"/> when a timer caused it.
        /// </summary>
        public int CausedByActionSeq { get; }

        public GameEventKind Kind { get; }

        /// <summary>
        /// What changed, beyond the <see cref="Kind"/>; null for a kind that carries no detail
        /// yet.
        /// </summary>
        public EventPayload? Payload { get; }

        public GameEvent(
            GameEventKind kind,
            int causedByActionSeq = NoCausingAction,
            EventPayload? payload = null)
        {
            Kind = kind;
            CausedByActionSeq = causedByActionSeq;
            Payload = payload;
        }

        public override string ToString()
        {
            return "#" + Sequence + " " + Kind
                + (Payload == null ? "" : " {" + Payload + "}")
                + (CausedByActionSeq == NoCausingAction ? "" : " (by action " + CausedByActionSeq + ")");
        }
    }
}
