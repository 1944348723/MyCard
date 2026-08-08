#nullable enable

namespace MyCard.Core.Decks
{
    /// <summary>
    /// The wire constants of the deck code format, shared by the encoder, the decoder and
    /// the property-test corruption generators.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Layout, in order:
    /// </para>
    /// <list type="table">
    /// <item><term>Version</term><description>1 byte, currently <see cref="Version"/></description></item>
    /// <item><term>HeroClass</term><description>varint of the <c>HeroClass</c> value</description></item>
    /// <item><term>PoolFingerprint</term><description>4 bytes little-endian</description></item>
    /// <item><term>EntryCount</term><description>varint, ≤ 30</description></item>
    /// <item><term>Entries</term><description><c>(ordinalDelta varint, copies varint)</c> × N, ascending by ordinal</description></item>
    /// </list>
    /// <para>
    /// Wrapped in Base64Url without padding. Ordinals are stored as deltas because they are
    /// ascending and dense, which keeps all but the first entry inside a single varint byte
    /// for a realistically sized pool: 30 entries come to roughly 97 bytes, i.e. about 130
    /// characters once encoded, leaving good headroom under the 256-character ceiling of
    /// Requirement 3.10.
    /// </para>
    /// </remarks>
    public static class DeckCodeFormat
    {
        /// <summary>The current format version, carried as the first byte of the body.</summary>
        public const byte Version = 0x01;

        /// <summary>
        /// The longest a deck code may be. A code of exactly this length
        /// is accepted; one character more is <see cref="DeckCodeFailureKind.TooLong"/>.
        /// </summary>
        public const int MaxCodeLength = 256;

        /// <summary>The lowest code point counted as visible ASCII ('!').</summary>
        public const char MinVisibleAscii = '\u0021';

        /// <summary>The highest code point counted as visible ASCII ('~').</summary>
        public const char MaxVisibleAscii = '\u007E';

        /// <summary>The width of the little-endian pool fingerprint field, in bytes.</summary>
        public const int FingerprintByteCount = 4;

        /// <summary>
        /// The most bytes a varint may occupy. A <c>uint</c> needs at most 5 groups of 7
        /// bits; a longer run is an overlong encoding and is refused so that one deck
        /// maps to exactly one code.
        /// </summary>
        public const int MaxVarintByteCount = 5;

        /// <summary>Whether <paramref name="c"/> is in the visible ASCII range.</summary>
        public static bool IsVisibleAscii(char c)
        {
            return c >= MinVisibleAscii && c <= MaxVisibleAscii;
        }
    }
}
