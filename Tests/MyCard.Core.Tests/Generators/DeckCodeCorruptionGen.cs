using System;
using System.Collections.Generic;
using System.Linq;
using CsCheck;
using MyCard.Core.Cards;
using MyCard.Core.Decks;

namespace MyCard.Core.Tests.Generators
{
    /// <summary>
    /// CsCheck generators for Property 8 (task 3.5*): a legal deck code, one targeted damage
    /// applied to it, and the failure category that damage must be reported as
    /// (Requirement 3.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The starting point is always <em>legal</em> by construction — a code that decodes
    /// cleanly against the pool it was minted from. That is what makes a rejection
    /// attributable: if the generator could emit an already-broken code, a failure would
    /// prove nothing about the damage under test. The property asserts the legality of
    /// <see cref="CorruptedDeckCode.LegalCode"/> on every iteration for the same reason.
    /// </para>
    /// <para>
    /// Each damage must isolate exactly one category, because
    /// <see cref="DeckCodeCodec.Decode"/> checks the categories in the order
    /// <see cref="DeckCodeFailureKind"/> declares them and the first one that fires wins.
    /// Three consequences shape the generators here:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="DeckCodeCorruptionKind.Overlong"/> pads with Base64Url-alphabet characters
    /// and <see cref="DeckCodeCorruptionKind.NonVisibleAscii"/> keeps the code within the
    /// 256-character ceiling, so neither accidentally trips
    /// <see cref="DeckCodeFailureKind.TooLong"/>, which is tested first.
    /// </description></item>
    /// <item><description>
    /// <see cref="DeckCodeCorruptionKind.OutOfRangeOrdinal"/> leaves the fingerprint intact,
    /// since a mismatched fingerprint would be reported before any ordinal is resolved.
    /// Conversely one <see cref="DeckCodeCorruptionKind.ForeignPool"/> flavour deliberately
    /// reads the code against a truncated pool, so its ordinals are out of range too — that
    /// is the direct test of the precedence, and it must still report
    /// <see cref="DeckCodeFailureKind.PoolMismatch"/>.
    /// </description></item>
    /// <item><description>
    /// The <see cref="DeckCodeCorruptionKind.ForeignPool"/> flavour that swaps the pool
    /// verifies that the substitute fingerprint really differs rather than assuming it.
    /// <see cref="PoolFingerprint"/> is a 32-bit FNV-1a digest, so a different pool is not
    /// <em>guaranteed</em> a different digest; when the two collide the flavour falls back to
    /// editing the fingerprint field, which differs by construction.
    /// </description></item>
    /// </list>
    /// <para>
    /// Bodies are damaged by patching a byte at a computed offset, as
    /// <c>Examples/DeckCodeCodecTests</c> does. That is only sound while every varint in the
    /// body stays one byte wide, so the pool is fixed at <see cref="PoolSize"/> cards: every
    /// ordinal delta, every copy count, the entry count and the hero class then fit in a
    /// single byte, including the damaged values (an ordinal just past the pool, or a class
    /// number below 0x80). A flavour needing a value ≥ 128 is not used.
    /// </para>
    /// </remarks>
    public static class DeckCodeCorruptionGen
    {
        /// <summary>The eight damages Requirement 3.12 names, in declaration order.</summary>
        public static readonly DeckCodeCorruptionKind[] AllCorruptions =
        {
            DeckCodeCorruptionKind.Overlong,
            DeckCodeCorruptionKind.NonVisibleAscii,
            DeckCodeCorruptionKind.MalformedBase64,
            DeckCodeCorruptionKind.TamperedVersion,
            DeckCodeCorruptionKind.UnrecognisableClass,
            DeckCodeCorruptionKind.ForeignPool,
            DeckCodeCorruptionKind.OutOfRangeOrdinal,
            DeckCodeCorruptionKind.BrokenDeckRules,
        };

        /// <summary>
        /// The card count of the shared pool. Kept under 128 so that every field of the body
        /// — including a damaged one — occupies exactly one varint byte, which is what makes
        /// byte-offset patching valid.
        /// </summary>
        public const int PoolSize = 40;

        /// <summary>How many of the pool's cards are Legendary, i.e. limited to one copy.</summary>
        public const int LegendaryCount = 4;

        /// <summary>Offset of the version byte in the decoded body.</summary>
        private const int VersionIndex = 0;

