#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// Writes a <see cref="CardPool"/> as JSON Lines card data text in canonical form
    /// (Requirement 1.8).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Canonical means four things, and each of them is what makes the text reproducible:
    /// entries ascend by <see cref="CardDefinition.CardId"/> (the order
    /// <see cref="CardPool.Cards"/> already exposes), keys within an entry follow
    /// <see cref="CardFieldNames.CanonicalOrder"/>, only the fields that apply to the card
    /// type are emitted, and every value has exactly one spelling — integers without a
    /// sign, leading zero or exponent, strings with the shortest legal escape.
    /// </para>
    /// <para>
    /// Emitting only applicable fields is not a size optimisation: <c>Card_Parser</c>
    /// reports an inapplicable key as <see cref="ParseErrorKind.UnknownField"/>, so writing
    /// <c>baseAttack</c> on a Spell would produce text the parser refuses and break
    /// Requirement 1.8 outright. Conversely a Minion with 0 attack must still be written,
    /// which is why applicability is decided from <see cref="CardLimits"/> rather than from
    /// whether the nullable happens to carry a value.
    /// </para>
    /// <para>
    /// The writer is hand-rolled rather than delegated to a JSON library because the
    /// guarantee being made is about the bytes, not about the object graph: key order,
    /// escape choice and the absence of insignificant whitespace all have to be pinned, and
    /// a library's defaults are free to change any of them between versions.
    /// </para>
    /// <para>
    /// <see cref="CardDefinition.TargetRule"/> is not written. The card data file names an
    /// effect script; the rule is what the script declares once the registry resolves the
    /// reference, so it is derived state and has no key in the format.
    /// </para>
    /// </remarks>
    public sealed class JsonLinesCardSerializer : ICardSerializer
    {
        /// <summary>
        /// The line separator of the format: LF, never CRLF. A platform-dependent
        /// separator would make the same pool serialize to different bytes on Windows and
        /// on Linux, which is exactly what canonical output rules out.
        /// </summary>
        private const char LineSeparator = '\n';

        public string Serialize(CardPool pool)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }
            IReadOnlyList<CardDefinition> cards = pool.Cards;

            // An empty pool is an empty text, not a lone newline: the parser reads a
            // trailing blank line as an ignorable line either way, but "" is the only
            // spelling with nothing in it.
            var builder = new StringBuilder(cards.Count * 160);
            for (int i = 0; i < cards.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(LineSeparator);
                }

                AppendCard(builder, cards[i]);
            }

            return builder.ToString();
        }

        private static void AppendCard(StringBuilder builder, CardDefinition card)
        {
            builder.Append('{');

            // Canonical key order, spelled through the shared field-name constants so the
            // serializer and the parser cannot drift apart. The separator is driven by how
            // many keys are already written rather than hard-coded per call, so reordering
            // these lines cannot produce a stray or missing comma.
            int written = 0;

            AppendString(builder, CardFieldNames.CardId, card.CardId, ref written);
            AppendString(builder, CardFieldNames.Name, card.Name, ref written);
            AppendString(builder, CardFieldNames.Text, card.Text, ref written);
            AppendInt(builder, CardFieldNames.ManaCost, card.ManaCost, ref written);
            AppendString(builder, CardFieldNames.Type, card.Type.ToString(), ref written);
            AppendString(builder, CardFieldNames.Rarity, card.Rarity.ToString(), ref written);
            AppendString(builder, CardFieldNames.Class, card.Class.ToString(), ref written);
            AppendString(builder, CardFieldNames.EffectScriptRef, card.EffectScriptRef, ref written);

            // Applicability follows the card type, not the nullable's state: a Minion with
            // 0 attack still carries the key, and a Spell never does.
            if (CardLimits.RequiresBaseAttack(card.Type))
            {
                AppendInt(
                    builder, CardFieldNames.BaseAttack,
                    Required(card, CardFieldNames.BaseAttack, card.BaseAttack), ref written);
            }

            if (CardLimits.RequiresBaseHealth(card.Type))
            {
                AppendInt(
                    builder, CardFieldNames.BaseHealth,
                    Required(card, CardFieldNames.BaseHealth, card.BaseHealth), ref written);
            }

            if (CardLimits.RequiresDurability(card.Type))
            {
                AppendInt(
                    builder, CardFieldNames.Durability,
                    Required(card, CardFieldNames.Durability, card.Durability), ref written);
            }

            builder.Append('}');
        }

        /// <summary>
        /// Unwraps a field the card type requires. The <see cref="CardDefinition"/>
        /// constructor already rejects a Minion without health, so a null here means the
        /// model was bypassed; failing loudly beats writing text the parser would then
        /// reject for a reason pointing at the data rather than at the code.
        /// </summary>
        private static int Required(CardDefinition card, string field, int? value)
        {
            if (!value.HasValue)
            {
                throw new InvalidOperationException(
                    "Card '" + card.CardId + "' is a " + card.Type + " and must carry " + field + ".");
            }

            return value.Value;
        }

        private static void AppendString(
            StringBuilder builder, string field, string value, ref int written)
        {
            AppendKey(builder, field, ref written);
            AppendQuoted(builder, value);
        }

        private static void AppendInt(
            StringBuilder builder, string field, int value, ref int written)
        {
            AppendKey(builder, field, ref written);

            // Invariant culture: a culture with its own digits or sign would emit a token
            // that is not JSON at all. Every value the format admits is non-negative and
            // small, so this is a plain digit run with no leading zero and no exponent.
            builder.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendKey(StringBuilder builder, string field, ref int written)
        {
            if (written > 0)
            {
                builder.Append(',');
            }

            AppendQuoted(builder, field);
            builder.Append(':');
            written++;
        }

        /// <summary>
        /// Writes a JSON string with the shortest escape that keeps the value readable
        /// back: the two mandatory escapes, the short forms for the control characters
        /// that have one, and <c>\uXXXX</c> for the remaining C0 controls.
        /// </summary>
        /// <remarks>
        /// Non-ASCII text is written through as-is, because the file is UTF-8 and a
        /// designer reading the data file should see 火球术 rather than a run of escapes.
        /// Unpaired surrogates are the one exception: they cannot be encoded as UTF-8, so
        /// they are escaped to keep the text well-formed instead of silently becoming a
        /// replacement character on write.
        /// </remarks>
        private static void AppendQuoted(StringBuilder builder, string value)
        {
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        continue;
                    case '\\':
                        builder.Append("\\\\");
                        continue;
                    case '\b':
                        builder.Append("\\b");
                        continue;
                    case '\f':
                        builder.Append("\\f");
                        continue;
                    case '\n':
                        builder.Append("\\n");
                        continue;
                    case '\r':
                        builder.Append("\\r");
                        continue;
                    case '\t':
                        builder.Append("\\t");
                        continue;
                }

                if (c < ' ')
                {
                    AppendUnicodeEscape(builder, c);
                    continue;
                }

                if (char.IsSurrogate(c) && !IsPairedSurrogate(value, i))
                {
                    AppendUnicodeEscape(builder, c);
                    continue;
                }

                builder.Append(c);
            }

            builder.Append('"');
        }

        private static bool IsPairedSurrogate(string value, int index)
        {
            if (char.IsHighSurrogate(value[index]))
            {
                return index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]);
            }

            return index > 0 && char.IsHighSurrogate(value[index - 1]);
        }

        private static void AppendUnicodeEscape(StringBuilder builder, char c)
        {
            builder.Append("\\u");
            builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
        }
    }
}
