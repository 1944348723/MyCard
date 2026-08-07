#nullable enable
namespace MyCard.Core.Effects
{
    /// <summary>
    /// A start-up contributor of effect script references.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The unit of registration is a source rather than a single reference so that the two
    /// hosts can assemble the same registry from different places: the Unity client reads
    /// its script data out of <c>StreamingAssets</c>, while the server reads it from its own
    /// content directory. Both go through <see cref="EffectScriptStartup"/> and end up with a
    /// registry that answers identically, which matters because the authoritative engine and
    /// the client must agree on which cards are loadable at all.
    /// </para>
    /// <para>
    /// A source contributes references only. The script bodies — the primitive lists and
    /// trigger definitions the resolver executes — arrive with the effect script model, and
    /// this interface is where that data will be surfaced once it exists; the parser's
    /// question (Requirement 1.7) is answered by the names alone.
    /// </para>
    /// </remarks>
    public interface IEffectScriptSource
    {
        /// <summary>
        /// Registers this source's references into <paramref name="builder"/>.
        /// </summary>
        /// <remarks>
        /// Implementations register into the shared builder instead of returning their own
        /// collection so that a name claimed by two sources fails here, at start-up, rather
        /// than resolving by whichever source happened to run last.
        /// </remarks>
        void RegisterInto(EffectScriptRegistryBuilder builder);
    }
}