        /// <summary>Offset of the hero class varint, which is one byte for a defined class.</summary>
        private const int HeroClassIndex = 1;

        /// <summary>Offset of the little-endian fingerprint field.</summary>
        private const int FingerprintIndex = 2;

        /// <summary>Offset of the entry count varint.</summary>
        private const int EntryCountIndex = FingerprintIndex + DeckCodeFormat.FingerprintByteCount;

        /// <summary>Offset of the first entry's (ordinalDelta, copies) pair.</summary>
        private const int FirstEntryIndex = EntryCountIndex + 1;

        private static readonly HeroClass[] HeroClasses =
        {
            HeroClass.Neutral, HeroClass.Warrior, HeroClass.Mage, HeroClass.Hunter, HeroClass.Priest,
        };

        /// <summary>
        /// The shared pool: <c>c000</c>..<c>c039</c>, the last <see cref="LegendaryCount"/> of
        /// them Legendary. The IDs are a fixed 4 characters wide so that ordinal order is
        /// index order under <see cref="CardPool"/>'s ordinal sort, which is what lets the
        /// generators reason about ordinals as plain indices.
        /// </summary>
        public static readonly CardPool Pool = BuildPool(PoolSize);

        /// <summary>
        /// A pool of the first 20 cards only, for the
        /// <see cref="DeckCodeCorruptionKind.ForeignPool"/> flavour that reads a code against
        /// a pool where its ordinals are also out of range.
        /// </summary>
        private static readonly CardPool TruncatedPool = BuildPool(20);

        /// <summary>A pool one card larger, i.e. a different ordinal mapping.</summary>
        private static readonly CardPool ExtendedPool = BuildPool(PoolSize + 1);

        /// <summary>
        /// The category <paramref name="corruption"/> must be reported as. One-to-one and
        /// onto <see cref="DeckCodeFailureKind"/>, which
        /// <c>Property8_Corruption_Kinds_Map_One_To_One_Onto_Failure_Kinds</c> pins.
        /// </summary>
        public static DeckCodeFailureKind FailureKindOf(DeckCodeCorruptionKind corruption)
        {
            switch (corruption)
            {
                case DeckCodeCorruptionKind.Overlong:
                    return DeckCodeFailureKind.TooLong;
                case DeckCodeCorruptionKind.NonVisibleAscii:
                    return DeckCodeFailureKind.NonAsciiChar;
                case DeckCodeCorruptionKind.MalformedBase64:
                    return DeckCodeFailureKind.BadBase64;
                case DeckCodeCorruptionKind.TamperedVersion:
                    return DeckCodeFailureKind.BadVersion;
                case DeckCodeCorruptionKind.UnrecognisableClass:
                    return DeckCodeFailureKind.UnknownHeroClass;
                case DeckCodeCorruptionKind.ForeignPool:
                    return DeckCodeFailureKind.PoolMismatch;
                case DeckCodeCorruptionKind.OutOfRangeOrdinal:
                    return DeckCodeFailureKind.UnknownCardOrdinal;
                case DeckCodeCorruptionKind.BrokenDeckRules:
                    return DeckCodeFailureKind.ViolatesDeckRules;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(corruption), corruption, "Undefined corruption kind.");
            }
        }

        /// <summary>A legal deck code carrying one of the eight damages, drawn uniformly.</summary>
        public static Gen<CorruptedDeckCode> Corrupted()
        {
            return Gen.OneOfConst(AllCorruptions).SelectMany(Corrupted);
        }

        /// <summary>
        /// A legal deck code carrying <paramref name="corruption"/>, over the space of legal
        /// decks, editing decks and flavours of that damage.
        /// </summary>
        public static Gen<CorruptedDeckCode> Corrupted(DeckCodeCorruptionKind corruption)
        {
            return Gen.Select(
                LegalDeckGen,
                EditingDeckGen,
                Gen.Int[0, 255],
                (sourceDeck, editingDeck, knob) => Damage(sourceDeck, editingDeck, corruption, knob));
        }

        /// <summary>
        /// A legal 30-card deck over <see cref="Pool"/>: 15..30 entries, the surplus carried
        /// as second copies of non-Legendary cards so that Requirements 3.2 and 3.3 both
        /// hold.
        /// </summary>
        private static readonly Gen<Deck> LegalDeckGen =
            Gen.Int[15, DeckLimits.MaxEntries].SelectMany(
                entryCount => Gen.Select(
                    Gen.Int[0, Math.Min(LegendaryCount, (2 * entryCount) - DeckLimits.RequiredTotalCopies)],
                    Gen.Int[0, int.MaxValue].Array[PoolSize],
                    Gen.OneOfConst(HeroClasses),
                    (legendaries, keys, heroClass) =>
                        BuildLegalDeck(entryCount, legendaries, keys, heroClass)));

