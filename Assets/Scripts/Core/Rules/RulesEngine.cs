#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Events;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    /// <summary>
    /// The authoritative rules engine: owns one match's <see cref="GameState"/> and answers one
    /// <see cref="MatchInput"/> at a time through a fixed pipeline.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The state lives in a private field and is replaced wholesale, never edited in place. Each
    /// input is tried out on a clone and the clone is swapped in only once it has been accepted
    /// and checked, so a rejection cannot have touched the live state even part way
    /// (Requirement 10.3).
    /// </para>
    /// <para>
    /// The pipeline is the same for every input: validate, mutate, settle effects, converge
    /// deaths, judge the outcome, assert the invariants, swap in. Stages the engine does not have
    /// yet are present as seams with stand-in implementations (see <see cref="IEffectResolver"/>,
    /// <see cref="IDeathProcessor"/>, <see cref="IOutcomeJudge"/>), so the shape of the pipeline
    /// does not change as those tasks land.
    /// </para>
    /// <para>
    /// Nothing here reads a clock, a GUID source or a global random source. Time arrives as
    /// <see cref="MatchInput.MatchClockMs"/> and randomness comes from the state's own
    /// <c>MatchRandom</c>, which is what makes a match replayable field for field from its seed
    /// and its recorded inputs (Requirements 4.9, 15.6).
    /// </para>
    /// </remarks>
    public sealed class RulesEngine : IRulesEngine
    {
        /// <inheritdoc/>
        public GameState State => _state;

        private readonly IMatchInputValidator _validator;
        private readonly IMatchInputMutator _mutator;
        private readonly IEffectResolver _effectResolver;
        private readonly IDeathProcessor _deathProcessor;
        private readonly IOutcomeJudge _outcomeJudge;

        private GameState _state;

        public RulesEngine(GameState state)
            : this(
                state,
                MatchInputValidator.Instance,
                MatchInputMutator.Instance,
                PendingEffectResolver.Instance,
                PendingDeathProcessor.Instance,
                PendingOutcomeJudge.Instance)
        {
        }

        /// <summary>
        /// An engine with its pipeline stages supplied explicitly, for the tasks that replace a
        /// stand-in stage with the real one and for tests that need to observe a single stage.
        /// </summary>
        public RulesEngine(
            GameState state,
            IMatchInputValidator validator,
            IMatchInputMutator mutator,
            IEffectResolver effectResolver,
            IDeathProcessor deathProcessor,
            IOutcomeJudge outcomeJudge)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            _state = state;
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            _mutator = mutator ?? throw new ArgumentNullException(nameof(mutator));
            _effectResolver = effectResolver ?? throw new ArgumentNullException(nameof(effectResolver));
            _deathProcessor = deathProcessor ?? throw new ArgumentNullException(nameof(deathProcessor));
            _outcomeJudge = outcomeJudge ?? throw new ArgumentNullException(nameof(outcomeJudge));
        }

        public static GameState CreateMatch(MatchSetup setup)
        {
            return CreateMatch(setup, out _);
        }

        public static GameState CreateMatch(MatchSetup setup, out PlayerSide sideOfPlayerA)
        {
            GameState state = MatchFactory.CreateMatch(setup, out sideOfPlayerA);
            MulliganRules.Begin(state);
            return state;
        }

        /// <summary>An engine already driving a fresh match built from <paramref name="setup"/>.</summary>
        public static RulesEngine StartMatch(MatchSetup setup)
        {
            return new RulesEngine(CreateMatch(setup));
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <para>
        /// <strong>Deviation from design.md's skeleton, behaviour-preserving.</strong> The design
        /// clones first and then validates the clone; this validates first and clones only once
        /// the input has been accepted. Validation is read-only, so both orders judge the input
        /// identically and both leave the state untouched on rejection — but the design's order
        /// pays for a deep copy of the whole match on every rejection, and rejections are the
        /// common case for a misbehaving client and the bulk of the work in the 1000 iteration
        /// rejection property test (Property 16). Nothing else about the skeleton changes.
        /// </para>
        /// <para>
        /// The invariant check is a real check rather than a <c>Debug.Assert</c>: an assert
        /// compiles out of a release build, and a state that broke Requirement 7.13 would then be
        /// handed to clients and written to the match log instead of stopping the match.
        /// </para>
        /// </remarks>
        public ApplyResult Apply(MatchInput input)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            RejectReason reason = _validator.Validate(_state, input);
            if (reason != RejectReason.None)
            {
                return ApplyResult.Reject(reason);
            }

            GameState candidate = _state.Clone();
            var events = new List<GameEvent>();

            candidate.MatchClockMs = input.MatchClockMs;

            _mutator.Execute(candidate, input, events);
            _effectResolver.Drain(candidate, events);
            _deathProcessor.RunToFixpoint(candidate, events);
            _outcomeJudge.Evaluate(candidate, input, events);

            RequireInvariants(candidate, input);

            _state = candidate;
            return ApplyResult.Accept(events);
        }

        private static void RequireInvariants(GameState candidate, MatchInput input)
        {
            if (StateInvariants.Check(candidate))
            {
                return;
            }

            IReadOnlyList<InvariantViolation> violations = StateInvariants.Collect(candidate);
            throw new InvalidOperationException(
                "Applying " + input + " broke a match invariant: "
                    + (violations.Count > 0 ? violations[0].ToString() : "unknown") + ".");
        }
    }
}
