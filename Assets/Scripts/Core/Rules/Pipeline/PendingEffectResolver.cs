#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The stand-in <see cref="IEffectResolver"/> until task 7.3 implements the real one: it
    /// settles nothing.
    /// </summary>
    /// <remarks>
    /// A pass-through rather than a throw, because the stage is genuinely a no-op for the inputs
    /// the engine handles today. The mulligan phase queues no effect primitives, so an engine
    /// wired with this resolver is correct for Requirements 4.6 to 4.12 rather than merely
    /// unfinished. Once a card can be played, task 7.3's resolver replaces it and the pipeline
    /// around it does not change.
    /// </remarks>
    public sealed class PendingEffectResolver : IEffectResolver
    {
        public static readonly PendingEffectResolver Instance = new PendingEffectResolver();

        public void Drain(GameState state, List<GameEvent> events)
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
