using System;
using MyCard.Core.Cards;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for the card data model (task 2.1), covering the field set and the
    /// constraint ranges of Requirements 1.1, 1.2 and 1.3, plus the non-empty effect
    /// script reference a Spell / Hero_Power carries (Requirement 1.12).
    /// </summary>
    /// <remarks>
    /// These are example-based; the exhaustive round-trip and parse-rejection coverage
    /// lands with Property 1 and Property 2 (tasks 2.5 / 2.6).
    /// </remarks>
    public class CardDefinitionTests
    {
        private static CardDefinition Minion(
            string cardId = "n_croc", int manaCost = 2, int baseAttack = 2, int baseHealth = 3)
        {
            return new CardDefinition(
                cardId, "河狸", string.Empty, manaCost, CardType.Minion, Rarity.Basic,
                HeroClass.Neutral, string.Empty, baseAttack: baseAttack, baseHealth: baseHealth);
        }

        private static CardDefinition Spell(string cardId = "m_fireball", string scriptRef = "spell.damage.single.6")
        {
            return new CardDefinition(
                cardId, "火球术", "造成 6 点伤害。", 4, CardType.Spell, Rarity.Basic,
                HeroClass.Mage, scriptRef);
        }

        private static CardDefinition Weapon(string cardId = "w_axe", int baseAttack = 3, int durability = 2)
        {
            return new CardDefinition(
                cardId, "炽炎战斧", string.Empty, 5, CardType.Weapon, Rarity.Common,
                HeroClass.Warrior, string.Empty, baseAttack: baseAttack, durability: durability);
        }

        [Fact]
        public void Minion_Keeps_Every_Field_And_Omits_Durability()
        {
            CardDefinition card = Minion();

            Assert.Equal("n_croc", card.CardId);
            Assert.Equal("河狸", card.Name);
            Assert.Equal(string.Empty, card.Text);
            Assert.Equal(2, card.ManaCost);
            Assert.Equal(CardType.Minion, card.Type);
            Assert.Equal(Rarity.Basic, card.Rarity);
            Assert.Equal(HeroClass.Neutral, card.Class);
            Assert.Equal(string.Empty, card.EffectScriptRef);
            Assert.Equal(2, card.BaseAttack);
            Assert.Equal(3, card.BaseHealth);
            Assert.Null(card.Durability);
            Assert.Equal(TargetRule.None, card.TargetRule);
        }

        [Fact]
        public void Weapon_Carries_Attack_And_Durability_But_No_Health()
        {
            CardDefinition card = Weapon();

            Assert.Equal(3, card.BaseAttack);
            Assert.Equal(2, card.Durability);
            Assert.Null(card.BaseHealth);
        }

        [Fact]
        public void Spell_Carries_No_Stat_Fields()
        {
            CardDefinition card = Spell();

            Assert.Null(card.BaseAttack);
            Assert.Null(card.BaseHealth);
            Assert.Null(card.Durability);
            Assert.Equal("spell.damage.single.6", card.EffectScriptRef);
        }

        [Theory]
        [InlineData(CardType.Spell)]
        [InlineData(CardType.HeroPower)]
        public void Spell_And_HeroPower_Reject_Empty_EffectScriptRef(CardType type)
        {
            // Requirement 1.12: neither has board presence, so the script is the only
            // place its behaviour can live.
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "x_card", "名称", string.Empty, 1, type, Rarity.Basic, HeroClass.Mage, string.Empty));
        }

        [Theory]
        [InlineData(CardType.Minion)]
        [InlineData(CardType.Weapon)]
        public void Minion_And_Weapon_Allow_Empty_EffectScriptRef(CardType type)
        {
            CardDefinition card = type == CardType.Minion ? Minion() : Weapon();

            Assert.Equal(string.Empty, card.EffectScriptRef);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        public void ManaCost_Accepts_Both_Bounds(int manaCost)
        {
            Assert.Equal(manaCost, Minion(manaCost: manaCost).ManaCost);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(31)]
        public void ManaCost_Rejects_Outside_Range(int manaCost)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Minion(manaCost: manaCost));
        }

        [Fact]
        public void Minion_Accepts_Stat_Bounds()
        {
            CardDefinition low = Minion(baseAttack: CardLimits.BaseAttackMin, baseHealth: CardLimits.BaseHealthMin);
            CardDefinition high = Minion(baseAttack: CardLimits.BaseAttackMax, baseHealth: CardLimits.BaseHealthMax);

            Assert.Equal(0, low.BaseAttack);
            Assert.Equal(1, low.BaseHealth);
            Assert.Equal(99, high.BaseAttack);
            Assert.Equal(99, high.BaseHealth);
        }

        [Theory]
        [InlineData(-1, 3)]
        [InlineData(100, 3)]
        [InlineData(2, 0)]     // Requirement 1.2: base health floor is 1, not 0.
        [InlineData(2, 100)]
        public void Minion_Rejects_Stats_Outside_Range(int baseAttack, int baseHealth)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Minion(baseAttack: baseAttack, baseHealth: baseHealth));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(100)]
        public void Weapon_Rejects_Durability_Outside_Range(int durability)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Weapon(durability: durability));
        }

        [Fact]
        public void Minion_Requires_Its_Stat_Fields()
        {
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "n_croc", "河狸", string.Empty, 2, CardType.Minion, Rarity.Basic,
                HeroClass.Neutral, string.Empty));
        }

        [Fact]
        public void Spell_Rejects_Stat_Fields_That_Do_Not_Apply()
        {
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "m_fireball", "火球术", string.Empty, 4, CardType.Spell, Rarity.Basic,
                HeroClass.Mage, "spell.damage.single.6", baseAttack: 1));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(65)]
        public void CardId_Rejects_Length_Outside_Range(int length)
        {
            Assert.Throws<ArgumentException>(() => Minion(cardId: new string('a', length)));
        }

        [Fact]
        public void CardId_Accepts_Length_Bounds()
        {
            Assert.Equal(1, Minion(cardId: "a").CardId.Length);
            Assert.Equal(64, Minion(cardId: new string('a', CardLimits.CardIdMaxLength)).CardId.Length);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(41)]
        public void Name_Rejects_Length_Outside_Range(int length)
        {
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "n_croc", new string('n', length), string.Empty, 2, CardType.Minion, Rarity.Basic,
                HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3));
        }

        [Fact]
        public void Text_Accepts_Empty_And_Max_Length()
        {
            CardDefinition empty = Minion();
            CardDefinition full = new CardDefinition(
                "n_croc", "河狸", new string('文', CardLimits.TextMaxLength), 2, CardType.Minion,
                Rarity.Basic, HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3);

            Assert.Equal(string.Empty, empty.Text);
            Assert.Equal(300, full.Text.Length);
        }

        [Fact]
        public void Text_Rejects_Length_Above_Max()
        {
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "n_croc", "河狸", new string('文', CardLimits.TextMaxLength + 1), 2, CardType.Minion,
                Rarity.Basic, HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3));
        }

        [Fact]
        public void EffectScriptRef_Rejects_Length_Above_Max()
        {
            Assert.Throws<ArgumentException>(() => new CardDefinition(
                "m_fireball", "火球术", string.Empty, 4, CardType.Spell, Rarity.Basic, HeroClass.Mage,
                new string('s', CardLimits.EffectScriptRefMaxLength + 1)));
        }

        [Fact]
        public void Paired_Surrogates_And_Non_Ascii_Text_Are_Accepted()
        {
            // Requirement 1.1 constrains well-formedness, not the alphabet: CJK and astral
            // characters (a high–low pair) are ordinary card text.
            CardDefinition card = new CardDefinition(
                "n_croc", "河狸🐊", "召唤一只 🐊。", 2, CardType.Minion, Rarity.Basic,
                HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3);

            Assert.Equal("河狸🐊", card.Name);
            Assert.Equal("召唤一只 🐊。", card.Text);
        }

        [Fact]
        public void Unpaired_Surrogates_Are_Rejected_In_Every_String_Field()
        {
            // Requirement 1.1: an unpaired surrogate has no UTF-8 encoding, so a card
            // carrying one could not survive the file round trip Requirement 1.9 promises.
            // Rejecting it in the model makes such a card unrepresentable.
            //
            // The cases are built here rather than passed through [InlineData]: an
            // attribute argument is sanitised on its way through assembly metadata, so a
            // lone surrogate arrives at the test as U+FFFD and the case silently stops
            // testing what it names.
            string[] malformedValues =
            {
                "\ud800",           // high surrogate with nothing after it
                "\udc00",           // low surrogate on its own
                "a\ud800b",         // high surrogate followed by a non-surrogate
                "\udc00\ud800",     // a reversed pair is still two lone surrogates
                "🐊\ud83d",         // a valid pair followed by a lone high surrogate
            };

            foreach (string malformed in malformedValues)
            {
                Assert.Throws<ArgumentException>(() => new CardDefinition(
                    malformed, "河狸", string.Empty, 2, CardType.Minion, Rarity.Basic,
                    HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3));

                Assert.Throws<ArgumentException>(() => new CardDefinition(
                    "n_croc", malformed, string.Empty, 2, CardType.Minion, Rarity.Basic,
                    HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3));

                Assert.Throws<ArgumentException>(() => new CardDefinition(
                    "n_croc", "河狸", malformed, 2, CardType.Minion, Rarity.Basic,
                    HeroClass.Neutral, string.Empty, baseAttack: 2, baseHealth: 3));

                Assert.Throws<ArgumentException>(() => new CardDefinition(
                    "m_fireball", "火球术", string.Empty, 4, CardType.Spell, Rarity.Basic,
                    HeroClass.Mage, malformed));
            }
        }

        [Fact]
        public void IsWellFormedText_Accepts_Pairs_And_Rejects_Lone_Surrogates()
        {
            Assert.True(CardLimits.IsWellFormedText(string.Empty));
            Assert.True(CardLimits.IsWellFormedText("河狸"));
            Assert.True(CardLimits.IsWellFormedText("🐊🔥"));
            Assert.True(CardLimits.IsWellFormedText("a🐊b"));

            Assert.False(CardLimits.IsWellFormedText("\ud83d"));
            Assert.False(CardLimits.IsWellFormedText("🐊\ud83d"));
            Assert.False(CardLimits.IsWellFormedText(null!));
        }

        [Fact]
        public void Undefined_Enum_Values_Are_Rejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CardDefinition(
                "n_croc", "河狸", string.Empty, 2, (CardType)9, Rarity.Basic, HeroClass.Neutral,
                string.Empty, baseAttack: 2, baseHealth: 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CardDefinition(
                "n_croc", "河狸", string.Empty, 2, CardType.Minion, (Rarity)9, HeroClass.Neutral,
                string.Empty, baseAttack: 2, baseHealth: 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CardDefinition(
                "n_croc", "河狸", string.Empty, 2, CardType.Minion, Rarity.Basic, (HeroClass)9,
                string.Empty, baseAttack: 2, baseHealth: 3));
        }

        [Fact]
        public void FieldsEqual_Compares_Values_Not_References()
        {
            Assert.True(Minion().FieldsEqual(Minion()));
            Assert.False(Minion().FieldsEqual(Minion(baseHealth: 4)));
            Assert.False(Minion().FieldsEqual(Weapon()));
        }

        [Fact]
        public void WithTargetRule_Leaves_The_Original_Untouched()
        {
            CardDefinition original = Spell();
            TargetRule rule = TargetRule.Require(TargetSides.Any, TargetKinds.Any);

            CardDefinition resolved = original.WithTargetRule(rule);

            Assert.Equal(TargetRule.None, original.TargetRule);
            Assert.Equal(rule, resolved.TargetRule);
            Assert.Equal(original.CardId, resolved.CardId);
            Assert.Same(original, original.WithTargetRule(TargetRule.None));
        }

        [Fact]
        public void TargetRule_None_Admits_Nothing()
        {
            Assert.False(TargetRule.None.RequiresTarget);
            Assert.False(TargetRule.None.Admits(TargetSides.Friendly, TargetKinds.Hero));
        }

        [Fact]
        public void TargetRule_Admits_Only_The_Declared_Sides_And_Kinds()
        {
            TargetRule enemyMinions = TargetRule.Require(TargetSides.Enemy, TargetKinds.Minion);

            Assert.True(enemyMinions.RequiresTarget);
            Assert.True(enemyMinions.Admits(TargetSides.Enemy, TargetKinds.Minion));
            Assert.False(enemyMinions.Admits(TargetSides.Friendly, TargetKinds.Minion));
            Assert.False(enemyMinions.Admits(TargetSides.Enemy, TargetKinds.Hero));
        }

        [Fact]
        public void TargetRule_Requires_At_Least_One_Side_And_Kind()
        {
            Assert.Throws<ArgumentException>(() => TargetRule.Require(TargetSides.None, TargetKinds.Any));
            Assert.Throws<ArgumentException>(() => TargetRule.Require(TargetSides.Any, TargetKinds.None));
        }
    }
}
