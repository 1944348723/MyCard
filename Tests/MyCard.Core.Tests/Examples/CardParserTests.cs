using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="JsonLinesCardParser"/> (task 2.2).
    /// </summary>
    /// <remarks>
    /// These pin the observable contract a designer relies on: a rejected file names every
    /// problem it has, at the line the editor shows, and never leaves a partially loaded
    /// pool behind (Requirements 1.4, 1.5, 1.6, 1.7, 1.12).
    /// </remarks>
    public class CardParserTests
    {
        private const string RegisteredSpellScript = "spell.damage.single.6";
        private const string RegisteredHeroPowerScript = "hero.power.mage";

        private const string ValidMinion =
            @"{""cardId"":""neutral_river_croc"",""name"":""河狸"",""text"":"""",""manaCost"":2," +
            @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
            @"""baseAttack"":2,""baseHealth"":3}";

        private const string ValidSpell =
            @"{""cardId"":""mage_fireball"",""name"":""火球术"",""text"":""造成 6 点伤害。"",""manaCost"":4," +
            @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
            @"""effectScriptRef"":""spell.damage.single.6""}";

        private const string ValidWeapon =
            @"{""cardId"":""warrior_axe"",""name"":""战斧"",""text"":"""",""manaCost"":3," +
            @"""type"":""Weapon"",""rarity"":""Common"",""class"":""Warrior"",""effectScriptRef"":""""," +
            @"""baseAttack"":3,""durability"":2}";

        private static JsonLinesCardParser NewParser()
        {
            return new JsonLinesCardParser(
                new FakeEffectScriptRegistry(RegisteredSpellScript, RegisteredHeroPowerScript));
        }

        private static string Text(params string[] lines)
        {
            return string.Join("\n", lines);
        }

        private static ParseError Single(ParseOutcome outcome)
        {
            Assert.False(outcome.Success);
            Assert.Null(outcome.Pool);
            return Assert.Single(outcome.Errors);
        }

        [Fact]
        public void Parses_A_Valid_Multi_Line_Text_Into_A_Pool()
        {
            ParseOutcome outcome = NewParser().Parse(Text(ValidMinion, ValidSpell, ValidWeapon));

            Assert.True(outcome.Success);
            Assert.Empty(outcome.Errors);
            Assert.NotNull(outcome.Pool);
            Assert.Equal(3, outcome.Pool!.Count);

            // Sorted by card ID, so the pool order is not the file order.
            Assert.Equal(
                new[] { "mage_fireball", "neutral_river_croc", "warrior_axe" },
                outcome.Pool.Cards.Select(c => c.CardId));

            CardDefinition croc = outcome.Pool.GetById("neutral_river_croc");
            Assert.Equal("河狸", croc.Name);
            Assert.Equal(string.Empty, croc.Text);
            Assert.Equal(2, croc.ManaCost);
            Assert.Equal(CardType.Minion, croc.Type);
            Assert.Equal(Rarity.Basic, croc.Rarity);
            Assert.Equal(HeroClass.Neutral, croc.Class);
            Assert.Equal(string.Empty, croc.EffectScriptRef);
            Assert.Equal(2, croc.BaseAttack);
            Assert.Equal(3, croc.BaseHealth);
            Assert.Null(croc.Durability);

            CardDefinition fireball = outcome.Pool.GetById("mage_fireball");
            Assert.Equal("造成 6 点伤害。", fireball.Text);
            Assert.Equal(CardType.Spell, fireball.Type);
            Assert.Equal(RegisteredSpellScript, fireball.EffectScriptRef);
            Assert.Null(fireball.BaseAttack);
            Assert.Null(fireball.BaseHealth);

            CardDefinition axe = outcome.Pool.GetById("warrior_axe");
            Assert.Equal(CardType.Weapon, axe.Type);
            Assert.Equal(3, axe.BaseAttack);
            Assert.Equal(2, axe.Durability);
            Assert.Null(axe.BaseHealth);
        }

        [Fact]
        public void Blank_And_Comment_Lines_Are_Skipped_But_Still_Consume_Line_Numbers()
        {
            const string badManaCost =
                @"{""cardId"":""x_over_cost"",""name"":""超费"",""text"":"""",""manaCost"":31," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";

            string text = Text(
                "# 卡池文件头注释",     // line 1
                string.Empty,           // line 2
                ValidMinion,            // line 3
                "   ",                  // line 4 (whitespace only)
                "   # 缩进的注释",       // line 5
                badManaCost,            // line 6
                "# 尾部注释");           // line 7

            ParseError error = Single(NewParser().Parse(text));

            Assert.Equal(6, error.LineNumber);
            Assert.Equal("x_over_cost", error.CardId);
            Assert.Equal(CardFieldNames.ManaCost, error.FieldName);
            Assert.Equal(ParseErrorKind.OutOfRange, error.Kind);
        }

        [Fact]
        public void A_Comment_Only_Text_Yields_An_Empty_Pool()
        {
            ParseOutcome outcome = NewParser().Parse(Text("# 只有注释", string.Empty));

            Assert.True(outcome.Success);
            Assert.Equal(0, outcome.Pool!.Count);
        }

        [Fact]
        public void An_Unknown_Field_Is_Rejected()
        {
            const string withTypo =
                @"{""cardId"":""neutral_typo"",""name"":""错字"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1,""baseHelth"":5}";

            ParseError error = Single(NewParser().Parse(Text(withTypo)));

            Assert.Equal(1, error.LineNumber);
            Assert.Equal("neutral_typo", error.CardId);
            Assert.Equal("baseHelth", error.FieldName);
            Assert.Equal(ParseErrorKind.UnknownField, error.Kind);
        }

        [Fact]
        public void A_Field_That_Does_Not_Apply_To_The_Card_Type_Is_Rejected()
        {
            // A Spell carries no attack. Accepting it silently would let a mistyped card
            // type ship with attributes that never take effect.
            const string spellWithAttack =
                @"{""cardId"":""mage_odd"",""name"":""怪法术"",""text"":"""",""manaCost"":1," +
                @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""spell.damage.single.6"",""baseAttack"":1}";

            ParseError error = Single(NewParser().Parse(Text(spellWithAttack)));

            Assert.Equal(CardFieldNames.BaseAttack, error.FieldName);
            Assert.Equal(ParseErrorKind.UnknownField, error.Kind);
        }

        [Fact]
        public void A_Missing_Required_Field_Is_Rejected()
        {
            const string noName =
                @"{""cardId"":""neutral_nameless"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";

            ParseError error = Single(NewParser().Parse(Text(noName)));

            Assert.Equal("neutral_nameless", error.CardId);
            Assert.Equal(CardFieldNames.Name, error.FieldName);
            Assert.Equal(ParseErrorKind.MissingField, error.Kind);
        }

        [Fact]
        public void A_Minion_Missing_Its_Type_Specific_Field_Is_Rejected()
        {
            const string noHealth =
                @"{""cardId"":""neutral_no_health"",""name"":""无血"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1}";

            ParseError error = Single(NewParser().Parse(Text(noHealth)));

            Assert.Equal(CardFieldNames.BaseHealth, error.FieldName);
            Assert.Equal(ParseErrorKind.MissingField, error.Kind);
        }

        [Theory]
        [InlineData("\"manaCost\":31", CardFieldNames.ManaCost)]
        [InlineData("\"baseHealth\":0", CardFieldNames.BaseHealth)]
        [InlineData("\"baseAttack\":100", CardFieldNames.BaseAttack)]
        public void A_Value_Outside_Its_Range_Is_Rejected(string overridden, string expectedField)
        {
            string line =
                @"{""cardId"":""neutral_range"",""name"":""越界"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";

            // Replace the field under test with the offending value.
            string field = overridden.Substring(0, overridden.IndexOf(':') + 1);
            int start = line.IndexOf(field);
            int end = line.IndexOfAny(new[] { ',', '}' }, start);
            line = line.Substring(0, start) + overridden + line.Substring(end);

            ParseError error = Single(NewParser().Parse(Text(line)));

            Assert.Equal(expectedField, error.FieldName);
            Assert.Equal(ParseErrorKind.OutOfRange, error.Kind);
        }

        [Fact]
        public void An_Over_Long_Name_Is_Rejected_As_Out_Of_Range()
        {
            string tooLong = new string('名', CardLimits.NameMaxLength + 1);
            string line =
                @"{""cardId"":""neutral_long_name"",""name"":""" + tooLong + @""",""text"":""""," +
                @"""manaCost"":1,""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral""," +
                @"""effectScriptRef"":"""",""baseAttack"":1,""baseHealth"":1}";

            ParseError error = Single(NewParser().Parse(Text(line)));

            Assert.Equal(CardFieldNames.Name, error.FieldName);
            Assert.Equal(ParseErrorKind.OutOfRange, error.Kind);
        }

        [Theory]
        [InlineData(@"""type"":""Minions""", CardFieldNames.Type)]
        [InlineData(@"""rarity"":""Mythic""", CardFieldNames.Rarity)]
        [InlineData(@"""class"":""Druid""", CardFieldNames.Class)]
        [InlineData(@"""type"":""minion""", CardFieldNames.Type)]
        public void A_Value_Outside_Its_Enumeration_Is_Rejected(string overridden, string expectedField)
        {
            string keyWithColon = overridden.Substring(0, overridden.IndexOf(':') + 1);
            string line =
                @"{""cardId"":""neutral_enum"",""name"":""枚举"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";

            int start = line.IndexOf(keyWithColon);
            int end = line.IndexOfAny(new[] { ',', '}' }, start);
            line = line.Substring(0, start) + overridden + line.Substring(end);

            IReadOnlyList<ParseError> errors = NewParser().Parse(Text(line)).Errors;
            ParseError error = Assert.Single(errors, e => e.FieldName == expectedField);

            Assert.Equal(ParseErrorKind.BadEnum, error.Kind);
        }

        [Fact]
        public void A_Duplicate_Card_Id_Lists_Every_Occurrence_Line()
        {
            string text = Text(
                ValidMinion,    // line 1, neutral_river_croc
                ValidSpell,     // line 2
                "# 注释",        // line 3
                ValidMinion,    // line 4, duplicate
                ValidWeapon,    // line 5
                ValidMinion);   // line 6, duplicate

            ParseError error = Single(NewParser().Parse(text));

            Assert.Equal(ParseErrorKind.DuplicateId, error.Kind);
            Assert.Equal("neutral_river_croc", error.CardId);
            Assert.Equal(CardFieldNames.CardId, error.FieldName);
            Assert.Equal(new[] { 1, 4, 6 }, error.DuplicateLines);

            // Anchored at the first occurrence so the report reads top-down.
            Assert.Equal(1, error.LineNumber);
        }

        [Theory]
        [InlineData("Spell")]
        [InlineData("HeroPower")]
        public void An_Empty_Effect_Script_Ref_Is_Rejected_For_Spell_And_Hero_Power(string type)
        {
            string line =
                @"{""cardId"":""needs_script"",""name"":""需脚本"",""text"":"""",""manaCost"":1," +
                @"""type"":""" + type + @""",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""""}";

            ParseError error = Single(NewParser().Parse(Text(line)));

            Assert.Equal(CardFieldNames.EffectScriptRef, error.FieldName);
            Assert.Equal(ParseErrorKind.OutOfRange, error.Kind);
        }

        [Fact]
        public void An_Empty_Effect_Script_Ref_Is_Accepted_For_A_Minion()
        {
            // A Minion may run no script at all; only Spell and Hero_Power must carry one.
            ParseOutcome outcome = NewParser().Parse(Text(ValidMinion));

            Assert.True(outcome.Success);
            Assert.Equal(string.Empty, outcome.Pool!.GetById("neutral_river_croc").EffectScriptRef);
        }

        [Fact]
        public void An_Unregistered_Effect_Script_Ref_Is_Rejected()
        {
            const string unknownScript =
                @"{""cardId"":""mage_ghost"",""name"":""幽灵"",""text"":"""",""manaCost"":1," +
                @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""spell.does.not.exist""}";

            ParseError error = Single(NewParser().Parse(Text(unknownScript)));

            Assert.Equal("mage_ghost", error.CardId);
            Assert.Equal(CardFieldNames.EffectScriptRef, error.FieldName);
            Assert.Equal(ParseErrorKind.UnknownEffectScript, error.Kind);
        }

        [Fact]
        public void A_Line_That_Is_Not_A_Json_Object_Is_Rejected_Without_A_Field()
        {
            ParseError error = Single(NewParser().Parse(Text(ValidMinion.Substring(0, 20))));

            Assert.Equal(1, error.LineNumber);
            Assert.Equal(ParseErrorKind.Malformed, error.Kind);
            Assert.Null(error.FieldName);
            Assert.Null(error.CardId);
        }

        [Fact]
        public void A_Literal_Unpaired_Surrogate_Is_Reported_As_Malformed()
        {
            // Requirement 1.1 requires well-formed UTF-16. The name below carries a literal
            // lone high surrogate, which the JSON reader passes through; it is reported
            // rather than thrown out of the parse, so the rest of the report survives
            // (Requirement 1.5).
            string loneSurrogate =
                "{\"cardId\":\"n_broken\",\"name\":\"河狸\ud83d\",\"text\":\"\",\"manaCost\":2," +
                "\"type\":\"Minion\",\"rarity\":\"Basic\",\"class\":\"Neutral\",\"effectScriptRef\":\"\"," +
                "\"baseAttack\":2,\"baseHealth\":3}";

            ParseError error = Single(NewParser().Parse(Text(loneSurrogate)));

            Assert.Equal("n_broken", error.CardId);
            Assert.Equal(CardFieldNames.Name, error.FieldName);
            Assert.Equal(ParseErrorKind.Malformed, error.Kind);
        }

        [Fact]
        public void An_Escaped_Unpaired_Surrogate_Is_Substituted_By_The_Reader()
        {
            // Documents where the constraint is actually enforced. A \uXXXX escape naming a
            // lone surrogate never reaches the parser as one: the JSON reader substitutes
            // U+FFFD, so the entry parses and the card carries the replacement character.
            // That is lossy, which is exactly why Requirement 1.1 forbids such text at the
            // model boundary — a legal pool cannot contain a lone surrogate, so the
            // serializer never emits this escape and the substitution is unreachable from
            // any legal card.
            const string escaped =
                @"{""cardId"":""n_escaped"",""name"":""河狸\ud83d"",""text"":"""",""manaCost"":2," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":2,""baseHealth"":3}";

            ParseOutcome outcome = NewParser().Parse(Text(escaped));

            Assert.True(outcome.Success);
            Assert.Equal("河狸\ufffd", outcome.Pool!.GetById("n_escaped").Name);
        }

        [Fact]
        public void Every_Error_In_The_Text_Is_Reported_And_No_Pool_Is_Produced()
        {
            const string badEnum =
                @"{""cardId"":""a_enum"",""name"":""枚举"",""text"":"""",""manaCost"":1," +
                @"""type"":""Minion"",""rarity"":""Mythic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";
            const string outOfRange =
                @"{""cardId"":""b_range"",""name"":""越界"",""text"":"""",""manaCost"":99," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1,""baseHealth"":1}";
            const string unknownScript =
                @"{""cardId"":""c_script"",""name"":""幽灵"",""text"":"""",""manaCost"":1," +
                @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""nope""}";

            string text = Text(
                ValidMinion,    // line 1, valid
                badEnum,        // line 2
                string.Empty,   // line 3
                outOfRange,     // line 4
                unknownScript,  // line 5
                ValidMinion);   // line 6, duplicates line 1

            ParseOutcome outcome = NewParser().Parse(text);

            Assert.False(outcome.Success);

            // All-or-nothing: the two valid entries do not survive the rejection.
            Assert.Null(outcome.Pool);

            Assert.Equal(4, outcome.Errors.Count);

            // Reported in ascending line order, so the report reads top-down.
            Assert.Equal(new[] { 1, 2, 4, 5 }, outcome.Errors.Select(e => e.LineNumber));

            Assert.Collection(
                outcome.Errors,
                e =>
                {
                    Assert.Equal(ParseErrorKind.DuplicateId, e.Kind);
                    Assert.Equal(new[] { 1, 6 }, e.DuplicateLines);
                },
                e =>
                {
                    Assert.Equal(ParseErrorKind.BadEnum, e.Kind);
                    Assert.Equal(CardFieldNames.Rarity, e.FieldName);
                    Assert.Equal("a_enum", e.CardId);
                },
                e =>
                {
                    Assert.Equal(ParseErrorKind.OutOfRange, e.Kind);
                    Assert.Equal(CardFieldNames.ManaCost, e.FieldName);
                    Assert.Equal("b_range", e.CardId);
                },
                e =>
                {
                    Assert.Equal(ParseErrorKind.UnknownEffectScript, e.Kind);
                    Assert.Equal(CardFieldNames.EffectScriptRef, e.FieldName);
                    Assert.Equal("c_script", e.CardId);
                });
        }

        [Fact]
        public void All_Violations_On_One_Line_Are_Reported_Together()
        {
            const string manyProblems =
                @"{""cardId"":""d_many"",""name"":"""",""text"":"""",""manaCost"":31," +
                @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
                @"""baseAttack"":1}";

            ParseOutcome outcome = NewParser().Parse(Text(manyProblems));

            Assert.False(outcome.Success);

            // Empty name, mana cost over range, and the missing Minion health, all at once.
            Assert.Equal(
                new[] { CardFieldNames.Name, CardFieldNames.ManaCost, CardFieldNames.BaseHealth },
                outcome.Errors.Select(e => e.FieldName));
            Assert.Equal(
                new[]
                {
                    ParseErrorKind.OutOfRange,
                    ParseErrorKind.OutOfRange,
                    ParseErrorKind.MissingField,
                },
                outcome.Errors.Select(e => e.Kind));
        }

        [Fact]
        public void A_Text_At_The_Entry_Limit_Is_Accepted()
        {
            string text = Text(Enumerable.Range(0, CardLimits.MaxCardEntriesPerText)
                .Select(NumberedMinion).ToArray());

            ParseOutcome outcome = NewParser().Parse(text);

            Assert.True(outcome.Success);
            Assert.Equal(CardLimits.MaxCardEntriesPerText, outcome.Pool!.Count);
        }

        [Fact]
        public void A_Text_Past_The_Entry_Limit_Is_Rejected_At_The_First_Excess_Entry()
        {
            // Requirement 1.4 admits at most 2000 entries; the 2001st is the violation.
            string text = Text(Enumerable.Range(0, CardLimits.MaxCardEntriesPerText + 1)
                .Select(NumberedMinion).ToArray());

            ParseError error = Single(NewParser().Parse(text));

            Assert.Equal(CardLimits.MaxCardEntriesPerText + 1, error.LineNumber);
            Assert.Equal(CardFieldNames.CardEntry, error.FieldName);
            Assert.Equal(ParseErrorKind.OutOfRange, error.Kind);
        }

        private static string NumberedMinion(int index)
        {
            return @"{""cardId"":""bulk_" + index + @""",""name"":""批量"",""text"":""""," +
                @"""manaCost"":1,""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral""," +
                @"""effectScriptRef"":"""",""baseAttack"":1,""baseHealth"":1}";
        }

        [Fact]
        public void The_Same_Text_Yields_The_Same_Report_Every_Time()
        {
            string text = Text(
                @"{""cardId"":""z_last"",""name"":""甲"",""text"":"""",""manaCost"":99," +
                    @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral""," +
                    @"""effectScriptRef"":"""",""baseAttack"":1,""baseHealth"":1}",
                @"{""cardId"":""a_first"",""name"":""乙"",""text"":"""",""manaCost"":99," +
                    @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral""," +
                    @"""effectScriptRef"":"""",""baseAttack"":1,""baseHealth"":1}");

            JsonLinesCardParser parser = NewParser();
            string First(ParseOutcome o)
            {
                return string.Join("|", o.Errors.Select(e => e.ToString()));
            }

            Assert.Equal(First(parser.Parse(text)), First(parser.Parse(text)));
            Assert.Equal(First(parser.Parse(text)), First(NewParser().Parse(text)));
        }
    }
}