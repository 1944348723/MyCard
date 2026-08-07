using System.Collections.Generic;
using CsCheck;
using MyCard.Core.Cards;
using MyCard.Core.Tests.Fakes;
using MyCard.Core.Tests.Generators;
using Xunit;

namespace MyCard.Core.Tests.Properties
{
    /// <summary>
    /// Property 1: 卡牌数据序列化往返一致性 (task 2.5).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <em>对于任意</em>合法的 Card_Definition 集合，<c>Card_Serializer</c> 输出的文本被
    /// <c>Card_Parser</c> 解析后，应产出卡牌数量相等、且按卡牌 ID 一一对应的全部字段值均相等
    /// 的集合。
    /// </para>
    /// <para>
    /// <strong>Validates: Requirements 1.4, 1.8, 1.9</strong>
    /// </para>
    /// <para>
    /// The example-based counterpart in <c>Examples/CardSerializerTests</c> pins the exact
    /// bytes for a handful of cards; this pins the invariant over the whole input space,
    /// which is where escaping, length bounds and per-type field applicability interact.
    /// Both directions of the round trip are asserted: the pool that comes back is
    /// field-for-field equal, and re-serializing it reproduces the identical text, so the
    /// canonical form is a fixed point rather than merely parseable.
    /// </para>
    /// </remarks>
    public class CardRoundTripProperties
    {
        /// <summary>
        /// Every non-empty effect script reference in <paramref name="pool"/>, registered so
        /// that Requirement 1.7's unregistered-reference check does not reject text the
        /// serializer legitimately produced. Requirement 1.9 is about the round trip, not
        /// about which scripts a build ships.
        /// </summary>
        private static JsonLinesCardParser ParserFor(CardPool pool)
        {
            var refs = new List<string>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                string scriptRef = pool.Cards[i].EffectScriptRef;
                if (scriptRef.Length > 0)
                {
                    refs.Add(scriptRef);
                }
            }

            return new JsonLinesCardParser(new FakeEffectScriptRegistry(refs.ToArray()));
        }

        [Fact]
        public void Property1_Serialized_Card_Data_Parses_Back_Field_For_Field_Equal()
        {
            var serializer = new JsonLinesCardSerializer();

            CardDefinitionGen.Pool().Sample(
                pool =>
                {
                    string text = serializer.Serialize(pool);
                    ParseOutcome outcome = ParserFor(pool).Parse(text);

                    // Requirements 1.4 and 1.8: the serializer's text is text the parser
                    // accepts outright, with the load marked successful.
                    Assert.True(outcome.Success, "The serialized text was rejected: " + Describe(outcome));
                    Assert.Empty(outcome.Errors);

                    CardPool reparsed = outcome.Pool!;

                    // Requirement 1.9: equal card count, and a one-to-one correspondence by
                    // card ID with every field equal. Both pools expose their cards in
                    // ascending ordinal card-ID order, so index i on each side is the same
                    // card — but the ID is compared explicitly rather than assumed, so a
                    // reordering would be reported as such instead of showing up as a field
                    // mismatch.
                    Assert.Equal(pool.Count, reparsed.Count);

                    for (int i = 0; i < pool.Count; i++)
                    {
                        CardDefinition expected = pool.Cards[i];
                        CardDefinition actual = reparsed.Cards[i];

                        Assert.Equal(expected.CardId, actual.CardId);
                        Assert.True(
                            expected.FieldsEqual(actual),
                            "Card '" + Escape(expected.CardId) + "' did not survive the round trip: "
                                + FirstDifference(expected, actual));
                    }

                    // The canonical form is a fixed point: re-serializing the reparsed pool
                    // reproduces the same bytes, so the text is stable under repeated
                    // load/save cycles rather than merely re-readable once.
                    Assert.Equal(text, serializer.Serialize(reparsed));
                },
                iter: 100);
        }

        /// <summary>
        /// Names the first field that differs, with both values escaped. A bare
        /// "did not survive the round trip" would leave the counterexample unactionable,
        /// since the values that break a round trip are usually the ones that do not
        /// render.
        /// </summary>
        private static string FirstDifference(CardDefinition expected, CardDefinition actual)
        {
            if (!string.Equals(expected.Name, actual.Name, System.StringComparison.Ordinal))
            {
                return Report(CardFieldNames.Name, Escape(expected.Name), Escape(actual.Name));
            }

            if (!string.Equals(expected.Text, actual.Text, System.StringComparison.Ordinal))
            {
                return Report(CardFieldNames.Text, Escape(expected.Text), Escape(actual.Text));
            }

            if (expected.ManaCost != actual.ManaCost)
            {
                return Report(CardFieldNames.ManaCost, expected.ManaCost, actual.ManaCost);
            }

            if (expected.Type != actual.Type)
            {
                return Report(CardFieldNames.Type, expected.Type, actual.Type);
            }

            if (expected.Rarity != actual.Rarity)
            {
                return Report(CardFieldNames.Rarity, expected.Rarity, actual.Rarity);
            }

            if (expected.Class != actual.Class)
            {
                return Report(CardFieldNames.Class, expected.Class, actual.Class);
            }

            if (!string.Equals(
                    expected.EffectScriptRef, actual.EffectScriptRef, System.StringComparison.Ordinal))
            {
                return Report(
                    CardFieldNames.EffectScriptRef,
                    Escape(expected.EffectScriptRef), Escape(actual.EffectScriptRef));
            }

            if (expected.BaseAttack != actual.BaseAttack)
            {
                return Report(CardFieldNames.BaseAttack, expected.BaseAttack, actual.BaseAttack);
            }

            if (expected.BaseHealth != actual.BaseHealth)
            {
                return Report(CardFieldNames.BaseHealth, expected.BaseHealth, actual.BaseHealth);
            }

            if (expected.Durability != actual.Durability)
            {
                return Report(CardFieldNames.Durability, expected.Durability, actual.Durability);
            }

            return "target rule expected " + expected.TargetRule + " but was " + actual.TargetRule;
        }

        private static string Report(string field, object? expected, object? actual)
        {
            return field + " expected " + expected + " but was " + actual;
        }

        /// <summary>
        /// Renders a string with every non-printable and non-ASCII code unit as
        /// <c>\uXXXX</c>, so a lone surrogate or a control character is legible in the
        /// failure message.
        /// </summary>
        private static string Escape(string value)
        {
            var builder = new System.Text.StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (char c in value)
            {
                if (c is >= ' ' and <= '~')
                {
                    builder.Append(c);
                }
                else
                {
                    builder.Append("\\u").Append(((int)c).ToString("x4"));
                }
            }

            builder.Append('"');
            builder.Append(" (len ").Append(value.Length).Append(')');
            return builder.ToString();
        }

        private static string Describe(ParseOutcome outcome)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < outcome.Errors.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("; ");
                }

                builder.Append(outcome.Errors[i]);
            }

            return builder.ToString();
        }
    }
}
