#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The stand-in <see cref="IDeathProcessor"/> until task 7.4 implements the fixpoint loop:
    /// it removes nothing.
    /// </summary>
    /// <remarks>
    /// Correct for the inputs the engine handles today rather than merely unfinished: nothing in
    /// the mulligan phase can damage a card, so no state reachable through Requirements 4.6 to
    /// 4.12 holds a minion at 0 health, and a loop over such states would have nothing to do.
    /// </remarks>
    public sealed class PendingDeathProcessor : IDeathProcessor
    {
        public static readonly PendingDeathProcessor Instance = new PendingDeathProcessor();

        public void RunToFixpoint(GameState state, List<GameEvent> events)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }
        }
    }
}
