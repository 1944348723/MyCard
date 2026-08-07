#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;

namespace MyCard.Core.Effects
{
    /// <summary>
    /// Collects effect script references during start-up and seals them into an
    /// <see cref="EffectScriptRegistry"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Split from the registry so that "mutable while starting up" and "immutable while
    /// serving" are different types instead of different phases of one object's life. A
    /// caller holding an <see cref="IEffectScriptRegistry"/> then has no way to mutate it,
    /// so the parser cannot be handed a registry that changes under it mid-load.
    /// </para>
    /// <para>
    /// The builder is not thread-safe and is not meant to be: registration is a single
    /// start-up sequence, and the result it produces is what gets shared across threads.
    /// </para>
    /// </remarks>
    public sealed class EffectScriptRegistryBuilder
    {
        private readonly HashSet<string> _registered = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>How many references have been registered so far.</summary>
        public int Count => _registered.Count;

        /// <summary>Whether <paramref name="effectScriptRef"/> has already been registered.</summary>
        /// <remarks>
        /// Lets a caller that legitimately may run twice — a reload path, or two script
        /// sources that share a helper — check first instead of catching the duplicate
        /// exception from <see cref="Register"/>.
        /// </remarks>
        public bool Contains(string effectScriptRef)
        {
            return effectScriptRef != null && _registered.Contains(effectScriptRef);
        }

        /// <summary>
        /// Registers <paramref name="effectScriptRef"/> as a script this build ships.
        /// </summary>
        /// <returns>This builder, so registrations can be chained.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="effectScriptRef"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The reference is empty, longer than
        /// <see cref="CardLimits.EffectScriptRefMaxLength"/>, not well-formed UTF-16, or
        /// already registered.
        /// </exception>
        public EffectScriptRegistryBuilder Register(string effectScriptRef)
        {
            if (effectScriptRef == null)
            {
                throw new ArgumentNullException(nameof(effectScriptRef));
            }

            // Rejected at registration rather than silently kept: no card field could ever
            // hold such a value (Requirement 1.1 bounds the reference at 0..64 well-formed
            // UTF-16 characters), so an entry like this could never be matched and would
            // only hide a typo in the script data until a card failed to parse.
            if (effectScriptRef.Length == 0)
            {
                throw new ArgumentException(
                    "An effect script reference cannot be empty; an empty reference means "
                        + "'no script' and is never resolved against the registry.",
                    nameof(effectScriptRef));
            }

            if (effectScriptRef.Length > CardLimits.EffectScriptRefMaxLength)
            {
                throw new ArgumentException(
                    "An effect script reference cannot exceed "
                        + CardLimits.EffectScriptRefMaxLength
                        + " characters; '" + effectScriptRef + "' has "
                        + effectScriptRef.Length + ".",
                    nameof(effectScriptRef));
            }

            if (!CardLimits.IsWellFormedText(effectScriptRef))
            {
                throw new ArgumentException(
                    "An effect script reference must be well-formed UTF-16 (no unpaired "
                        + "surrogates).",
                    nameof(effectScriptRef));
            }

            // Duplicates throw instead of being absorbed. Registering the same reference
            // twice means two script sources claim the same name, and whichever definition
            // wins would be decided by start-up order — the one thing this registry must not
            // let matter. Callers with a legitimate re-entry use Contains first.
            if (!_registered.Add(effectScriptRef))
            {
                throw new ArgumentException(
                    "Effect script '" + effectScriptRef + "' is already registered.",
                    nameof(effectScriptRef));
            }

            return this;
        }

        /// <summary>
        /// Registers every reference in <paramref name="effectScriptRefs"/>, in order.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="effectScriptRefs"/> is null.</exception>
        /// <exception cref="ArgumentException">Any reference is rejected by <see cref="Register"/>.</exception>
        public EffectScriptRegistryBuilder RegisterRange(IEnumerable<string> effectScriptRefs)
        {
            if (effectScriptRefs == null)
            {
                throw new ArgumentNullException(nameof(effectScriptRefs));
            }

            foreach (string effectScriptRef in effectScriptRefs)
            {
                Register(effectScriptRef);
            }

            return this;
        }

        /// <summary>
        /// Seals the registered references into an immutable registry.
        /// </summary>
        /// <remarks>
        /// Copies the accumulated set, so the returned registry is unaffected by any further
        /// use of this builder. Calling <see cref="Build"/> twice with no registration in
        /// between yields two registries that answer identically.
        /// </remarks>
        public EffectScriptRegistry Build()
        {
            if (_registered.Count == 0)
            {
                return EffectScriptRegistry.Empty;
            }

            var ordered = new string[_registered.Count];
            _registered.CopyTo(ordered);
            Array.Sort(ordered, StringComparer.Ordinal);

            return new EffectScriptRegistry(
                new HashSet<string>(_registered, StringComparer.Ordinal), ordered);
        }
    }
}
