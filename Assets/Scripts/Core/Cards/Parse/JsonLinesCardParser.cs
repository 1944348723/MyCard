#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyCard.Core.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyCard.Core.Cards
{
    /// <summary>
    /// Parses the JSON Lines card data format into a <see cref="CardPool"/>, reporting
    /// every violation of Requirements 1.1 through 1.7 and 1.12 in a single pass.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One physical line carries one card entry. Blank lines and lines whose first
    /// non-space character is <c>#</c> are skipped but still consume a line number, so a
    /// reported line always matches what an editor shows (Requirement 1.5).
    /// </para>
    /// <para>
    /// The parse is deliberately two-phase: every line is validated into a candidate
    /// definition first, and the <see cref="CardPool"/> is constructed only once the error
    /// list is empty. Constructing eagerly would surface violations one exception at a
    /// time, which cannot satisfy "return the errors for the whole text" (Requirement 1.5),
    /// and would leak a half-built pool.
    /// </para>
    /// <para>
    /// Determinism: field violations within a line are reported in
    /// <see cref="CardFieldNames.CanonicalOrder"/> regardless of the key order in the
    /// input, duplicate IDs are walked in ordinal card-ID order rather than in dictionary
    /// order, and the final report is stably ordered by line. The same text therefore
    /// always yields the same report in the same sequence.
    /// </para>
    /// </remarks>
    public sealed class JsonLinesCardParser : ICardParser
    {
        private static readonly Dictionary<string, int> CardTypeValues = BuildEnumMap(typeof(CardType));
        private static readonly Dictionary<string, int> RarityValues = BuildEnumMap(typeof(Rarity));
        private static readonly Dictionary<string, int> HeroClassValues = BuildEnumMap(typeof(HeroClass));

        private readonly IEffectScriptRegistry _effectScripts;

        /// <param name="effectScripts">
        /// Resolves effect script references so that a reference to an unregistered script
        /// is rejected (Requirement 1.7). Injected rather than constructed here: the parser
        /// must not decide which scripts a build ships.
        /// </param>
        public JsonLinesCardParser(IEffectScriptRegistry effectScripts)
        {
            _effectScripts = effectScripts ?? throw new ArgumentNullException(nameof(effectScripts));
        }

        public ParseOutcome Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(text);
            }

            var errors = new List<ParseError>();
            var candidates = new List<CardDefinition>();

            // First-seen order plus per-ID occurrence lines: duplicates are reported with
            // every line the ID appears on (Requirement 1.6), and the ordering never
            // depends on dictionary iteration order.
            var idOrder = new List<string>();
            var occurrences = new Dictionary<string, List<int>>(StringComparer.Ordinal);

            int entryCount = 0;
            int limitExceededLine = -1;
            string? limitExceededCardId = null;

            string[] lines = SplitLines(text);
            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                if (IsIgnorable(lines[i]))
                {
                    continue;
                }

                entryCount++;

                JObject? obj = TryParseObject(lines[i]);
                if (obj == null)
                {
                    errors.Add(ParseError.Malformed(lineNumber));
                    continue;
                }

                string? cardId = ReadCardIdForAttribution(obj);
                if (cardId != null)
                {
                    if (!occurrences.TryGetValue(cardId, out List<int>? lineList))
                    {
                        lineList = new List<int>(1);
                        occurrences.Add(cardId, lineList);
                        idOrder.Add(cardId);
                    }

                    lineList.Add(lineNumber);
                }

                if (entryCount > CardLimits.MaxCardEntriesPerText && limitExceededLine < 0)
                {
                    limitExceededLine = lineNumber;
                    limitExceededCardId = cardId;
                }

                int errorsBefore = errors.Count;
                CardDefinition? candidate = ValidateEntry(obj, lineNumber, cardId, errors);
                if (candidate != null && errors.Count == errorsBefore)
                {
                    candidates.Add(candidate);
                }
            }

            // Requirement 1.4 admits at most 2000 entries. Reported once, anchored at the
            // first entry past the limit, after every line has still been validated so the
            // report stays complete.
            if (limitExceededLine >= 0)
            {
                errors.Add(ParseError.ForField(
                    limitExceededLine, limitExceededCardId, CardFieldNames.CardEntry,
                    ParseErrorKind.OutOfRange));
            }

            AppendDuplicateErrors(idOrder, occurrences, errors);

            if (errors.Count > 0)
            {
                // Stable ordering by line; OrderBy preserves the emission order of errors
                // sharing a line, which is canonical field order.
                return ParseOutcome.Rejected(errors.OrderBy(e => e.LineNumber).ToArray());
            }

            return ParseOutcome.Loaded(new CardPool(candidates));
        }

        /// <summary>
        /// Validates one entry and returns the definition it describes, or null when the
        /// entry violated anything. Every violation found is appended to
        /// <paramref name="errors"/>; the method never stops at the first one.
        /// </summary>
        private CardDefinition? ValidateEntry(
            JObject obj, int lineNumber, string? cardId, List<ParseError> errors)
        {
            // The card type gates which optional fields apply, so it is resolved up front
            // even though its own violation is reported at its canonical position.
            bool hasType = TryReadEnum(
                obj, CardFieldNames.Type, lineNumber, cardId, CardTypeValues,
                out int typeValue, out ParseError? typeError);
            var type = (CardType)typeValue;

            AppendUnknownFieldErrors(obj, lineNumber, cardId, hasType, type, errors);

            bool ok = true;

            ok &= TryReadBoundedString(
                obj, CardFieldNames.CardId, lineNumber, cardId,
                CardLimits.CardIdMinLength, CardLimits.CardIdMaxLength, errors, out string id);
            ok &= TryReadBoundedString(
                obj, CardFieldNames.Name, lineNumber, cardId,
                CardLimits.NameMinLength, CardLimits.NameMaxLength, errors, out string name);
            ok &= TryReadBoundedString(
                obj, CardFieldNames.Text, lineNumber, cardId,
                CardLimits.TextMinLength, CardLimits.TextMaxLength, errors, out string cardText);
            ok &= TryReadBoundedInt(
                obj, CardFieldNames.ManaCost, lineNumber, cardId,
                CardLimits.ManaCostMin, CardLimits.ManaCostMax, errors, out int manaCost);

            if (typeError != null)
            {
                errors.Add(typeError);
            }

            ok &= hasType;

            ok &= TryReadEnum(
                obj, CardFieldNames.Rarity, lineNumber, cardId, RarityValues,
                out int rarityValue, out ParseError? rarityError);
            if (rarityError != null)
            {
                errors.Add(rarityError);
            }

            ok &= TryReadEnum(
                obj, CardFieldNames.Class, lineNumber, cardId, HeroClassValues,
                out int classValue, out ParseError? classError);
            if (classError != null)
            {
                errors.Add(classError);
            }

            ok &= TryReadEffectScriptRef(
                obj, lineNumber, cardId, hasType, type, errors, out string effectScriptRef);

            int? baseAttack = null;
            int? baseHealth = null;
            int? durability = null;

            if (hasType)
            {
                ok &= TryReadTypedOptional(
                    obj, CardFieldNames.BaseAttack, lineNumber, cardId,
                    CardLimits.RequiresBaseAttack(type),
                    CardLimits.BaseAttackMin, CardLimits.BaseAttackMax, errors, out baseAttack);
                ok &= TryReadTypedOptional(
                    obj, CardFieldNames.BaseHealth, lineNumber, cardId,
                    CardLimits.RequiresBaseHealth(type),
                    CardLimits.BaseHealthMin, CardLimits.BaseHealthMax, errors, out baseHealth);
                ok &= TryReadTypedOptional(
                    obj, CardFieldNames.Durability, lineNumber, cardId,
                    CardLimits.RequiresDurability(type),
                    CardLimits.DurabilityMin, CardLimits.DurabilityMax, errors, out durability);
            }
            else
            {
                ok = false;
            }

            if (!ok)
            {
                return null;
            }

            return new CardDefinition(
                id, name, cardText, manaCost, type, (Rarity)rarityValue, (HeroClass)classValue,
                effectScriptRef, baseAttack, baseHealth, durability);
        }

        /// <summary>
        /// Reports keys outside the schema, in document order. A key that is a real field
        /// but does not apply to this card type (a <c>baseAttack</c> on a Spell) is
        /// reported the same way: accepting it silently would let a mistyped card type ship
        /// with attributes that never take effect.
        /// </summary>
        private static void AppendUnknownFieldErrors(
            JObject obj, int lineNumber, string? cardId, bool hasType, CardType type,
            List<ParseError> errors)
        {
            foreach (JProperty property in obj.Properties())
            {
                string key = property.Name;
                if (!CardFieldNames.IsKnown(key))
                {
                    errors.Add(ParseError.ForField(
                        lineNumber, cardId, key, ParseErrorKind.UnknownField));
                    continue;
                }

                if (!hasType)
                {
                    // Applicability is unknowable without a valid card type; the type error
                    // itself is already reported.
                    continue;
                }

                bool inapplicable =
                    (string.Equals(key, CardFieldNames.BaseAttack, StringComparison.Ordinal)
                        && !CardLimits.RequiresBaseAttack(type))
                    || (string.Equals(key, CardFieldNames.BaseHealth, StringComparison.Ordinal)
                        && !CardLimits.RequiresBaseHealth(type))
                    || (string.Equals(key, CardFieldNames.Durability, StringComparison.Ordinal)
                        && !CardLimits.RequiresDurability(type));

                if (inapplicable)
                {
                    errors.Add(ParseError.ForField(
                        lineNumber, cardId, key, ParseErrorKind.UnknownField));
                }
            }
        }

        private static void AppendDuplicateErrors(
            List<string> idOrder, Dictionary<string, List<int>> occurrences, List<ParseError> errors)
        {
            var duplicated = new List<string>();
            for (int i = 0; i < idOrder.Count; i++)
            {
                if (occurrences[idOrder[i]].Count > 1)
                {
                    duplicated.Add(idOrder[i]);
                }
            }

            duplicated.Sort(StringComparer.Ordinal);
            for (int i = 0; i < duplicated.Count; i++)
            {
                string id = duplicated[i];
                errors.Add(ParseError.Duplicate(id, CardFieldNames.CardId, occurrences[id]));
            }
        }

        private bool TryReadEffectScriptRef(
            JObject obj, int lineNumber, string? cardId, bool hasType, CardType type,
            List<ParseError> errors, out string effectScriptRef)
        {
            if (!TryReadBoundedString(
                    obj, CardFieldNames.EffectScriptRef, lineNumber, cardId,
                    CardLimits.EffectScriptRefMinLength, CardLimits.EffectScriptRefMaxLength,
                    errors, out effectScriptRef))
            {
                return false;
            }

            if (effectScriptRef.Length == 0)
            {
                // Requirement 1.12: a Spell or Hero_Power must carry a non-empty reference.
                // The key is present, so this is a range violation on the value rather than
                // a missing field.
                if (hasType && CardLimits.RequiresNonEmptyEffectScriptRef(type))
                {
                    errors.Add(ParseError.ForField(
                        lineNumber, cardId, CardFieldNames.EffectScriptRef,
                        ParseErrorKind.OutOfRange));
                    return false;
                }

                // An empty reference means "no script"; there is nothing to resolve.
                return true;
            }

            if (!_effectScripts.IsRegistered(effectScriptRef))
            {
                errors.Add(ParseError.ForField(
                    lineNumber, cardId, CardFieldNames.EffectScriptRef,
                    ParseErrorKind.UnknownEffectScript));
                return false;
            }

            return true;
        }

        private static bool TryReadBoundedString(
            JObject obj, string field, int lineNumber, string? cardId,
            int minLength, int maxLength, List<ParseError> errors, out string value)
        {
            value = string.Empty;
            if (!obj.TryGetValue(field, StringComparison.Ordinal, out JToken? token) || token == null)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.MissingField));
                return false;
            }

            if (token.Type != JTokenType.String)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed));
                return false;
            }

            string? raw = token.Value<string>();
            if (raw == null)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed));
                return false;
            }

            if (raw.Length < minLength || raw.Length > maxLength)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.OutOfRange));
                return false;
            }

            // Requirement 1.1: the value must be well-formed UTF-16. Reported rather than
            // left to the CardDefinition constructor, which would throw out of the parse and
            // lose the rest of the report (Requirement 1.5).
            if (!CardLimits.IsWellFormedText(raw))
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed));
                return false;
            }

            value = raw;
            return true;
        }

        private static bool TryReadBoundedInt(
            JObject obj, string field, int lineNumber, string? cardId, int min, int max,
            List<ParseError> errors, out int value)
        {
            value = 0;
            if (!obj.TryGetValue(field, StringComparison.Ordinal, out JToken? token) || token == null)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.MissingField));
                return false;
            }

            if (!TryCoerceInt(token, out long parsed))
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed));
                return false;
            }

            if (parsed < min || parsed > max)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.OutOfRange));
                return false;
            }

            value = (int)parsed;
            return true;
        }

        /// <summary>
        /// Reads an optional numeric field, enforcing that it is present exactly when the
        /// card type calls for it (Requirements 1.2, 1.3). Presence of an inapplicable
        /// field is reported by the unknown-field pass, so here it only fails the entry.
        /// </summary>
        private static bool TryReadTypedOptional(
            JObject obj, string field, int lineNumber, string? cardId, bool applies,
            int min, int max, List<ParseError> errors, out int? value)
        {
            value = null;
            bool present =
                obj.TryGetValue(field, StringComparison.Ordinal, out JToken? token) && token != null;

            if (!applies)
            {
                return !present;
            }

            if (!present)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.MissingField));
                return false;
            }

            if (!TryCoerceInt(token!, out long parsed))
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed));
                return false;
            }

            if (parsed < min || parsed > max)
            {
                errors.Add(ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.OutOfRange));
                return false;
            }

            value = (int)parsed;
            return true;
        }

        /// <summary>
        /// Reads an enum-valued field by exact ordinal name match. Matching is
        /// case-sensitive on purpose: the serializer writes the declared spelling, so
        /// accepting other casings would admit texts the round trip cannot reproduce.
        /// </summary>
        private static bool TryReadEnum(
            JObject obj, string field, int lineNumber, string? cardId,
            Dictionary<string, int> allowed, out int value, out ParseError? error)
        {
            value = 0;
            error = null;

            if (!obj.TryGetValue(field, StringComparison.Ordinal, out JToken? token) || token == null)
            {
                error = ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.MissingField);
                return false;
            }

            if (token.Type != JTokenType.String)
            {
                error = ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.Malformed);
                return false;
            }

            string? raw = token.Value<string>();
            if (raw != null && allowed.TryGetValue(raw, out int parsed))
            {
                value = parsed;
                return true;
            }

            error = ParseError.ForField(lineNumber, cardId, field, ParseErrorKind.BadEnum);
            return false;
        }

        /// <summary>
        /// Accepts only a JSON integer. A quoted number, a real or a boolean is a schema
        /// violation, not a value to coerce: silent coercion would let the serializer and
        /// parser disagree about what the file says.
        /// </summary>
        private static bool TryCoerceInt(JToken token, out long value)
        {
            value = 0;
            if (token.Type != JTokenType.Integer)
            {
                return false;
            }

            try
            {
                value = Convert.ToInt64(((JValue)token).Value, CultureInfo.InvariantCulture);
                return true;
            }
            catch (OverflowException)
            {
                // A magnitude beyond Int64 is still an integer token; failing to coerce
                // reports it rather than throwing out of the parse.
                return false;
            }
            catch (InvalidCastException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>
        /// Recovers the card ID purely for error attribution, without judging it. A card
        /// whose ID is too long still reports its other violations against that ID, which
        /// is what makes the report navigable.
        /// </summary>
        private static string? ReadCardIdForAttribution(JObject obj)
        {
            if (obj.TryGetValue(CardFieldNames.CardId, StringComparison.Ordinal, out JToken? token)
                && token != null
                && token.Type == JTokenType.String)
            {
                return token.Value<string>();
            }

            return null;
        }

        /// <summary>
        /// Reads the line as exactly one JSON object, or returns null when it is not one.
        /// </summary>
        private static JObject? TryParseObject(string line)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(line)))
                {
                    // Dates must stay strings: a text value that looks like a date would
                    // otherwise come back as a DateTime and break the round trip.
                    reader.DateParseHandling = DateParseHandling.None;

                    // Lets trailing content be detected below rather than thrown, so both
                    // failure modes are handled on one path.
                    reader.SupportMultipleContent = true;

                    if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                    {
                        return null;
                    }

                    JObject obj = JObject.Load(reader);

                    // A second value on the same line: one line carries one entry.
                    return reader.Read() ? null : obj;
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static Dictionary<string, int> BuildEnumMap(Type enumType)
        {
            string[] names = Enum.GetNames(enumType);
            Array values = Enum.GetValues(enumType);
            var map = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                map[names[i]] = Convert.ToInt32(values.GetValue(i), CultureInfo.InvariantCulture);
            }

            return map;
        }

        /// <summary>
        /// Splits on LF and CRLF, keeping every physical line so that line numbers survive.
        /// </summary>
        private static string[] SplitLines(string text)
        {
            // 移除开头BOM
            string body = text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;

            string[] lines = body.Split('\n');
            // 移除末尾'\r'
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length > 0 && line[line.Length - 1] == '\r')
                {
                    lines[i] = line.Substring(0, line.Length - 1);
                }
            }

            return lines;
        }

        /// <summary>
        /// Whether the line carries no entry: blank, whitespace only, or a comment. Such
        /// lines still consume a line number.
        /// </summary>
        private static bool IsIgnorable(string line)
        {
            foreach (char c in line)
            {
                if (char.IsWhiteSpace(c))
                {
                    continue;
                }

                return c == '#';
            }

            return true;
        }
    }
}