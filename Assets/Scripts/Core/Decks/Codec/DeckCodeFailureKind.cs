#nullable enable

namespace MyCard.Core.Decks
{
    /// <summary>
    /// Why a deck code was refused (Requirement 3.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Requirement 3.12 asks the import surface to show the *category* of the failure, so
    /// the category is the contract — the message is not. Each member names one distinct
    /// way a code can be wrong, and <see cref="DeckCodeCodec.Decode"/> tests them in the
    /// order they are declared: an over-long code is <see cref="TooLong"/> even if it is
    /// also unparseable, and a code minted against another pool is
    /// <see cref="PoolMismatch"/> rather than the <see cref="UnknownCardOrdinal"/> its
    /// stale ordinals would otherwise produce. Without that fixed precedence a corruption
    /// could legitimately map onto two categories and the message would be a coin toss.
    /// </para>
    /// </remarks>
    public enum DeckCodeFailureKind
    {
        /// <summary>
        /// The code is longer than 256 characters.
        /// </summary>
        TooLong = 0,

        /// <summary>
        /// The code holds a character outside the visible ASCII range 0x21..0x7E.
        /// Whitespace and control characters land here too.
        /// </summary>
        NonAsciiChar = 1,

        /// <summary>
        /// The code is visible ASCII but is not well-formed Base64Url, or the bytes it
        /// decodes to are not a well-formed body: a truncated or over-long varint, a
        /// payload that ends mid-field, or trailing bytes past the last entry.
        /// </summary>
        /// <remarks>
        /// Structural damage to the payload is reported here rather than under its own
        /// category because the outer encoding and the byte layout are one indivisible
        /// envelope from the player's point of view: in both cases the text simply is not a
        /// deck code. The categories that follow all describe a *parseable* body whose
        /// contents are unacceptable.
        /// </remarks>
        BadBase64 = 2,

        /// <summary>
        /// The leading version byte is not <see cref="DeckCodeFormat.Version"/>.
        /// </summary>
        BadVersion = 3,

        /// <summary>
        /// The hero class field is not a defined <c>HeroClass</c> value
        /// </summary>
        UnknownHeroClass = 4,

        /// <summary>
        /// The embedded pool fingerprint disagrees with the registry's, so the ordinals in
        /// the code do not refer to the cards the importer would resolve them to.
        /// </summary>
        PoolMismatch = 5,

        /// <summary>
        /// An ordinal falls outside the pool, i.e. it names an unregistered
        /// <c>Card_Definition</c> (Requirement 3.12).
        /// </summary>
        UnknownCardOrdinal = 6,

        /// <summary>
        /// The body parsed and every ordinal resolved, but the resulting deck breaks
        /// Requirement 3.2 or 3.3 — copies not summing to 30, a repeated card, or a
        /// Legendary held twice. <see cref="DeckCodeResult.Violations"/> carries which.
        /// </summary>
        ViolatesDeckRules = 7,
    }
}
