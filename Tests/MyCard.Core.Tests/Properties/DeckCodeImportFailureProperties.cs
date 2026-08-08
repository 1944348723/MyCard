using System;
using System.Collections.Generic;
using System.Linq;
using CsCheck;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using MyCard.Core.Tests.Generators;
using Xunit;

namespace MyCard.Core.Tests.Properties
{
    /// <summary>
    /// Property 8: 套牌码导入失败分类与编辑内容保留 (task 3.5*).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <em>对于任意</em>合法套牌码与任意一种定向破坏（超长、混入非可见 ASCII、Base64 破坏、
    /// 版本号篡改、职业归属不可识别、卡池指纹不匹配、卡牌序号未注册、解码结果违反份数或传说约
    /// 束），导入应被拒绝、返回的失败原因类别应与所施加的破坏类型对应，且当前编辑中的 Deck 内
    /// 容逐条不变。
    /// </para>
    /// <para>
    /// <strong>Validates: Requirements 3.12</strong>
    /// </para>
    /// <para>
    /// The example-based counterpart in <c>Examples/DeckCodeCodecTests</c> pins one code per
    /// failure category; this pins the correspondence over the whole space of legal decks and
    /// of flavours of each damage. That is where the categories can quietly collide, since
    /// <see cref="DeckCodeCodec.Decode"/> reports the first category that fires and a damage
    /// that happens to trip an earlier one would be silently mis-reported.
    /// </para>
    /// <para>
    /// Each iteration asserts the undamaged code decodes cleanly first. Without that a
    /// rejection would prove nothing about the damage: a generator bug producing an
    /// already-illegal deck would leave the property passing for the wrong reason.
    /// </para>
    /// </remarks>
    public class DeckCodeImportFailureProperties
    {
        [Theory]
        [InlineData(DeckCodeCorruptionKind.Overlong)]
        [InlineData(DeckCodeCorruptionKind.NonVisibleAscii)]
        [InlineData(DeckCodeCorruptionKind.MalformedBase64)]
        [InlineData(DeckCodeCorruptionKind.TamperedVersion)]
        [InlineData(DeckCodeCorruptionKind.UnrecognisableClass)]
        [InlineData(DeckCodeCorruptionKind.ForeignPool)]
        [InlineData(DeckCodeCorruptionKind.OutOfRangeOrdinal)]
        [InlineData(DeckCodeCorruptionKind.BrokenDeckRules)]
        public void Property8_A_Corrupted_Code_Is_Refused_By_Its_Category_And_Leaves_The_Edit_Intact(
            DeckCodeCorruptionKind corruption)
        {
            DeckCodeCorruptionGen.Corrupted(corruption).Sample(
                damaged =>
                {
                    // The damage is attributable only if what it was applied to was legal:
                    // the undamaged code has to decode against the pool it was minted from.
                    DeckCodeResult legal = DeckCodeCodec.Instance.Decode(
                        damaged.LegalCode, damaged.SourceRegistry);
                    Assert.True(
                        legal.Success,
                        "The undamaged code was itself rejected (" + legal + "): " + damaged);

                    // The deck open in the builder, as it stood before the import.
                    string name = damaged.EditingDeck.Name;
                    HeroClass heroClass = damaged.EditingDeck.Class;
                    DeckEntry[] before = damaged.EditingDeck.Entries.ToArray();

                    DeckCodeResult result = DeckCodeCodec.Instance.Decode(
                        damaged.Code, damaged.Registry);

                    // Requirement 3.12: the import is refused, and the category reported is
                    // the one the damage corresponds to.
                    Assert.False(result.Success, "The corrupted code was accepted: " + damaged);
                    Assert.Equal(damaged.ExpectedFailure, result.Failure);

                    // Where the damage broke a specific deck rule, that rule is among the
                    // ones named — so the builder can point at it as it does for an edit
                    // rejected in place (Requirement 3.6), rather than merely saying "some
                    // rule".
                    if (damaged.ExpectedViolation.HasValue)
                    {
                        Assert.True(
                            result.HasViolation(damaged.ExpectedViolation.Value),
                            "Expected violation " + damaged.ExpectedViolation.Value + " but got "
                                + result + " for " + damaged);
                    }

                    // Nothing partial comes back, so a caller cannot merge a half-decoded
                    // deck into the one being edited even by forgetting to check Success.
                    Assert.Null(result.Deck);

                    // Requirement 3.12: the deck being edited is unchanged, entry for entry
                    // and in the same order.
                    Assert.Equal(name, damaged.EditingDeck.Name);
                    Assert.Equal(heroClass, damaged.EditingDeck.Class);
                    Assert.Equal(before, damaged.EditingDeck.Entries.ToArray());
                },
                iter: 100);
        }

        /// <summary>
        /// The eight damages of Requirement 3.12 correspond one-to-one with the eight
        /// categories of <see cref="DeckCodeFailureKind"/>.
        /// </summary>
        /// <remarks>
        /// Checked rather than assumed, because the property above trusts
        /// <see cref="DeckCodeCorruptionGen.FailureKindOf"/> as the expected answer. If that
        /// map ever collapsed two damages onto one category, or left a category unreachable,
        /// the property would keep passing while no longer covering what it claims to.
        /// </remarks>
        [Fact]
        public void Property8_Corruption_Kinds_Map_One_To_One_Onto_Failure_Kinds()
        {
            DeckCodeCorruptionKind[] corruptions = DeckCodeCorruptionGen.AllCorruptions;

            // Every declared damage is covered, and none twice.
            Assert.Equal(
                Enum.GetValues<DeckCodeCorruptionKind>().OrderBy(k => k).ToArray(),
                corruptions.OrderBy(k => k).ToArray());

            var mapped = new List<DeckCodeFailureKind>(corruptions.Length);
            foreach (DeckCodeCorruptionKind corruption in corruptions)
            {
                mapped.Add(DeckCodeCorruptionGen.FailureKindOf(corruption));
            }

            // Injective: no two damages share a category, so the reported category identifies
            // the damage.
            Assert.Equal(mapped.Count, mapped.Distinct().Count());

            // Onto: every category is produced by some damage, so no failure the codec can
            // report is left untested.
            Assert.Equal(
                Enum.GetValues<DeckCodeFailureKind>().OrderBy(k => k).ToArray(),
                mapped.OrderBy(k => k).ToArray());
        }
    }
}
