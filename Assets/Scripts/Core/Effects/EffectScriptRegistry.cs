#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Effects
{
    /// <summary>
    /// An immutable snapshot of the effect script references a build ships, answering
    /// <see cref="IsRegistered"/> for <c>Card_Parser</c> (Requirement 1.7).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The snapshot is sealed at construction: references go in through
    /// <see cref="EffectScriptRegistryBuilder"/> during start-up, and once
    /// <see cref="EffectScriptRegistryBuilder.Build"/> hands back a registry nothing can
    /// add to it. That is what makes the determinism the interface asks for structural
    /// rather than a convention — a card text cannot parse cleanly and then be rejected on
    /// a later load because some other subsystem registered or dropped a script in
    /// between.
    /// </para>
    /// <para>
    /// Immutability also settles thread safety without a lock: the client's start-up path
    /// and the server's per-match actors can share one instance and read it concurrently.
    /// Registration itself happens on a single thread before the instance is published
    /// (see <see cref="EffectScriptRegistryBuilder"/>).
    /// </para>
    /// <para>
    /// Comparison is ordinal and therefore case-sensitive, matching how the parser compares
    /// card IDs and field names. A culture-aware or case-insensitive match would make the
    /// answer depend on the host's locale, which is exactly the non-determinism this type
    /// exists to rule out.
    /// </para>
    /// </remarks>
    public sealed class EffectScriptRegistry : IEffectScriptRegistry
    {
        /// <summary>A registry that knows no scripts at all.</summary>
        /// <remarks>
        /// Useful as the starting point for a host that has not loaded its script data yet,
        /// and for tests that want every reference rejected. Every card carrying a non-empty
        /// reference fails against it, which is the correct answer for a build with no
        /// scripts rather than a reason to skip the check.
        /// </remarks>
        public static readonly EffectScriptRegistry Empty =
            new EffectScriptRegistry(new HashSet<string>(StringComparer.Ordinal), Array.Empty<string>());

        private readonly HashSet<string> _registered;
        private readonly string[] _orderedRefs;

        internal EffectScriptRegistry(HashSet<string> registered, string[] orderedRefs)
        {
            _registered = registered;
            _orderedRefs = orderedRefs;
        }

        /// <summary>How many distinct references this registry knows.</summary>
        public int Count => _orderedRefs.Length;

        /// <summary>
        /// The registered references in ordinal order, independent of the order they were
        /// registered in.
        /// </summary>
        /// <remarks>
        /// Sorted rather than insertion-ordered so that two hosts which register the same
        /// scripts through differently ordered start-up steps expose an identical list.
        /// That keeps diagnostics (and any future digest over the set) comparable across
        /// client and server.
        /// </remarks>
        public IReadOnlyList<string> RegisteredRefs => _orderedRefs;

        /// <inheritdoc />
        public bool IsRegistered(string effectScriptRef)
        {
            // A null reference is answered rather than thrown on: the parser reaches this
            // call while building an error list, and an exception there would abort the
            // whole report instead of adding one UnknownEffectScript entry.
            return effectScriptRef != null && _registered.Contains(effectScriptRef);
        }
    }
}
