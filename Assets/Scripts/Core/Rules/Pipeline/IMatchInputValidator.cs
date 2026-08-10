#nullable enable
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The first stage of <see cref="IRulesEngine.Apply"/>: the single place that decides
    /// whether an input is legal.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pure — it only reads the state. That is what lets the legal action enumerator and the AI
    /// ask "would this be accepted?" without applying anything (task 6.6), and it is why the
    /// engine can validate before cloning.
    /// </para>
    /// <para>
    /// There is exactly one entry point, and <see cref="RejectReason.None"/> from it means
    /// "legal, proceed" and nothing else. An earlier arrangement let each phase's rules judge
    /// the inputs it recognised and answer <c>None</c> for the rest, meaning "not mine, someone
    /// else decides" — a caller reading that as approval would let an unjudged action through.
    /// Routing by phase and kind happens inside the validator instead, so every input is
    /// judged exactly once and by whoever owns it.
    /// </para>
    /// </remarks>
    public interface IMatchInputValidator
    {
        /// <summary>
        /// The rule <paramref name="input"/> breaks, or <see cref="RejectReason.None"/> when it
        /// is legal. Does not modify <paramref name="state"/>.
        /// </summary>
        RejectReason Validate(GameState state, MatchInput input);
    }
}
