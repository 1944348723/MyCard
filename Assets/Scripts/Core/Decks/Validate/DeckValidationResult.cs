#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The verdict of <see cref="IDeckValidator"/> on one deck: whether it is legal, whether
    /// it is merely incomplete, and every constraint it violates.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The three-way distinction exists because Requirement 3.9 treats "fewer than 30 cards"
    /// differently from every other violation: such a deck may still be saved, marked
    /// incomplete, and is only barred from starting a Match. Every other violation makes a
    /// deck simply illegal.
    /// </para>
    /// <para>
    /// So <see cref="IsIncomplete"/> is true only when <see cref="DeckViolationKind.TotalCount"/>
    /// is the *only* thing wrong and the deck is under-filled — an over-filled deck, or an
    /// under-filled one that also breaks another rule, is illegal instead. Because
    /// <see cref="IsLegal"/> already implies exactly 30 cards, the two are mutually exclusive
    /// and <see cref="IsPlayable"/> coincides with <see cref="IsLegal"/>; it is spelled out as
    /// its own member because that is the question the deck select screen asks
    /// (Requirement 14.3).
    /// </para>
    /// </remarks>
    public sealed class DeckValidationResult
    {
        private static readonly DeckViolation[] NoViolations = Array.Empty<DeckViolation>();

        private readonly DeckViolation[] _violations;

        private DeckValidationResult(bool isLegal, bool isIncomplete, DeckViolation[] violations)
        {
            IsLegal = isLegal;
            IsIncomplete = isIncomplete;
            _violations = violations;
        }

        /// <summary>
        /// Whether the deck satisfies every constraint of Requirements 3.2 through 3.5,
        /// which includes summing to exactly 30 copies. True exactly when
        /// <see cref="Violations"/> is empty.
        /// </summary>
        public bool IsLegal { get; }

        /// <summary>
        /// Whether the deck breaks nothing but the copy total and holds fewer than 30 cards
        /// (Requirement 3.9): saveable, but not playable.
        /// </summary>
        public bool IsIncomplete { get; }

        /// <summary>
        /// Whether the deck may be used to start a Match (Requirements 3.8, 3.9).
        /// </summary>
        public bool IsPlayable => IsLegal && !IsIncomplete;

        /// <summary>
        /// Every violated constraint. The set of <see cref="DeckViolation.Kind"/> values is
        /// exactly the set of constraints the deck breaks (Requirement 3.6), with at most one
        /// entry per (category, card) pair.
        /// </summary>
        public IReadOnlyList<DeckViolation> Violations => _violations;

        /// <summary>A deck that breaks nothing.</summary>
        public static DeckValidationResult Legal()
        {
            return new DeckValidationResult(true, false, NoViolations);
        }

        /// <summary>
        /// A deck whose only violation is holding fewer than 30 cards (Requirement 3.9).
        /// </summary>
        /// <param name="violations">
        /// Must consist solely of <see cref="DeckViolationKind.TotalCount"/>; anything else
        /// makes the deck illegal rather than incomplete.
        /// </param>
        public static DeckValidationResult Incomplete(IReadOnlyList<DeckViolation> violations)
        {
            DeckViolation[] copy = Copy(violations);
            if (copy.Length == 0)
            {
                throw new ArgumentException(
                    "An incomplete deck violates " + nameof(DeckViolationKind.TotalCount) + ".",
                    nameof(violations));
            }

            for (int i = 0; i < copy.Length; i++)
            {
                if (copy[i].Kind != DeckViolationKind.TotalCount)
                {
                    throw new ArgumentException(
                        "An incomplete deck violates nothing but "
                            + nameof(DeckViolationKind.TotalCount) + "; found " + copy[i].Kind + ".",
                        nameof(violations));
                }
            }

            return new DeckValidationResult(false, true, copy);
        }

        /// <summary>A deck that breaks at least one constraint and is not merely incomplete.</summary>
        public static DeckValidationResult Illegal(IReadOnlyList<DeckViolation> violations)
        {
            DeckViolation[] copy = Copy(violations);
            if (copy.Length == 0)
            {
                throw new ArgumentException(
                    "An illegal deck carries at least one violation.", nameof(violations));
            }

            return new DeckValidationResult(false, false, copy);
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
            if (IsLegal)
            {
                return "Legal";
            }

            string state = IsIncomplete ? "Incomplete" : "Illegal";
            return state + " [" + string.Join<DeckViolation>(", ", _violations) + "]";
        }

        private static DeckViolation[] Copy(IReadOnlyList<DeckViolation> violations)
        {
            if (violations == null)
            {
                throw new ArgumentNullException(nameof(violations));
            }

            var copy = new DeckViolation[violations.Count];
            for (int i = 0; i < violations.Count; i++)
            {
                copy[i] = violations[i]
                    ?? throw new ArgumentException("A violation must not be null.", nameof(violations));
            }

            return copy;
        }
    }
}