        /// <summary>
        /// The deck open in the builder: any 0..30 entries over the pool, possibly
        /// incomplete, which Requirement 3.9 allows. Its content is irrelevant to the import
        /// — Requirement 3.12 only asks for it to come out of a failed import unchanged — so
        /// it is generated freely rather than made legal.
        /// </summary>
        private static readonly Gen<Deck> EditingDeckGen = Gen.Select(
            Gen.Int[0, DeckLimits.MaxEntries],
            Gen.Int[0, int.MaxValue].Array[PoolSize],
            Gen.Int[1, DeckLimits.MaxCopiesPerEntry].Array[DeckLimits.MaxEntries],
            Gen.OneOfConst(HeroClasses),
            (entryCount, keys, copies, heroClass) =>
            {
                int[] chosen = LowestKeyIndices(keys, 0, PoolSize, entryCount);
                var entries = new List<DeckEntry>(entryCount);
                for (int i = 0; i < chosen.Length; i++)
                {
                    CardDefinition card = Pool.Cards[chosen[i]];
                    int copyCount = card.Rarity == Rarity.Legendary
                        ? DeckLimits.LegendaryMaxCopies
                        : copies[i];
                    entries.Add(new DeckEntry(card.CardId, copyCount));
                }

                return new Deck("编辑中", heroClass, entries);
            });

