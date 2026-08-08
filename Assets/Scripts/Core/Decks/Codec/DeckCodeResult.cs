#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The result of one <see cref="IDeckCodeCodec.Decode"/> call: either a deck or the
    /// category that explains the refusal, never a mixture of the two.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Deck"/> is null on failure, so a caller cannot consume a half-decoded deck
    /// by forgetting to check <see cref="Success"/>. That matters more here than usual:
    /// Requirement 3.12 asks the deck builder to keep the deck currently being edited
    /// untouched on a failed import, and it can only do that if the codec never hands it
    /// something partial to merge in.
    /// </para>
    /// <para>
    /// Failure is one category rather than a list, because Requirement 3.12 asks for the
    /// reason the import failed. Where that category is
    /// <see cref="DeckCodeFailureKind.ViolatesDeckRules"/> the broken rules are carried in
    /// <see cref="Violations"/>, letting the UI name them exactly as it does for an edit
    /// rejected in the builder (Requirement 3.6).
    /// </para>
    /// </remarks>
    public sealed class DeckCodeResult
    {
        private static readonly DeckViolation[] NoViolations = Array.Empty<DeckViolation>();

        private readonly DeckViolation[] _violations;

        private DeckCodeResult(
            bool success, Deck? deck, DeckCodeFailureKind failure, DeckViolation[] violations)
        {
            Success = success;
            Deck = deck;
            Failure = failure;
            _violations = violations;
        }

        public bool Success { get; }

        /// <summary>The decoded deck, or null when <see cref="Success"/> is false.</summary>
        public Deck? Deck { get; }

        /// <summary>
        /// Why the code was refused. Meaningful only when <see cref="Success"/> is false.
        /// </summary>
        public DeckCodeFailureKind Failure { get; }

        /// <summary>
        /// The deck rules the decoded deck broke. Non-empty exactly when
        /// <see cref="Failure"/> is <see cref="DeckCodeFailureKind.ViolatesDeckRules"/>.
        /// </summary>
        public IReadOnlyList<DeckViolation> Violations => _violations;

        /// <summary>A code that decoded to <paramref name="deck"/>.</summary>
        public static DeckCodeResult Decoded(Deck deck)
        {
            if (deck == null)
            {
                throw new ArgumentNullException(nameof(deck));
            }

            return new DeckCodeResult(true, deck, default, NoViolations);
        }

        /// <summary>
        /// A code refused for <paramref name="failure"/>, which must not be
        /// <see cref="DeckCodeFailureKind.ViolatesDeckRules"/> — that category carries the
        /// broken rules and is built by <see cref="RuleViolation"/>.
        /// </summary>
        public static DeckCodeResult Rejected(DeckCodeFailureKind failure)
        {
            if (failure == DeckCodeFailureKind.ViolatesDeckRules)
            {
                throw new ArgumentException(
                    nameof(DeckCodeFailureKind.ViolatesDeckRules) + " carries its violations; use "
                        + nameof(RuleViolation) + ".", nameof(failure));
            }

            return new DeckCodeResult(false, null, failure, NoViolations);
        }

        /// <summary>
        /// A code that parsed and resolved but decoded to a deck breaking Requirement 3.2
        /// or 3.3.
        /// </summary>
        /// <param name="violations">The broken rules; at least one.</param>
        public static DeckCodeResult RuleViolation(IReadOnlyList<DeckViolation> violations)
        {
            if (violations == null)
            {
                throw new ArgumentNullException(nameof(violations));
            }

            if (violations.Count == 0)
            {
                throw new ArgumentException(
                    "A rule violation carries at least one violation.", nameof(violations));
            }

            var copy = new DeckViolation[violations.Count];
            for (int i = 0; i < violations.Count; i++)
            {
                copy[i] = violations[i]
                    ?? throw new ArgumentException("A violation must not be null.", nameof(violations));
            }

            return new DeckCodeResult(
                false, null, DeckCodeFailureKind.ViolatesDeckRules, copy);
        }

        /// <summary>Whether any violation of <paramref name="kind"/> was reported.</summary>
        public bool HasViolation(DeckViolationKind kind)
        {
            for (int i = 0; i < _violations.Length; i++)
            {
                if (_violations[i].Kind == kind)
                {
                    return true;
                }
            }

            return false;
        }

        public override string ToString()
        {
            if (Success)
            {
                return "Decoded " + Deck;
            }

            return _violations.Length == 0
                ? "Rejected (" + Failure + ")"
                : "Rejected (" + Failure + ") ["
                    + string.Join<DeckViolation>(", ", _violations) + "]";
        }
    }
}
