#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Effects
{
    /// <summary>
    /// The start-up entry point that turns a set of <see cref="IEffectScriptSource"/> into
    /// the registry the <c>Card_Parser</c> is constructed with.
    /// </summary>
    /// <remarks>
    /// Both hosts call this before their first card load: the client from its boot sequence
    /// (which then reports a data-corruption notice if the subsequent parse fails), the
    /// server from its content load. Keeping the composition here rather than in each host
    /// is what guarantees the two builds apply the same rules — one shared registry type,
    /// one duplicate check, one ordering.
    /// </remarks>
    public static class EffectScriptStartup
    {
        /// <summary>
        /// Builds a registry from <paramref name="sources"/>, applied in the given order.
        /// </summary>
        /// <returns>
        /// An immutable registry; <see cref="EffectScriptRegistry.Empty"/> when no source
        /// contributes anything.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="sources"/> is null, or any element is null.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// Two sources claim the same reference, or a source contributes a reference that
        /// no card field could hold (see <see cref="EffectScriptRegistryBuilder.Register"/>).
        /// </exception>
        public static EffectScriptRegistry BuildRegistry(IEnumerable<IEffectScriptSource> sources)
        {
            if (sources == null)
            {
                throw new ArgumentNullException(nameof(sources));
            }

            var builder = new EffectScriptRegistryBuilder();
            int index = 0;
            foreach (IEffectScriptSource source in sources)
            {
                if (source == null)
                {
                    throw new ArgumentNullException(
                        nameof(sources), "Effect script source at index " + index + " is null.");
                }

                source.RegisterInto(builder);
                index++;
            }

            return builder.Build();
        }

        /// <summary>
        /// Builds a registry from <paramref name="sources"/>, applied in the given order.
        /// </summary>
        public static EffectScriptRegistry BuildRegistry(params IEffectScriptSource[] sources)
        {
            return BuildRegistry((IEnumerable<IEffectScriptSource>)sources);
        }

        /// <summary>
        /// Builds a registry directly from a list of references, for a host whose scripts do
        /// not come from a source object.
        /// </summary>
        public static EffectScriptRegistry BuildRegistryFromRefs(IEnumerable<string> effectScriptRefs)
        {
            return new EffectScriptRegistryBuilder().RegisterRange(effectScriptRefs).Build();
        }
    }
}
