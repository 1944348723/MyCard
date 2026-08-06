namespace MyCard.Core.Effects
{
    /// <summary>
    /// Resolves whether an effect script reference names a script known to the build.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Declared here as an abstraction only. <c>Card_Parser</c> consumes it to satisfy
    /// Requirement 1.7 (a reference pointing at an unregistered script must be rejected).
    /// The concrete registry and its start-up registration pipeline arrive with the effect
    /// script model itself, so the parser depends on this interface and never on a
    /// concrete registry.
    /// </para>
    /// <para>
    /// Implementations must answer deterministically: the same reference has to yield the
    /// same result for the lifetime of a load, otherwise a card text could parse cleanly
    /// once and be rejected the next time with no data change.
    /// </para>
    /// </remarks>
    public interface IEffectScriptRegistry
    {
        /// <summary>
        /// Whether <paramref name="effectScriptRef"/> resolves to a registered script.
        /// </summary>
        /// <remarks>
        /// The parser never asks about an empty reference: an empty reference means "this
        /// card runs no script", which is legal for Minion and Weapon and is rejected for
        /// Spell and Hero_Power by Requirement 1.12 before this call would be reached.
        /// </remarks>
        bool IsRegistered(string effectScriptRef);
    }
}