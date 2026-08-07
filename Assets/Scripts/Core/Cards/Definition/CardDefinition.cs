using System;

namespace MyCard.Core.Cards
{
    public enum CardType
    {
        Minion = 0,
        Spell = 1,
        Weapon = 2,
        HeroPower = 3,
    }

    /// <summary>
    /// 卡牌所属英雄类型，Neutral为通用卡牌
    /// </summary>
    public enum HeroClass
    {
        Neutral = 0,
        Warrior = 1,
        Mage = 2,
        Hunter = 3,
        Priest = 4,
    }
    
    public enum Rarity
    {
        Basic = 0,
        Common = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4,
    }

    /// <summary>
    /// The static template of a card (Requirements 1.1, 1.2, 1.3): read-only at runtime,
    /// loaded from the card data file and shared by every <c>Card_Instance</c> minted
    /// from it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Optional numeric fields are nullable rather than zero-defaulted so that "does not
    /// apply" stays distinguishable from "applies and happens to be 0". A Minion with 0
    /// attack is legal (Requirement 1.2 allows 0..99) while a Spell has no attack field
    /// at all, and <c>Card_Serializer</c> must emit the field only where it applies in
    /// order to keep the round trip exact (Requirements 1.8, 1.9).
    /// </para>
    /// <para>
    /// The constructor enforces the same bounds the parser reports on, which makes an
    /// out-of-range definition unrepresentable. The parser therefore validates first and
    /// constructs second: it needs to collect <em>all</em> violations across the whole
    /// text before deciding (Requirements 1.5, 1.7), so it must not lean on constructor
    /// exceptions to discover them one at a time.
    /// </para>
    /// </remarks>
    public sealed class CardDefinition
    {
        public CardDefinition(
            string cardId,
            string name,
            string text,
            int manaCost,
            CardType type,
            Rarity rarity,
            HeroClass heroClass,
            string effectScriptRef,
            int? baseAttack = null,
            int? baseHealth = null,
            int? durability = null,
            TargetRule targetRule = default)
        {
            if (!CardLimits.IsDefinedCardType(type))
            {
                throw new ArgumentOutOfRangeException(nameof(type), type, "Undefined card type.");
            }

            if (!CardLimits.IsDefinedRarity(rarity))
            {
                throw new ArgumentOutOfRangeException(nameof(rarity), rarity, "Undefined rarity.");
            }

            if (!CardLimits.IsDefinedHeroClass(heroClass))
            {
                throw new ArgumentOutOfRangeException(nameof(heroClass), heroClass, "Undefined hero class.");
            }

            if (!CardLimits.IsCardIdLengthValid(cardId))
            {
                throw new ArgumentException(
                    "Card ID must be " + CardLimits.CardIdMinLength + ".." + CardLimits.CardIdMaxLength
                        + " characters.", nameof(cardId));
            }

            if (!CardLimits.IsNameLengthValid(name))
            {
                throw new ArgumentException(
                    "Name must be " + CardLimits.NameMinLength + ".." + CardLimits.NameMaxLength
                        + " characters.", nameof(name));
            }

            if (!CardLimits.IsTextLengthValid(text))
            {
                throw new ArgumentException(
                    "Text must be " + CardLimits.TextMinLength + ".." + CardLimits.TextMaxLength
                        + " characters.", nameof(text));
            }

            if (!CardLimits.IsEffectScriptRefLengthValid(effectScriptRef))
            {
                throw new ArgumentException(
                    "Effect script reference must be " + CardLimits.EffectScriptRefMinLength + ".."
                        + CardLimits.EffectScriptRefMaxLength + " characters.", nameof(effectScriptRef));
            }

            if (!CardLimits.IsManaCostValid(manaCost))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(manaCost), manaCost,
                    "Mana cost must be " + CardLimits.ManaCostMin + ".." + CardLimits.ManaCostMax + ".");
            }

            // Every string field must be well-formed UTF-16 (Requirement 1.1). Checked
            // after the length bounds so that the more specific violation is the one
            // reported, and applied to all four fields because an unpaired surrogate is
            // lost on a file round trip wherever it sits (Requirement 1.9).
            ValidateWellFormed(nameof(cardId), cardId);
            ValidateWellFormed(nameof(name), name);
            ValidateWellFormed(nameof(text), text);
            ValidateWellFormed(nameof(effectScriptRef), effectScriptRef);

            if (CardLimits.RequiresNonEmptyEffectScriptRef(type) && effectScriptRef.Length == 0)
            {
                throw new ArgumentException(
                    "A " + type + " requires a non-empty effect script reference.", nameof(effectScriptRef));
            }

