#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// The result of one <see cref="ICardParser.Parse"/> call: either a pool or the
    /// complete list of reasons the text was refused, never a mixture of the two.
    /// </summary>
    /// <remarks>
    /// The all-or-nothing shape is the structural half of Requirement 1.5 (reject the whole
    /// text and produce no partial load result). Because <see cref="Pool"/> is null on
    /// failure, a caller cannot accidentally consume a half-validated pool by ignoring
    /// <see cref="Success"/>; the load-status state machine that keeps the previously
    /// loaded pool is layered on top of this outcome rather than built into it.
    /// </remarks>
    public readonly struct ParseOutcome
    {
        private static readonly ParseError[] NoErrors = Array.Empty<ParseError>();

        private ParseOutcome(bool success, CardPool? pool, IReadOnlyList<ParseError> errors)
        {
            Success = success;
            Pool = pool;
            Errors = errors;
        }

        public bool Success { get; }

        /// <summary>The parsed pool, or null when <see cref="Success"/> is false.</summary>
        public CardPool? Pool { get; }

        /// <summary>
        /// Every violation found, in ascending line order; empty when
        /// <see cref="Success"/> is true.
        /// </summary>
        public IReadOnlyList<ParseError> Errors { get; }

        public static ParseOutcome Loaded(CardPool pool)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            return new ParseOutcome(true, pool, NoErrors);
        }

        public static ParseOutcome Rejected(IReadOnlyList<ParseError> errors)
        {
            if (errors == null)
            {
                throw new ArgumentNullException(nameof(errors));
            }

            if (errors.Count == 0)
            {
                throw new ArgumentException(
                    "A rejection must carry at least one error.", nameof(errors));
            }

            return new ParseOutcome(false, null, errors);
        }

        public override string ToString()
        {
            return Success
                ? "Loaded " + (Pool == null ? 0 : Pool.Count) + " cards"
                : "Rejected with " + Errors.Count + " error(s)";
        }
    }

    /// <summary>
    /// Turns card data file text into a <see cref="CardPool"/>.
    /// </summary>
    public interface ICardParser
    {
        /// <summary>
        /// Validates the whole text and either returns a pool or every violation found.
        /// </summary>
        /// <remarks>
        /// The parse is total: it does not stop at the first violation, and it does not
        /// build a partial pool (Requirements 1.5, 1.6, 1.7).
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        ParseOutcome Parse(string text);
    }
}