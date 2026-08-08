#nullable enable
using MyCard.Core.Cards;

namespace MyCard.Core.Decks
{
    /// <summary>
    /// Converts between a <see cref="Deck"/> and the shareable deck code string
    /// (Requirements 3.10, 3.11, 3.12).
    /// </summary>
    /// <remarks>
    /// Codes are written against a <see cref="CardIndexRegistry"/>: they carry pool ordinals
    /// rather than card IDs to stay inside the 256-character ceiling, so the same registry —
    /// or at least one with the same fingerprint — is needed to read one back.
    /// </remarks>
    public interface IDeckCodeCodec
    {
        /// <summary>
        /// Encodes <paramref name="deck"/> as a deck code of at most 256 visible ASCII
        /// characters
        /// </summary>
        /// <remarks>
        /// The deck name is not carried: Requirement 3.10 asks a code to convey the class
        /// and the entries, and a name is the importing player's to choose.
        /// </remarks>
        /// <param name="deck">The deck to encode. Need not be legal — an incomplete deck
        /// encodes fine, though decoding one is refused by Requirement 3.12.</param>
        /// <param name="registry">The ordinal mapping to encode against.</param>
        /// <exception cref="System.ArgumentNullException">An argument is null.</exception>
        /// <exception cref="System.ArgumentException">
        /// An entry names a card absent from <paramref name="registry"/>, so it has no
        /// ordinal to encode.
        /// </exception>
        string Encode(Deck deck, CardIndexRegistry registry);

        /// <summary>
        /// Decodes <paramref name="code"/>, or reports the category that explains the
        /// refusal (Requirement 3.12).
        /// </summary>
        /// <remarks>
        /// Never throws for a malformed code: an import failure is normal control flow, and
        /// the caller needs the category to show the player. Only a null argument throws.
        /// </remarks>
        /// <param name="code">The deck code to read.</param>
        /// <param name="registry">The ordinal mapping the code must have been written against.</param>
        /// <exception cref="System.ArgumentNullException">An argument is null.</exception>
        DeckCodeResult Decode(string code, CardIndexRegistry registry);
    }
}
