#nullable enable
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The fourth stage of <see cref="IRulesEngine.Apply"/>: repeatedly moves every
    /// <c>CardInstance</c> at 0 health or below into its graveyard and settles its deathrattle,
    /// until a pass finds nothing left to remove (Requirements 6.10, 7.12).
    /// </summary>
    /// <remarks>
    /// A fixpoint loop rather than a single pass, because a deathrattle can kill further
    /// minions. Declared here as the seam the engine calls; the loop itself is task 7.4, with
    /// <see cref="PendingDeathProcessor"/> standing in until then.
    /// </remarks>
    public interface IDeathProcessor
    {
        /// <summary>
        /// Runs death settlement on <paramref name="state"/> until it converges, appending the
        /// events produced to <paramref name="events"/>.
        /// </summary>
        void RunToFixpoint(GameState state, List<GameEvent> events);
    }
}
