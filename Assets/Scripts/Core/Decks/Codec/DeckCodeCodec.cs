#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The default <see cref="IDeckCodeCodec"/>: the varint body of
    /// <see cref="DeckCodeFormat"/> wrapped in unpadded Base64Url
    /// (Requirements 3.10, 3.11, 3.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stateless and therefore safe to share; <see cref="Instance"/> exists so callers need
    /// not allocate one per import.
    /// </para>
    /// <para>
    /// Decoding checks the failure categories in the fixed order they are declared in
    /// <see cref="DeckCodeFailureKind"/>, which is what makes the reported category a
    /// function of the damage rather than of the code path (Property 8). Two orderings carry
    /// real weight: the fingerprint is compared <em>before</em> any ordinal is resolved, so a
    /// code from another pool reports <see cref="DeckCodeFailureKind.PoolMismatch"/> instead
    /// of whatever its stale ordinals happen to hit; and ordinals are resolved before the
    /// deck rules are applied, so an unregistered card is named as such rather than surfacing
    /// as an off-class violation.
    /// </para>
    /// <para>
    /// The rules applied on decode are Requirements 3.2 and 3.3 only — the copy total, the
    /// duplicate and per-entry copy limits, and the Legendary limit — because those are the
    /// two constraints Requirement 3.12 cites. Class membership (3.4) and ownership (3.5) are
    /// deliberately not enforced here: they are properties of the importing account, not of
    /// the code, and a player may legitimately import a code for cards not yet collected and
    /// see the builder name those violations. The importer therefore still runs
    /// <see cref="IDeckValidator"/> against its own pool and collection before offering the
    /// deck for play.
    /// </para>
    /// </remarks>
    public sealed class DeckCodeCodec : IDeckCodeCodec
    {
        public static readonly DeckCodeCodec Instance = new DeckCodeCodec();

        /// <summary>
        /// The name given to a decoded deck, since a code carries no name. Chosen to satisfy
        /// the 1..24 character bound of Requirement 3.1 so the result is always constructible.
        /// </summary>
        public const string DefaultDeckName = "导入的套牌";

        private const string Base64UrlAlphabet =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        public string Encode(Deck deck, CardIndexRegistry registry)
        {
            if (deck == null)
            {
                throw new ArgumentNullException(nameof(deck));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            IReadOnlyList<DeckEntry> entries = deck.Entries;

            // Ordinals are stored as deltas, so they must ascend. Entries carry the order the
            // player arranged them in, which is not it; sorting here is what lets the body
            // stay one byte per entry and is why a decoded deck comes back in ordinal order.
            var ordered = new List<OrdinalEntry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                DeckEntry entry = entries[i];
                if (!registry.TryGetOrdinal(entry.CardId, out int ordinal))
                {
                    throw new ArgumentException(
                        "Card '" + entry.CardId + "' is not in the pool, so it has no ordinal.",
                        nameof(deck));
                }

                ordered.Add(new OrdinalEntry(ordinal, entry.Copies));
            }

            ordered.Sort(CompareByOrdinal);

            var body = new List<byte>(64);
            body.Add(DeckCodeFormat.Version);
            WriteVarint(body, (uint)deck.Class);
            WriteFingerprint(body, registry.Fingerprint);
            WriteVarint(body, (uint)ordered.Count);

            int previousOrdinal = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                OrdinalEntry entry = ordered[i];
                WriteVarint(body, (uint)(entry.Ordinal - previousOrdinal));
                WriteVarint(body, (uint)entry.Copies);
                previousOrdinal = entry.Ordinal;
            }

            string code = ToBase64Url(body);

            // A 30-entry deck comes to roughly 130 characters even against a pool of a few
            // thousand cards, so this cannot fire for any deck the game can build. It stays
            // as a backstop because Requirement 3.10 is a hard promise about the output and
            // silently returning an over-long code would break every importer downstream.
            if (code.Length > DeckCodeFormat.MaxCodeLength)
            {
                throw new InvalidOperationException(
                    "Encoded deck code is " + code.Length + " characters, over the "
                        + DeckCodeFormat.MaxCodeLength + "-character limit.");
            }

            return code;
        }

        public DeckCodeResult Decode(string code, CardIndexRegistry registry)
        {
            return Decode(code, registry, DefaultDeckName);
        }

        /// <summary>
        /// Decodes <paramref name="code"/>, naming the resulting deck
        /// <paramref name="deckName"/>.
        /// </summary>
        /// <remarks>
        /// A code carries no name, so the importer supplies one — typically what the player
        /// typed in the builder.
        /// </remarks>
        /// <param name="deckName">A name meeting the 1..24 character bound of Requirement 3.1.</param>
        public DeckCodeResult Decode(string code, CardIndexRegistry registry, string deckName)
        {
            if (code == null)
            {
                throw new ArgumentNullException(nameof(code));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (!DeckLimits.IsNameValid(deckName))
            {
                throw new ArgumentException(
                    "Deck name must be " + DeckLimits.NameMinLength + ".." + DeckLimits.NameMaxLength
                        + " characters and not entirely whitespace.", nameof(deckName));
            }

            if (code.Length > DeckCodeFormat.MaxCodeLength)
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.TooLong);
            }

            for (int i = 0; i < code.Length; i++)
            {
                if (!DeckCodeFormat.IsVisibleAscii(code[i]))
                {
                    return DeckCodeResult.Rejected(DeckCodeFailureKind.NonAsciiChar);
                }
            }

            if (!TryFromBase64Url(code, out byte[] body))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            var reader = new BodyReader(body);

            if (!reader.TryReadByte(out byte version))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            if (version != DeckCodeFormat.Version)
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadVersion);
            }

            if (!reader.TryReadVarint(out uint heroClassValue))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            // Cast before the range check so that a value outside the enum — including one
            // too large for an int — is reported as an unrecognisable class rather than
            // wrapping around onto a defined member.
            if (heroClassValue > int.MaxValue
                || !CardLimits.IsDefinedHeroClass((HeroClass)(int)heroClassValue))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.UnknownHeroClass);
            }

            var heroClass = (HeroClass)(int)heroClassValue;

            if (!reader.TryReadFingerprint(out uint fingerprint))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            if (fingerprint != registry.Fingerprint)
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.PoolMismatch);
            }

            if (!reader.TryReadVarint(out uint entryCount))
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            // Bounded before allocating: a corrupted count could otherwise ask for a list of
            // four billion entries. The payload cannot actually hold more than it has bytes
            // for, so an over-large count is caught as a truncated body a moment later; this
            // only keeps the intermediate allocation proportionate to the input.
            if (entryCount > (uint)body.Length)
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            var parsed = new List<OrdinalEntry>((int)entryCount);
            long ordinal = 0;
            for (uint i = 0; i < entryCount; i++)
            {
                if (!reader.TryReadVarint(out uint ordinalDelta)
                    || !reader.TryReadVarint(out uint copies))
                {
                    return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
                }

                // A long keeps the running sum honest: deltas that would overflow an int
                // must land outside the pool rather than wrap onto a valid ordinal.
                ordinal += ordinalDelta;
                if (ordinal >= registry.Count)
                {
                    return DeckCodeResult.Rejected(DeckCodeFailureKind.UnknownCardOrdinal);
                }

                // Copies are validated as a deck rule below rather than here, so that "3
                // copies" is reported as the rule it breaks (Requirement 3.2) instead of as
                // a malformed body. Clamped into an int first so the rule check is plain
                // arithmetic.
                int clampedCopies = copies > int.MaxValue ? int.MaxValue : (int)copies;
                parsed.Add(new OrdinalEntry((int)ordinal, clampedCopies));
            }

            if (!reader.IsAtEnd)
            {
                return DeckCodeResult.Rejected(DeckCodeFailureKind.BadBase64);
            }

            var violations = new List<DeckViolation>();
            var seenOrdinals = new HashSet<int>();
            long totalCopies = 0;

            for (int i = 0; i < parsed.Count; i++)
            {
                OrdinalEntry entry = parsed[i];
                string cardId = registry.CardIdOf(entry.Ordinal);
                totalCopies += entry.Copies;

                // Requirement 3.2: one entry per card, at most 2 copies each. A repeated
                // ordinal reaches here as a zero delta.
                if (!seenOrdinals.Add(entry.Ordinal) || !DeckLimits.IsCopiesValid(entry.Copies))
                {
                    AddViolation(violations, DeckViolationKind.DuplicateOrCopies, cardId);
                }

                // Requirement 3.3: a Legendary is held in exactly one copy.
                if (registry.TryGetCard(entry.Ordinal, out CardDefinition? card)
                    && card.Rarity == Rarity.Legendary
                    && entry.Copies > DeckLimits.LegendaryMaxCopies)
                {
                    AddViolation(violations, DeckViolationKind.LegendaryLimit, cardId);
                }
            }

            // Requirement 3.2: the copies sum to exactly 30. An entry count above 30 is
            // reported through this same category — it cannot sum to 30 with at least one
            // copy each, and the deck-level count is the constraint the player recognises.
            if (totalCopies != DeckLimits.RequiredTotalCopies
                || parsed.Count > DeckLimits.MaxEntries)
            {
                AddViolation(violations, DeckViolationKind.TotalCount, null);
            }

            if (violations.Count > 0)
            {
                return DeckCodeResult.RuleViolation(violations);
            }

            var deckEntries = new List<DeckEntry>(parsed.Count);
            for (int i = 0; i < parsed.Count; i++)
            {
                OrdinalEntry entry = parsed[i];
                deckEntries.Add(new DeckEntry(registry.CardIdOf(entry.Ordinal), entry.Copies));
            }

            return DeckCodeResult.Decoded(new Deck(deckName, heroClass, deckEntries));
        }

        private static void AddViolation(
            List<DeckViolation> violations, DeckViolationKind kind, string? cardId)
        {
            // Deduplicated by (category, card) to match DeckValidator, so the reported set of
            // categories is exactly the set of rules broken.
            for (int i = 0; i < violations.Count; i++)
            {
                if (violations[i].Kind == kind
                    && string.Equals(violations[i].CardId, cardId, StringComparison.Ordinal))
                {
                    return;
                }
            }

            violations.Add(cardId == null
                ? DeckViolation.ForDeck(kind)
                : DeckViolation.ForCard(kind, cardId));
        }

        private static int CompareByOrdinal(OrdinalEntry left, OrdinalEntry right)
        {
            return left.Ordinal.CompareTo(right.Ordinal);
        }

        private static void WriteVarint(List<byte> body, uint value)
        {
            // Unsigned LEB128: seven bits per byte, low group first, high bit marking
            // continuation.
            while (value >= 0x80)
            {
                body.Add((byte)(value | 0x80));
                value >>= 7;
            }

            body.Add((byte)value);
        }

        private static void WriteFingerprint(List<byte> body, uint fingerprint)
        {
            for (int i = 0; i < DeckCodeFormat.FingerprintByteCount; i++)
            {
                body.Add((byte)(fingerprint >> (8 * i)));
            }
        }

        private static string ToBase64Url(List<byte> body)
        {
            string standard = Convert.ToBase64String(body.ToArray());

            var buffer = new char[standard.Length];
            int length = 0;
            for (int i = 0; i < standard.Length; i++)
            {
                char c = standard[i];
                if (c == '=')
                {
                    // Padding is dropped: it carries no information and the decoder restores
                    // it from the length.
                    break;
                }

                buffer[length++] = c switch
                {
                    '+' => '-',
                    '/' => '_',
                    _ => c,
                };
            }

            return new string(buffer, 0, length);
        }

        private static bool TryFromBase64Url(string code, out byte[] body)
        {
            body = Array.Empty<byte>();

            // Every character is checked against the Base64Url alphabet up front because
            // Convert.FromBase64String is more permissive than this format: it would accept
            // '+' and '/', and ignore embedded whitespace. Both would let two distinct
            // strings decode to one deck, so they are refused here as BadBase64.
            int remainder = code.Length % 4;
            if (remainder == 1)
            {
                // No count of 6-bit groups yields a single leftover character.
                return false;
            }

            int paddingLength = remainder == 0 ? 0 : 4 - remainder;
            var buffer = new char[code.Length + paddingLength];
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (Base64UrlAlphabet.IndexOf(c) < 0)
                {
                    return false;
                }

                buffer[i] = c switch
                {
                    '-' => '+',
                    '_' => '/',
                    _ => c,
                };
            }

            for (int i = 0; i < paddingLength; i++)
            {
                buffer[code.Length + i] = '=';
            }

            try
            {
                body = Convert.FromBase64String(new string(buffer));
            }
            catch (FormatException)
            {
                return false;
            }

            return true;
        }

        /// <summary>An entry mid-encode: a pool ordinal with its copy count.</summary>
        private readonly struct OrdinalEntry
        {
            internal OrdinalEntry(int ordinal, int copies)
            {
                Ordinal = ordinal;
                Copies = copies;
            }

            internal int Ordinal { get; }
            internal int Copies { get; }
        }

        /// <summary>
        /// A forward cursor over the decoded body. Every read reports failure rather than
        /// throwing, so a truncated payload becomes a
        /// <see cref="DeckCodeFailureKind.BadBase64"/> result on the normal path.
        /// </summary>
        private struct BodyReader
        {
            private readonly byte[] _body;
            private int _position;

            internal BodyReader(byte[] body)
            {
                _body = body;
                _position = 0;
            }

            /// <summary>Whether every byte has been consumed.</summary>
            internal bool IsAtEnd => _position == _body.Length;

            internal bool TryReadByte(out byte value)
            {
                if (_position >= _body.Length)
                {
                    value = 0;
                    return false;
                }

                value = _body[_position++];
                return true;
            }

            internal bool TryReadFingerprint(out uint value)
            {
                value = 0;
                if (_body.Length - _position < DeckCodeFormat.FingerprintByteCount)
                {
                    return false;
                }

                for (int i = 0; i < DeckCodeFormat.FingerprintByteCount; i++)
                {
                    value |= (uint)_body[_position + i] << (8 * i);
                }

                _position += DeckCodeFormat.FingerprintByteCount;
                return true;
            }

            /// <summary>
            /// Reads one unsigned LEB128 varint. Refuses a run longer than 5 bytes and a
            /// fifth byte carrying bits above 32, so that each value has exactly one
            /// encoding and a deck maps to exactly one code.
            /// </summary>
            internal bool TryReadVarint(out uint value)
            {
                value = 0;
                int shift = 0;

                for (int i = 0; i < DeckCodeFormat.MaxVarintByteCount; i++)
                {
                    if (_position >= _body.Length)
                    {
                        return false;
                    }

                    byte b = _body[_position++];
                    uint payload = (uint)(b & 0x7F);

                    // The final group of a 32-bit value holds 4 bits; anything above that
                    // would not survive the round trip.
                    if (shift == 28 && payload > 0x0F)
                    {
                        return false;
                    }

                    value |= payload << shift;

                    if ((b & 0x80) == 0)
                    {
                        // A multi-byte encoding of a value that fits in fewer bytes is
                        // overlong: only the shortest form is accepted.
                        return i == 0 || payload != 0;
                    }

                    shift += 7;
                }

                return false;
            }
        }
    }
}
