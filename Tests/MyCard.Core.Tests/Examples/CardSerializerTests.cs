using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="JsonLinesCardSerializer"/> (task 2.3).
    /// </summary>
    /// <remarks>
    /// Requirement 1.8 is a statement about the text: canonical order, applicable fields
    /// only, one spelling per value, and acceptance by <c>Card_Parser</c>. These pin the
    /// bytes directly where the rule is about the bytes, and close the loop through the
    /// real parser where the rule is about acceptance.
    /// </remarks>
    public class CardSerializerTests
    {
        private const string SpellScript = "spell.damage.single.6";
        private const string HeroPowerScript = "hero.power.mage";

        private static JsonLinesCardSerializer NewSerializer()
        {
            return new JsonLinesCardSerializer();
        }

        private static JsonLinesCardParser NewParser()
        {
            return new JsonLinesCardParser(new FakeEffectScriptRegistry(SpellScript, HeroPowerScript));
        }

        private static CardDefinition Minion(
            string cardId, int baseAttack = 2, int baseHealth = 3, string name = "河狸",
            string text = "", int manaCost = 2)
        {
            return new CardDefinition(
                cardId, name, text, manaCost, CardType.Minion, Rarity.Basic, HeroClass.Neutral,
                string.Empty, baseAttack: baseAttack, baseHealth: baseHealth);
        }

        private static CardDefinition Spell(string cardId)
        {
            return new CardDefinition(
                cardId, "火球术", "造成 6 点伤害。", 4, CardType.Spell, Rarity.Basic, HeroClass.Mage,
                SpellScript);
        }

        private static CardDefinition Weapon(string cardId)
        {
            return new CardDefinition(
                cardId, "战斧", "", 3, CardType.Weapon, Rarity.Common, HeroClass.Warrior,
                string.Empty, baseAttack: 3, durability: 2);
        }

        private static CardDefinition HeroPower(string cardId)
        {
            return new CardDefinition(
                cardId, "火焰冲击", "造成 1 点伤害。", 2, CardType.HeroPower, Rarity.Basic,
                HeroClass.Mage, HeroPowerScript);
        }

        [Fact]
        public void Serialize_Rejects_A_Null_Pool()
        {
            Assert.Throws<ArgumentNullException>(() => NewSerializer().Serialize(null!));
        }

        [Fact]
        public void An_Empty_Pool_Serializes_To_An_Empty_Text()
        {
            Assert.Equal(string.Empty, NewSerializer().Serialize(CardPool.Empty));
        }

        [Fact]
        public void A_Minion_Is_Written_In_Canonical_Key_Order_With_Its_Own_Fields_Only()
        {
            var pool = new CardPool(new[] { Minion("neutral_river_croc") });

            Assert.Equal(
                @"{""cardId"":""neutral_river_croc"",""name"":""河狸"",""text"":"""",""manaCost"":2,"
                    + @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"","
                    + @"""effectScriptRef"":"""",""baseAttack"":2,""baseHealth"":3}",
                NewSerializer().Serialize(pool));
        }

        [Fact]
        public void A_Weapon_Carries_Attack_And_Durability_But_No_Health()
        {
            string line = NewSerializer().Serialize(new CardPool(new[] { Weapon("warrior_axe") }));

            Assert.Equal(
                @"{""cardId"":""warrior_axe"",""name"":""战斧"",""text"":"""",""manaCost"":3,"
                    + @"""type"":""Weapon"",""rarity"":""Common"",""class"":""Warrior"","
                    + @"""effectScriptRef"":"""",""baseAttack"":3,""durability"":2}",
                line);
        }

        [Theory]
        [InlineData(CardType.Spell)]
        [InlineData(CardType.HeroPower)]
        public void A_Spell_Or_Hero_Power_Carries_No_Numeric_Type_Fields(CardType type)
        {
            CardDefinition card = type == CardType.Spell ? Spell("mage_fireball") : HeroPower("mage_power");

            string line = NewSerializer().Serialize(new CardPool(new[] { card }));

            Assert.DoesNotContain(CardFieldNames.BaseAttack, line);
            Assert.DoesNotContain(CardFieldNames.BaseHealth, line);
            Assert.DoesNotContain(CardFieldNames.Durability, line);

            // The always-required fields are still all there, in canonical order.
            Assert.Equal(
                CardFieldNames.AlwaysRequired,
                KeysOf(line).ToArray());
        }

        [Fact]
        public void Keys_Follow_Canonical_Order_Regardless_Of_Card_Type()
        {
            var pool = new CardPool(new[]
            {
                Minion("a_minion"), Spell("b_spell"), Weapon("c_weapon"), HeroPower("d_power"),
            });

            string[] lines = NewSerializer().Serialize(pool).Split('\n');

            foreach (string line in lines)
            {
                List<string> keys = KeysOf(line);

                // Every key emitted appears in canonical order; only applicability decides
                // which ones are present.
                Assert.Equal(
                    CardFieldNames.CanonicalOrder.Where(keys.Contains).ToArray(),
                    keys.ToArray());
            }
        }

        [Fact]
        public void A_Zero_Attack_Minion_Still_Carries_Its_Attack_Field()
        {
            // 0 is a legal Minion attack (Requirement 1.2), so "applies and is 0" must not
            // collapse into "does not apply".
            string line = NewSerializer().Serialize(
                new CardPool(new[] { Minion("neutral_pacifist", baseAttack: 0, baseHealth: 1) }));

            Assert.Contains(@"""baseAttack"":0", line);
            Assert.Contains(@"""baseHealth"":1", line);
        }

        [Fact]
        public void Entries_Ascend_By_Card_Id_Regardless_Of_Input_Order()
        {
            var pool = new CardPool(new[]
            {
                Minion("z_last"), Weapon("m_middle"), Spell("a_first"),
            });

            string[] lines = NewSerializer().Serialize(pool).Split('\n');

            Assert.Equal(
                new[] { "a_first", "m_middle", "z_last" },
                lines.Select(CardIdOf));
        }

        [Fact]
        public void Lines_Are_Separated_By_Lf_With_No_Trailing_Newline()
        {
            string text = NewSerializer().Serialize(
                new CardPool(new[] { Minion("a"), Minion("b"), Minion("c") }));

            Assert.DoesNotContain("\r", text);
            Assert.Equal(2, text.Count(c => c == '\n'));
            Assert.False(text.EndsWith("\n", StringComparison.Ordinal));
        }

        [Fact]
        public void Numbers_Are_Written_As_Bare_Digits_Without_Sign_Or_Leading_Zero()
        {
            string line = NewSerializer().Serialize(new CardPool(new[]
            {
                Minion("neutral_big", baseAttack: 9, baseHealth: 10, manaCost: 0),
            }));

            Assert.Contains(@"""manaCost"":0", line);
            Assert.Contains(@"""baseAttack"":9", line);
            Assert.Contains(@"""baseHealth"":10", line);

            // No quoted numbers, no plus sign, no padded zeros.
            Assert.DoesNotContain(@"""manaCost"":""", line);
            Assert.DoesNotContain(":+", line);
            Assert.DoesNotContain(":0" + "0", line);
            Assert.DoesNotContain(":09", line);
        }

        [Fact]
        public void Only_The_Characters_That_Must_Be_Escaped_Are_Escaped()
        {
            CardDefinition card = Minion(
                "neutral_escapes",
                name: "引号\"与\\反斜杠",
                text: "换行\n制表\t回车\r退格\b换页\f 斜杠/ 中文与 emoji 🐊");

            string line = NewSerializer().Serialize(new CardPool(new[] { card }));

            Assert.Contains(@"""name"":""引号\""与\\反斜杠""", line);
            Assert.Contains(@"\n", line);
            Assert.Contains(@"\t", line);
            Assert.Contains(@"\r", line);
            Assert.Contains(@"\b", line);
            Assert.Contains(@"\f", line);

            // Minimal: a forward slash needs no escape, and printable non-ASCII stays
            // literal so the data file remains readable.
            Assert.Contains("斜杠/ 中文与 emoji 🐊", line);
            Assert.DoesNotContain(@"\/", line);
            Assert.DoesNotContain(@"\u4e2d", line);
        }

        [Fact]
        public void A_C0_Control_Without_A_Short_Escape_Uses_A_Lowercase_Unicode_Escape()
        {
            CardDefinition card = Minion("neutral_control", text: "\u0001\u001f");

            string line = NewSerializer().Serialize(new CardPool(new[] { card }));

            Assert.Contains(@"""text"":""\u0001\u001f""", line);
        }

        [Fact]
        public void The_Same_Pool_Always_Serializes_To_The_Same_Text()
        {
            var built = new CardPool(new[] { Minion("z"), Spell("a"), Weapon("m") });
            var shuffled = new CardPool(new[] { Weapon("m"), Minion("z"), Spell("a") });

            JsonLinesCardSerializer serializer = NewSerializer();

            Assert.Equal(serializer.Serialize(built), serializer.Serialize(shuffled));
            Assert.Equal(serializer.Serialize(built), NewSerializer().Serialize(built));
        }

        [Fact]
        public void Serialized_Text_Is_Parsed_Back_Without_Errors_And_Field_For_Field_Equal()
        {
            // Requirements 1.8 and 1.9: the text the serializer writes is text the parser
            // accepts, and the pool that comes back is the same pool.
            var pool = new CardPool(new[]
            {
                Minion("neutral_river_croc"),
                Minion("neutral_edge", baseAttack: 0, baseHealth: 99, manaCost: 30,
                    name: new string('名', CardLimits.NameMaxLength),
                    text: "带\"引号\"、\\反斜杠\\、换行\n与制表\t的说明 🐊"),
                Spell("mage_fireball"),
                Weapon("warrior_axe"),
                HeroPower("mage_power"),
            });

            string text = NewSerializer().Serialize(pool);
            ParseOutcome outcome = NewParser().Parse(text);

            Assert.True(outcome.Success);
            Assert.Empty(outcome.Errors);
            Assert.Equal(pool.Count, outcome.Pool!.Count);

            for (int i = 0; i < pool.Count; i++)
            {
                Assert.True(
                    pool.Cards[i].FieldsEqual(outcome.Pool.Cards[i]),
                    "Card '" + pool.Cards[i].CardId + "' did not survive the round trip.");
            }

            // Re-serializing the reparsed pool reproduces the same bytes.
            Assert.Equal(text, NewSerializer().Serialize(outcome.Pool));
        }

        [Fact]
        public void An_Empty_Text_From_An_Empty_Pool_Parses_Back_To_An_Empty_Pool()
        {
            ParseOutcome outcome = NewParser().Parse(NewSerializer().Serialize(CardPool.Empty));

            Assert.True(outcome.Success);
            Assert.Equal(0, outcome.Pool!.Count);
        }

        /// <summary>
        /// The JSON keys of one serialized line, in the order they appear.
        /// </summary>
        private static List<string> KeysOf(string line)
        {
            var keys = new List<string>();
            for (int i = 0; i < CardFieldNames.CanonicalOrder.Length; i++)
            {
                string key = CardFieldNames.CanonicalOrder[i];
                int at = line.IndexOf("\"" + key + "\":", StringComparison.Ordinal);
                if (at >= 0)
                {
                    keys.Add(key);
                }
            }

            // Order by position in the line rather than by the canonical array, so a
            // mis-ordered emission is observable.
            keys.Sort((left, right) => line.IndexOf("\"" + left + "\":", StringComparison.Ordinal)
                .CompareTo(line.IndexOf("\"" + right + "\":", StringComparison.Ordinal)));
            return keys;
        }

        private static string CardIdOf(string line)
        {
            const string prefix = @"{""cardId"":""";
            int start = prefix.Length;
            int end = line.IndexOf('"', start);
            return line.Substring(start, end - start);
        }
    }
}
