#nullable enable
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The third stage of <see cref="IRulesEngine.Apply"/>: drains the effect primitive queue
    /// and the trigger queue the mutator left behind, until both are empty or the chain depth
    /// limit stops it (Requirements 7.5 to 7.11).
    /// </summary>
    /// <remarks>
    /// Declared here as the seam the engine's pipeline calls. The resolver itself is task 7.3;
    /// until then <see cref="PendingEffectResolver"/> stands in, so the pipeline is complete and
    /// the mulligan phase — which raises no effects — runs through it unchanged.
    /// </remarks>
    public interface IEffectResolver
    {
        /// <summary>
        /// Settles every queued effect primitive and trigger on <paramref name="state"/>,
        /// appending the events produced to <paramref name="events"/>.
        /// </summary>
        void Drain(GameState state, List<GameEvent> events);
    }
}
