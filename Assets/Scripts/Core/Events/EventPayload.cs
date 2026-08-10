#nullable enable

namespace MyCard.Core.Events
{
    /// <summary>
    /// The detail belonging to one <see cref="GameEvent"/>, beyond its
    /// <see cref="GameEvent.Kind"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A client reducer rebuilds its copy of the state from events alone (Requirement 10.7), so
    /// an event has to carry enough to say what changed — which side, which card, how much. The
    /// kind alone cannot.
    /// </para>
    /// <para>
    /// The payload types are added alongside the rules that raise them rather than declared as a
    /// full hierarchy up front, so each one is shaped by a reducer that actually has to consume
    /// it. Task 9.1 owns the complete event model.
    /// </para>
    /// </remarks>
    public abstract class EventPayload
    {
    }
}
