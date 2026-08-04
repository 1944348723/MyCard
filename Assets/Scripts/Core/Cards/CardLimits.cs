namespace MyCard.Core.Cards
{
    /// <summary>
    /// 构造CardDefinition时的合法性校验
    /// </summary>
    /// <remarks>
    /// These bounds are declared once here so that <c>Card_Parser</c>, the
    /// <see cref="CardDefinition"/> constructor and the property-test generators all
    /// range-check against the same numbers. Requirement 1.7 asks the parser to report
    /// the offending field per card, which only stays truthful if the parser and the
    /// model cannot drift apart.
    /// </remarks>
    public static class CardLimits
    {
        public const int CardIdMinLength = 1;
        public const int CardIdMaxLength = 64;

        public const int NameMinLength = 1;
        public const int NameMaxLength = 40;

        /// <summary>rules text is 0..300 characters (may be empty).</summary>
        public const int TextMinLength = 0;
        public const int TextMaxLength = 300;

        public const int ManaCostMin = 0;
        public const int ManaCostMax = 30;

        public const int EffectScriptRefMinLength = 0;
        public const int EffectScriptRefMaxLength = 64;

        public const int BaseAttackMin = 0;
        public const int BaseAttackMax = 99;

        public const int BaseHealthMin = 1;
        public const int BaseHealthMax = 99;

        public const int DurabilityMin = 1;
        public const int DurabilityMax = 99;

        // 传入的文本中包含的卡牌项最大值
        public const int MaxCardEntriesPerText = 2000;

        public static bool IsCardIdLengthValid(string cardId)
        {
            return cardId != null
                && cardId.Length >= CardIdMinLength
                && cardId.Length <= CardIdMaxLength;
        }

        public static bool IsNameLengthValid(string name)
        {
            return name != null
                && name.Length >= NameMinLength
                && name.Length <= NameMaxLength;
        }

        public static bool IsTextLengthValid(string text)
        {
            return text != null
                && text.Length >= TextMinLength
                && text.Length <= TextMaxLength;
        }

        public static bool IsEffectScriptRefLengthValid(string effectScriptRef)
        {
            return effectScriptRef != null
                && effectScriptRef.Length >= EffectScriptRefMinLength
                && effectScriptRef.Length <= EffectScriptRefMaxLength;
        }

        public static bool IsManaCostValid(int manaCost)
        {
            return manaCost >= ManaCostMin && manaCost <= ManaCostMax;
        }

        public static bool IsBaseAttackValid(int baseAttack)
        {
            return baseAttack >= BaseAttackMin && baseAttack <= BaseAttackMax;
        }

        public static bool IsBaseHealthValid(int baseHealth)
        {
            return baseHealth >= BaseHealthMin && baseHealth <= BaseHealthMax;
        }

        public static bool IsDurabilityValid(int durability)
        {
            return durability >= DurabilityMin && durability <= DurabilityMax;
        }

        public static bool IsDefinedCardType(CardType type)
        {
            return type >= CardType.Minion && type <= CardType.HeroPower;
        }

        public static bool IsDefinedRarity(Rarity rarity)
        {
            return rarity >= Rarity.Basic && rarity <= Rarity.Legendary;
        }

        public static bool IsDefinedHeroClass(HeroClass heroClass)
        {
            return heroClass >= HeroClass.Neutral && heroClass <= HeroClass.Priest;
        }

        public static bool RequiresBaseHealth(CardType type)
        {
            return type == CardType.Minion;
        }

        public static bool RequiresBaseAttack(CardType type)
        {
            return type == CardType.Minion || type == CardType.Weapon;
        }

        public static bool RequiresDurability(CardType type)
        {
            return type == CardType.Weapon;
        }

        public static bool RequiresNonEmptyEffectScriptRef(CardType type)
        {
            return type == CardType.Spell || type == CardType.HeroPower;
        }
    }
}