        /// <summary>
        /// Applies <paramref name="corruption"/> to the code for <paramref name="sourceDeck"/>.
        /// </summary>
        /// <param name="knob">
        /// Selects among the flavours of the damage; reduced modulo the flavour count, so a
        /// single uniform draw covers every flavour without the generator needing to know how
        /// many each damage has.
        /// </param>
        private static CorruptedDeckCode Damage(
            Deck sourceDeck, Deck editingDeck, DeckCodeCorruptionKind corruption, int knob)
        {
            CardIndexRegistry source = Pool.IndexRegistry;
            string legal = DeckCodeCodec.Instance.Encode(sourceDeck, source);

            switch (corruption)
            {
                case DeckCodeCorruptionKind.Overlong:
                {
                    // Padded with 'A', which is in the Base64Url alphabet, so the length is
                    // the only thing wrong with the code.
                    int extra = 1 + (knob % 8);
                    string code = legal.PadRight(DeckCodeFormat.MaxCodeLength + extra, 'A');
                    return Result(
                        corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                        "padded to " + code.Length + " characters");
                }

                case DeckCodeCorruptionKind.NonVisibleAscii:
                {
                    // Spliced in rather than appended, and the code stays far short of the
                    // 256-character ceiling, so TooLong cannot pre-empt this.
                    char[] injected = { ' ', '\t', '\n', '\u007F', '中', '\u0000' };
                    char c = injected[knob % injected.Length];
                    int at = (knob / injected.Length) % (legal.Length + 1);
                    string code = legal.Insert(at, c.ToString());
                    return Result(
                        corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                        "inserted U+" + ((int)c).ToString("X4") + " at " + at);
                }

                case DeckCodeCorruptionKind.MalformedBase64:
                {
                    int flavour = knob % 4;
                    byte[] body = BodyOf(legal);
                    switch (flavour)
                    {
                        case 0:
                        {
                            // Visible ASCII outside the Base64Url alphabet.
                            char c = (knob / 4) % 2 == 0 ? '!' : '#';
                            int at = (knob / 8) % legal.Length;
                            string code = legal.Substring(0, at) + c + legal.Substring(at + 1);
                            return Result(
                                corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                                "replaced index " + at + " with '" + c + "'");
                        }

                        case 1:
                        {
                            // The body now ends mid-entry.
                            string code = ReEncode(body.Take(body.Length - 1).ToArray());
                            return Result(
                                corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                                "dropped the last body byte");
                        }

                        case 2:
                        {
                            // A byte past the last entry, which the reader refuses as trailing.
                            string code = ReEncode(body.Append((byte)0x00).ToArray());
                            return Result(
                                corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                                "appended a trailing 0x00");
                        }

                        default:
                        {
                            // 0x82 0x00 is a non-shortest encoding of 2; only the shortest
                            // form of a varint is accepted, so one deck maps to one code.
                            var overlong = new List<byte>(body);
                            overlong[HeroClassIndex] = 0x82;
                            overlong.Insert(HeroClassIndex + 1, 0x00);
                            string code = ReEncode(overlong.ToArray());
                            return Result(
                                corruption, code, legal, source, source, sourceDeck, editingDeck, null,
                                "overlong varint 0x82 0x00 for the hero class");
                        }
                    }
                }

                case DeckCodeCorruptionKind.TamperedVersion:
                {
                    byte[] body = BodyOf(legal);
                    // Any of the 255 byte values other than the declared version. The field
                    // is a fixed byte rather than a varint, so the layout after it is
                    // untouched whatever the value.
                    int candidate = knob % 255;
                    byte version = (byte)(candidate >= DeckCodeFormat.Version ? candidate + 1 : candidate);
                    body[VersionIndex] = version;
                    return Result(
                        corruption, ReEncode(body), legal, source, source, sourceDeck, editingDeck, null,
                        "version byte set to 0x" + version.ToString("X2"));
                }

                case DeckCodeCorruptionKind.UnrecognisableClass:
                {
                    byte[] body = BodyOf(legal);
                    // Above the last defined HeroClass and below 0x80, so it stays a
                    // one-byte varint and the offsets after it still hold.
                    byte value = (byte)(HeroClasses.Length + (knob % (0x80 - HeroClasses.Length)));
                    body[HeroClassIndex] = value;
                    return Result(
                        corruption, ReEncode(body), legal, source, source, sourceDeck, editingDeck, null,
                        "hero class set to " + value);
                }

                case DeckCodeCorruptionKind.ForeignPool:
                {
                    int flavour = knob % 3;
                    if (flavour == 0)
                    {
                        // A pool one card larger: the ordinals would all still resolve, so
                        // the fingerprint is the only thing that catches this.
                        CardIndexRegistry other = ExtendedPool.IndexRegistry;
                        if (other.Fingerprint != source.Fingerprint)
                        {
                            return Result(
                                corruption, legal, legal, other, source, sourceDeck, editingDeck, null,
                                "read against a pool of " + other.Count + " cards");
                        }
                    }
                    else if (flavour == 1)
                    {
                        // A truncated pool, where the code's ordinals are out of range too.
                        // The fingerprint is compared first, so this must still be reported
                        // as a pool mismatch.
                        CardIndexRegistry other = TruncatedPool.IndexRegistry;
                        if (other.Fingerprint != source.Fingerprint)
                        {
                            return Result(
                                corruption, legal, legal, other, source, sourceDeck, editingDeck, null,
                                "read against a truncated pool of " + other.Count + " cards");
                        }
                    }

                    // The fallback, and flavour 2 outright: edit the fingerprint field, which
                    // differs by construction. FNV-1a is 32 bits wide, so the swapped pools
                    // above are not guaranteed a distinct digest and cannot be relied on
                    // alone.
                    byte[] body = BodyOf(legal);
                    int at = FingerprintIndex + (knob % DeckCodeFormat.FingerprintByteCount);
                    body[at] ^= (byte)(1 + (knob % 255));
                    return Result(
                        corruption, ReEncode(body), legal, source, source, sourceDeck, editingDeck, null,
                        "fingerprint byte " + (at - FingerprintIndex) + " flipped");
                }

                case DeckCodeCorruptionKind.OutOfRangeOrdinal:
                {
                    byte[] body = BodyOf(legal);
                    // The first entry's delta is its absolute ordinal. Pushed to the pool
                    // size or just past it, and the fingerprint left alone, so the ordinal
                    // itself is what fails. Still one byte wide, since the pool is small.
                    byte delta = (byte)(PoolSize + (knob % (0x80 - PoolSize)));
                    body[FirstEntryIndex] = delta;
                    return Result(
                        corruption, ReEncode(body), legal, source, source, sourceDeck, editingDeck, null,
                        "first ordinal pushed to " + delta + " over a pool of " + PoolSize);
                }

                case DeckCodeCorruptionKind.BrokenDeckRules:
                {
                    return BreakDeckRules(sourceDeck, editingDeck, legal, source, knob);
                }

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(corruption), corruption, "Undefined corruption kind.");
            }
        }

        /// <summary>
        /// Edits one entry of the body so that the deck it describes breaks Requirement 3.2
        /// or 3.3, and names which. Every flavour keeps the body well-formed and every
        /// ordinal inside the pool, so the failure is a rule violation rather than a
        /// structural one.
        /// </summary>
        private static CorruptedDeckCode BreakDeckRules(
            Deck sourceDeck, Deck editingDeck, string legal, CardIndexRegistry source, int knob)
        {
            byte[] body = BodyOf(legal);
            int entryCount = body[EntryCountIndex];

            // The entries are ordinal-sorted in the body, so the copy counts have to be read
            // back from it rather than from the deck's own order.
            var twoCopyEntries = new List<int>();
            var legendaryEntries = new List<int>();
            int ordinal = 0;
            for (int i = 0; i < entryCount; i++)
            {
                ordinal += body[FirstEntryIndex + (2 * i)];
                if (body[FirstEntryIndex + (2 * i) + 1] == 2)
                {
                    twoCopyEntries.Add(i);
                }
                else if (Pool.Cards[ordinal].Rarity == Rarity.Legendary)
                {
                    legendaryEntries.Add(i);
                }
            }

            var flavours = new List<int> { 0, 1 };
            if (twoCopyEntries.Count > 0)
            {
                flavours.Add(2);
            }

            if (entryCount > 1)
            {
                flavours.Add(3);
            }

            if (legendaryEntries.Count > 0)
            {
                flavours.Add(4);
            }

            int flavour = flavours[knob % flavours.Count];
            int index = knob / flavours.Count;

            switch (flavour)
            {
                case 0:
                {
                    // 3 copies of one card: unrepresentable in a DeckEntry, so it can only
                    // arrive through a hand-edited code.
                    int entry = index % entryCount;
                    body[FirstEntryIndex + (2 * entry) + 1] = (byte)(3 + (index % 5));
                    return Result(
                        DeckCodeCorruptionKind.BrokenDeckRules, ReEncode(body), legal, source, source,
                        sourceDeck, editingDeck, DeckViolationKind.DuplicateOrCopies,
                        "entry " + entry + " raised to " + body[FirstEntryIndex + (2 * entry) + 1]
                            + " copies");
                }

                case 1:
                {
                    // Zero copies is outside the 1..2 range Requirement 3.2 allows.
                    int entry = index % entryCount;
                    body[FirstEntryIndex + (2 * entry) + 1] = 0;
                    return Result(
                        DeckCodeCorruptionKind.BrokenDeckRules, ReEncode(body), legal, source, source,
                        sourceDeck, editingDeck, DeckViolationKind.DuplicateOrCopies,
                        "entry " + entry + " reduced to 0 copies");
                }

                case 2:
                {
                    // A 2-copy entry cut to 1: every entry stays legal on its own, but the
                    // deck now holds 29 cards.
                    int entry = twoCopyEntries[index % twoCopyEntries.Count];
                    body[FirstEntryIndex + (2 * entry) + 1] = 1;
                    return Result(
                        DeckCodeCorruptionKind.BrokenDeckRules, ReEncode(body), legal, source, source,
                        sourceDeck, editingDeck, DeckViolationKind.TotalCount,
                        "entry " + entry + " cut from 2 copies to 1, leaving 29 cards");
                }

                case 3:
                {
                    // A zero delta repeats the previous ordinal, i.e. two entries naming one
                    // card — the shape a duplicate takes on the wire.
                    int entry = 1 + (index % (entryCount - 1));
                    body[FirstEntryIndex + (2 * entry)] = 0;
                    return Result(
                        DeckCodeCorruptionKind.BrokenDeckRules, ReEncode(body), legal, source, source,
                        sourceDeck, editingDeck, DeckViolationKind.DuplicateOrCopies,
                        "entry " + entry + " given a zero delta, repeating the previous card");
                }

                default:
                {
                    // A Legendary held twice (Requirement 3.3). The entry carried 1 copy in
                    // the legal deck, so this is the only rule it now breaks.
                    int entry = legendaryEntries[index % legendaryEntries.Count];
                    body[FirstEntryIndex + (2 * entry) + 1] = 2;
                    return Result(
                        DeckCodeCorruptionKind.BrokenDeckRules, ReEncode(body), legal, source, source,
                        sourceDeck, editingDeck, DeckViolationKind.LegendaryLimit,
                        "Legendary entry " + entry + " raised to 2 copies");
                }
            }
        }

        private static CorruptedDeckCode Result(
            DeckCodeCorruptionKind corruption,
            string code,
            string legalCode,
            CardIndexRegistry registry,
            CardIndexRegistry sourceRegistry,
            Deck sourceDeck,
            Deck editingDeck,
            DeckViolationKind? expectedViolation,
            string description)
        {
            return new CorruptedDeckCode(
                corruption, code, legalCode, registry, sourceRegistry, sourceDeck, editingDeck,
                expectedViolation, description);
        }

        /// <summary>
        /// A legal deck of <paramref name="entryCount"/> entries whose copies sum to exactly
        /// 30, holding <paramref name="legendaries"/> Legendary cards at one copy each.
        /// </summary>
        /// <remarks>
        /// The surplus <c>30 - entryCount</c> is carried as second copies of non-Legendary
        /// entries, which is why the caller bounds <paramref name="legendaries"/> by
        /// <c>2 * entryCount - 30</c>: there must be that many non-Legendary entries to
        /// double.
        /// </remarks>
        private static Deck BuildLegalDeck(
            int entryCount, int legendaries, int[] keys, HeroClass heroClass)
        {
            int plain = entryCount - legendaries;
            int[] plainCards = LowestKeyIndices(keys, 0, PoolSize - LegendaryCount, plain);
            int[] legendaryCards = LowestKeyIndices(
                keys, PoolSize - LegendaryCount, PoolSize, legendaries);

            // The doubled entries are the first (30 - entryCount) non-Legendary ones, which
            // the key-ordered draw has already put in an arbitrary position in the pool.
            int doubled = DeckLimits.RequiredTotalCopies - entryCount;
            var entries = new List<DeckEntry>(entryCount);
            for (int i = 0; i < plainCards.Length; i++)
            {
                entries.Add(new DeckEntry(Pool.Cards[plainCards[i]].CardId, i < doubled ? 2 : 1));
            }

            for (int i = 0; i < legendaryCards.Length; i++)
            {
                entries.Add(
                    new DeckEntry(Pool.Cards[legendaryCards[i]].CardId, DeckLimits.LegendaryMaxCopies));
            }

            return new Deck("套牌", heroClass, entries);
        }

        /// <summary>
        /// The <paramref name="count"/> indices in <c>[from, to)</c> with the lowest
        /// <paramref name="keys"/>, i.e. a subset drawn without replacement.
        /// </summary>
        /// <remarks>
        /// Sorting one array of random keys is the cheapest way to get a uniform-ish subset
        /// out of CsCheck's combinators; the alternative — resampling until distinct — would
        /// make the generator partial.
        /// </remarks>
        private static int[] LowestKeyIndices(int[] keys, int from, int to, int count)
        {
            return Enumerable.Range(from, to - from)
                .OrderBy(i => keys[i])
                .Take(count)
                .ToArray();
        }

        /// <summary>
        /// <c>c000</c>..<c>c(count-1)</c>, the last <see cref="LegendaryCount"/> Legendary.
        /// </summary>
        /// <remarks>
        /// The IDs are a fixed 4 characters wide so that <see cref="CardPool"/>'s ordinal
        /// sort agrees with numeric order, which is what makes the ordinal of <c>c007</c>
        /// exactly 7.
        /// </remarks>
        private static CardPool BuildPool(int count)
        {
            var cards = new List<CardDefinition>(count);
            for (int i = 0; i < count; i++)
            {
                cards.Add(new CardDefinition(
                    "c" + i.ToString("000"),
                    "卡牌" + i,
                    string.Empty,
                    manaCost: i % 9,
                    CardType.Minion,
                    i >= PoolSize - LegendaryCount && i < PoolSize ? Rarity.Legendary : Rarity.Common,
                    HeroClass.Neutral,
                    string.Empty,
                    baseAttack: 1,
                    baseHealth: 1));
            }

            return new CardPool(cards);
        }

        /// <summary>The decoded body of <paramref name="code"/>.</summary>
        private static byte[] BodyOf(string code)
        {
            string padded = code.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - (padded.Length % 4)) % 4);
            return Convert.FromBase64String(padded);
        }

        /// <summary>Wraps an edited body back up as a code.</summary>
        private static string ReEncode(byte[] body)
        {
            return Convert.ToBase64String(body)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }
}