            ValidateOptional(
                nameof(baseAttack), baseAttack, CardLimits.RequiresBaseAttack(type), type,
                CardLimits.BaseAttackMin, CardLimits.BaseAttackMax);
            ValidateOptional(
                nameof(baseHealth), baseHealth, CardLimits.RequiresBaseHealth(type), type,
                CardLimits.BaseHealthMin, CardLimits.BaseHealthMax);
            ValidateOptional(
                nameof(durability), durability, CardLimits.RequiresDurability(type), type,
                CardLimits.DurabilityMin, CardLimits.DurabilityMax);

            CardId = cardId;
            Name = name;
            Text = text;
            ManaCost = manaCost;
            Type = type;
            Rarity = rarity;
            Class = heroClass;
            EffectScriptRef = effectScriptRef;
            BaseAttack = baseAttack;
            BaseHealth = baseHealth;
            Durability = durability;
            TargetRule = targetRule;
        }

        /// <summary>unique within the pool.</summary>
        public string CardId { get; }
        public string Name { get; }
        public string Text { get; }
        public int ManaCost { get; }

        public CardType Type { get; }
        public Rarity Rarity { get; }
        public HeroClass Class { get; }

        /// <summary>
        /// non-empty for Spell and HeroPower
        /// The parser also checks it resolves against
        /// <c>IEffectScriptRegistry</c> (Requirement 1.7).
        /// </summary>
        public string EffectScriptRef { get; }

        /// <summary>0..99 for Minion and Weapon; null otherwise.</summary>
        public int? BaseAttack { get; }

        /// <summary>1..99 for Minion; null otherwise.</summary>
        public int? BaseHealth { get; }

        /// <summary>1..99 for Weapon; null otherwise.</summary>
        public int? Durability { get; }

        /// <summary>
        /// The legal target set rule declared by the effect script. Left as
        /// <see cref="TargetRule.None"/> until the effect script registry resolves the
        /// reference, because the card data file describes the reference, not the rule.
        /// </summary>
        public TargetRule TargetRule { get; }

        /// <summary>
        /// Returns a copy carrying <paramref name="targetRule"/>. Used when the effect
        /// script registry resolves <see cref="EffectScriptRef"/> after parsing; the
        /// definition itself stays immutable.
        /// </summary>
        public CardDefinition WithTargetRule(TargetRule targetRule)
        {
            if (targetRule == TargetRule)
            {
                return this;
            }

            return new CardDefinition(
                CardId, Name, Text, ManaCost, Type, Rarity, Class, EffectScriptRef,
                BaseAttack, BaseHealth, Durability, targetRule);
        }

        /// <summary>
        /// 引用相同视为true，否则逐字段比较
        /// </summary>
        public bool FieldsEqual(CardDefinition other)
        {
            if (other == null)
            {
                return false;
            }

            if (ReferenceEquals(this, other))
            {
                return true;
            }

            return string.Equals(CardId, other.CardId, StringComparison.Ordinal)
                && string.Equals(Name, other.Name, StringComparison.Ordinal)
                && string.Equals(Text, other.Text, StringComparison.Ordinal)
                && ManaCost == other.ManaCost
                && Type == other.Type
                && Rarity == other.Rarity
                && Class == other.Class
                && string.Equals(EffectScriptRef, other.EffectScriptRef, StringComparison.Ordinal)
                && BaseAttack == other.BaseAttack
                && BaseHealth == other.BaseHealth
                && Durability == other.Durability
                && TargetRule == other.TargetRule;
        }

        public override string ToString()
        {
            return CardId + " (" + Type + ", " + ManaCost + " mana)";
        }

        private static void ValidateWellFormed(string parameterName, string value)
        {
            if (!CardLimits.IsWellFormedText(value))
            {
                throw new ArgumentException(
                    parameterName + " must be well-formed UTF-16 text: an unpaired surrogate has no "
                        + "UTF-8 encoding and cannot survive a card data file round trip.",
                    parameterName);
            }
        }

        private static void ValidateOptional(
            string parameterName, int? value, bool applies, CardType type, int min, int max)
        {
            if (!applies)
            {
                if (value.HasValue)
                {
                    throw new ArgumentException(
                        "A " + type + " must not carry " + parameterName + ".", parameterName);
                }

                return;
            }

            if (!value.HasValue)
            {
                throw new ArgumentException("A " + type + " requires " + parameterName + ".", parameterName);
            }

            if (value.Value < min || value.Value > max)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName, value.Value, parameterName + " must be " + min + ".." + max + ".");
            }
        }
    }
}
