#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// The category of a single card-text violation, as reported by <c>Card_Parser</c>.
    /// </summary>
    /// <remarks>
    /// Requirements 1.5 and 1.7 ask for the offending line, card ID and field name; the
    /// category is what makes a report actionable rather than merely locating the problem.
    /// The categories are mutually exclusive per (line, field) pair: the parser stops
    /// checking a field once it has classified it, so one field never yields two errors.
    /// </remarks>
    public enum ParseErrorKind
    {
        /// <summary>
        /// The text could not be read as the format requires: the line is not a single
        /// well-formed JSON object (so no field could be recovered), a field carries a JSON
        /// type the schema does not allow (a quoted number where an integer belongs), or a
        /// string field is not well-formed UTF-16 (it contains an unpaired surrogate).
        /// Distinct from <see cref="OutOfRange"/>, which is a well-typed value outside the
        /// range its field permits.
        /// </summary>
        Malformed = 0,

        /// <summary>A field required for this card type is absent (Requirements 1.1, 1.2, 1.3).</summary>
        MissingField = 1,

        /// <summary>The value is well-typed but outside the range the field allows.</summary>
        OutOfRange = 2,

        /// <summary>The value is not a member of the field's enumeration.</summary>
        BadEnum = 3,

        /// <summary>The card ID repeats within the text (Requirement 1.6).</summary>
        DuplicateId = 4,

        /// <summary>The effect script reference names no registered script (Requirement 1.7).</summary>
        UnknownEffectScript = 5,

        /// <summary>The object carries a field outside the schema for its card type.</summary>
        UnknownField = 6,
    }

    /// <summary>
    /// One violation found while parsing a card text.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A rejected text yields the complete list of these in one pass (Requirement 1.5):
    /// the parser never stops at the first problem, because a designer fixing card data
    /// wants the whole list, not one error per edit-and-retry cycle.
    /// </para>
    /// <para>
    /// <see cref="LineNumber"/> counts physical lines from 1, including the blank and
    /// comment lines the parser otherwise ignores. That is the only numbering that matches
    /// what an editor shows, which is the point of reporting a line at all.
    /// </para>
    /// </remarks>
    public sealed class ParseError
    {
        /// <summary>The 1-based physical line the violation sits on.</summary>
        public int LineNumber { get; }

        /// <summary>
        /// The card ID of the offending entry, or null when the line itself could not be
        /// read far enough to recover one.
        /// </summary>
        public string? CardId { get; }

        /// <summary>
        /// The offending field name as spelled in the card data format, or null when the
        /// violation is not attributable to a single field (a malformed line).
        /// </summary>
        public string? FieldName { get; }

        public ParseErrorKind Kind { get; }

        /// <summary>
        /// For <see cref="ParseErrorKind.DuplicateId"/>, every line the card ID occurs on,
        /// ascending (Requirement 1.6). Empty for every other category.
        /// </summary>
        public IReadOnlyList<int> DuplicateLines { get; }

        private static readonly int[] NoDuplicateLines = Array.Empty<int>();

        private ParseError(
            int lineNumber,
            string? cardId,
            string? fieldName,
            ParseErrorKind kind,
            IReadOnlyList<int> duplicateLines)
        {
            LineNumber = lineNumber;
            CardId = cardId;
            FieldName = fieldName;
            Kind = kind;
            DuplicateLines = duplicateLines;
        }


        /// <summary>A line that is not a single well-formed JSON object.</summary>
        public static ParseError Malformed(int lineNumber)
        {
            return new ParseError(lineNumber, null, null, ParseErrorKind.Malformed, NoDuplicateLines);
        }

        /// <summary>
        /// A field-scoped violation on one entry. <paramref name="cardId"/> may be null
        /// when the entry did not yield a readable ID.
        /// </summary>
        public static ParseError ForField(
            int lineNumber, string? cardId, string fieldName, ParseErrorKind kind)
        {
            if (fieldName == null)
            {
                throw new ArgumentNullException(nameof(fieldName));
            }

            if (kind == ParseErrorKind.DuplicateId)
            {
                throw new ArgumentException(
                    "Use " + nameof(Duplicate) + " so the occurrence lines are carried.", nameof(kind));
            }

            return new ParseError(lineNumber, cardId, fieldName, kind, NoDuplicateLines);
        }

        /// <summary>
        /// A repeated card ID. <paramref name="occurrenceLines"/> lists every line the ID
        /// appears on; the error is anchored at the first of them.
        /// </summary>
        public static ParseError Duplicate(
            string cardId, string fieldName, IReadOnlyList<int> occurrenceLines)
        {
            if (cardId == null)
            {
                throw new ArgumentNullException(nameof(cardId));
            }
            if (fieldName == null)
            {
                throw new ArgumentNullException(nameof(fieldName));
            }
            if (occurrenceLines == null)
            {
                throw new ArgumentNullException(nameof(occurrenceLines));
            }

            if (occurrenceLines.Count < 2)
            {
                throw new ArgumentException(
                    "A duplicate needs at least two occurrence lines.", nameof(occurrenceLines));
            }

            var lines = new int[occurrenceLines.Count];
            for (int i = 0; i < occurrenceLines.Count; i++)
            {
                lines[i] = occurrenceLines[i];
            }

            Array.Sort(lines);
            return new ParseError(lines[0], cardId, fieldName, ParseErrorKind.DuplicateId, lines);
        }

        public override string ToString()
        {
            string where = "line " + LineNumber;
            if (CardId != null)
            {
                where += " card '" + CardId + "'";
            }

            if (FieldName != null)
            {
                where += " field '" + FieldName + "'";
            }

            if (Kind == ParseErrorKind.DuplicateId)
            {
                where += " occurrences [" + string.Join(", ", DuplicateLines) + "]";
            }

            return Kind + " at " + where;
        }
    }
}