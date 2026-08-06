namespace MyCard.Core.Cards
{
    /// <summary>
    /// The field names of the card data format, spelled exactly once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>Card_Parser</c> matches incoming keys against these, reports them verbatim in
    /// <see cref="ParseError.FieldName"/>, and <c>Card_Serializer</c> emits them in
    /// <see cref="CanonicalOrder"/>. Sharing the constants is what keeps the round trip
    /// exact (Requirement 1.9) and keeps an error message naming a field that actually
    /// exists in the file the designer is looking at.
    /// </para>
    /// <para>
    /// <see cref="CanonicalOrder"/> is also the order the parser reports field violations
    /// within one line, so a report is stable regardless of the key order in the input.
    /// </para>
    /// </remarks>
    public static class CardFieldNames
    {
        public const string CardId = "cardId";
        public const string Name = "name";
        public const string Text = "text";
        public const string ManaCost = "manaCost";
        public const string Type = "type";
        public const string Rarity = "rarity";
        public const string Class = "class";
        public const string EffectScriptRef = "effectScriptRef";
        public const string BaseAttack = "baseAttack";
        public const string BaseHealth = "baseHealth";
        public const string Durability = "durability";

        /// <summary>
        /// The pseudo-field a whole-entry violation is reported against, used when the
        /// text carries more entries than Requirement 1.4 admits. It is not a JSON key and
        /// is never emitted by the serializer.
        /// </summary>
        public const string CardEntry = "cardEntry";

        /// <summary>
        /// Every real field, in the fixed order the serializer writes and the parser
        /// reports in.
        /// </summary>
        public static readonly string[] CanonicalOrder =
        {
            CardId,
            Name,
            Text,
            ManaCost,
            Type,
            Rarity,
            Class,
            EffectScriptRef,
            BaseAttack,
            BaseHealth,
            Durability,
        };

        /// <summary>
        /// The fields every card carries regardless of its <see cref="CardType"/>
        /// (Requirement 1.1), in canonical order.
        /// </summary>
        public static readonly string[] AlwaysRequired =
        {
            CardId,
            Name,
            Text,
            ManaCost,
            Type,
            Rarity,
            Class,
            EffectScriptRef,
        };

        /// <summary>Whether <paramref name="fieldName"/> is a field of the format at all.</summary>
        public static bool IsKnown(string fieldName)
        {
            for (int i = 0; i < CanonicalOrder.Length; i++)
            {
                if (string.Equals(CanonicalOrder[i], fieldName, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}