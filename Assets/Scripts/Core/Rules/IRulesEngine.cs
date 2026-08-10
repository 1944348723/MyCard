#nullable enable
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The authoritative rules engine of one match: it owns the single
    /// <see cref="GameState"/> and answers one <see cref="MatchInput"/> at a time
    /// (Requirements 10.1, 10.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// One instance per match, driven by a single thread. The host feeds it inputs in arrival
    /// order and waits for each answer before submitting the next, which is what Requirement
    /// 10.2 asks for; the engine itself holds no lock and does no queueing.
    /// </para>
    /// <para>
    /// The engine reads no clock, no GUID source and no global random source. Time enters only
    /// as <see cref="MatchInput.MatchClockMs"/> and randomness only through
    /// <c>GameState.Random</c>, so the same seed and the same input sequence replay field for
    /// field (Requirements 4.9, 15.6).
    /// </para>
    /// <para>
    /// <strong>Deviation from design.md.</strong> The design declares match creation on this
    /// interface as <c>static GameState CreateMatch(MatchSetup setup)</c>. Static interface
    /// members need C# 11 and .NET 7; this assembly targets the Unity C# 9 / netstandard2.1
    /// toolchain, where a <c>static</c> member cannot be part of an interface contract. Match
    /// creation therefore lives as <see cref="RulesEngine.CreateMatch(MatchSetup)"/> on the
    /// concrete engine. Nothing is lost: creation has no receiver to dispatch on, so it was
    /// never a polymorphic operation, and a host that wants to substitute an engine
    /// implementation substitutes the creation call with it.
    /// </para>
    /// </remarks>
    public interface IRulesEngine
    {
        /// <summary>
        /// The authoritative state as it stands. Callers read it and never write it: every
        /// change goes through <see cref="Apply"/>, which is the only way the engine's own
        /// invariant checking and event production can stay in step with the state
        /// (Requirement 10.1).
        /// </summary>
        GameState State { get; }

        /// <summary>
        /// Judges <paramref name="input"/> and, if it is legal, advances
        /// <see cref="State"/> to the state it produces.
        /// </summary>
        /// <remarks>
        /// A rejection leaves <see cref="State"/> equal field for field to what it was and
        /// carries no events (Requirement 10.3). An illegal input is ordinary control flow, so
        /// it comes back as a rejection with a reason rather than as an exception.
        /// </remarks>
        ApplyResult Apply(MatchInput input);
    }
}
