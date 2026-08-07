#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// Whether a <see cref="CardPoolStore"/> has ever completed a successful load.
    /// </summary>
    /// <remarks>
    /// The distinction matters at startup: an empty pool alone cannot tell a caller
    /// whether the card data was missing or merely rejected, and Requirement 1.11 asks for
    /// the not-loaded state to be observable so the client can show a data-corruption
    /// notice instead of opening a match against an empty pool.
    /// </remarks>
    public enum LoadStatus
    {
        /// <summary>No load has ever succeeded; <see cref="CardPoolStore.Pool"/> is empty.</summary>
        NotLoaded = 0,

        /// <summary>A load has succeeded; <see cref="CardPoolStore.Pool"/> is that result.</summary>
        Loaded = 1,
    }

    /// <summary>
    /// Holds the last successfully loaded <see cref="CardPool"/> and the load status that
    /// goes with it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="ParseOutcome"/> already guarantees a parse is all-or-nothing; this class
    /// is the other half of Requirement 1.5 — the part that survives across calls. A
    /// rejected <see cref="Reload"/> leaves <see cref="Pool"/> and <see cref="Status"/>
    /// byte-for-byte as they were, so a bad edit to a card data file cannot degrade a
    /// running build to a partial or empty pool.
    /// </para>
    /// <para>
    /// Before the first success the store exposes <see cref="CardPool.Empty"/> rather than
    /// null (Requirement 1.11): callers that only read cards need no null check, and the
    /// ones that must refuse to continue key off <see cref="Status"/> instead of guessing
    /// from a zero count.
    /// </para>
    /// </remarks>
    public sealed class CardPoolStore
    {
        public LoadStatus Status { get; private set; }

        /// <summary>
        /// The last successfully loaded pool, or <see cref="CardPool.Empty"/> while
        /// <see cref="Status"/> is <see cref="LoadStatus.NotLoaded"/>. Never null.
        /// </summary>
        public CardPool Pool { get; private set; }

        /// <summary>
        /// The errors from the most recent rejection, empty after a successful load and
        /// before the first <see cref="Reload"/>.
        /// </summary>
        /// <remarks>
        /// The same list the failing <see cref="Reload"/> returned, kept so a caller that
        /// discarded the outcome — a startup path that reloads in one place and reports in
        /// another — can still show every offending line (Requirement 1.5).
        /// </remarks>
        public IReadOnlyList<ParseError> LastErrors { get; private set; }

        private static readonly ParseError[] NoErrors = Array.Empty<ParseError>();
        private readonly ICardParser _parser;

        public CardPoolStore(ICardParser parser)
        {
            if (parser == null)
            {
                throw new ArgumentNullException(nameof(parser));
            }

            _parser = parser;
            Pool = CardPool.Empty;
            Status = LoadStatus.NotLoaded;
            LastErrors = NoErrors;
        }


        /// <summary>
        /// Parses <paramref name="text"/> and, only if it parses cleanly, replaces
        /// <see cref="Pool"/> with the result.
        /// </summary>
        /// <returns>
        /// The parser's outcome unchanged, so the caller sees the complete error list
        /// rather than just the fact that the load failed.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        public ParseOutcome Reload(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            ParseOutcome outcome = _parser.Parse(text);
            if (outcome.Success && outcome.Pool != null)
            {
                Pool = outcome.Pool;
                Status = LoadStatus.Loaded;
                LastErrors = NoErrors;
            }
            else
            {
                // Pool and Status are deliberately left alone: on a first-ever failure that
                // keeps the empty/NotLoaded pair, and after an earlier success it keeps that
                // success (Requirements 1.5, 1.11).
                LastErrors = outcome.Errors;
            }

            return outcome;
        }
    }
}
