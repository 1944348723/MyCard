using System;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Tests.Fakes;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="CardPoolStore"/> (task 2.4).
    /// </summary>
    /// <remarks>
    /// The point of the store is what it keeps when a load fails, so these drive it with
    /// the real <see cref="JsonLinesCardParser"/> rather than a stubbed outcome: a rejection
    /// must leave the previously loaded pool intact (Requirement 1.5), and a rejection with
    /// no prior success must leave an empty pool in the not-loaded state (Requirement 1.11).
    /// </remarks>
    public class CardPoolStoreTests
    {
        private const string RegisteredSpellScript = "spell.damage.single.6";

        private const string ValidMinion =
            @"{""cardId"":""neutral_river_croc"",""name"":""河狸"",""text"":"""",""manaCost"":2," +
            @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
            @"""baseAttack"":2,""baseHealth"":3}";

        private const string ValidSpell =
            @"{""cardId"":""mage_fireball"",""name"":""火球术"",""text"":""造成 6 点伤害。"",""manaCost"":4," +
            @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
            @"""effectScriptRef"":""spell.damage.single.6""}";

        /// <summary>A minion whose base health of 0 is below the range Requirement 1.2 allows.</summary>
        private const string OutOfRangeMinion =
            @"{""cardId"":""neutral_broken"",""name"":""坏牌"",""text"":"""",""manaCost"":1," +
            @"""type"":""Minion"",""rarity"":""Basic"",""class"":""Neutral"",""effectScriptRef"":""""," +
            @"""baseAttack"":1,""baseHealth"":0}";

        private static CardPoolStore NewStore()
        {
            return new CardPoolStore(new JsonLinesCardParser(
                new FakeEffectScriptRegistry(RegisteredSpellScript)));
        }

        [Fact]
        public void A_Fresh_Store_Is_NotLoaded_With_An_Empty_Pool()
        {
            CardPoolStore store = NewStore();

            Assert.Equal(LoadStatus.NotLoaded, store.Status);
            Assert.Same(CardPool.Empty, store.Pool);
            Assert.Equal(0, store.Pool.Count);
            Assert.Empty(store.LastErrors);
        }

        [Fact]
        public void A_Successful_Reload_Publishes_The_Parsed_Pool()
        {
            CardPoolStore store = NewStore();

            ParseOutcome outcome = store.Reload(ValidMinion + "\n" + ValidSpell);

            Assert.True(outcome.Success);
            Assert.Equal(LoadStatus.Loaded, store.Status);
            Assert.Same(outcome.Pool, store.Pool);
            Assert.Equal(
                new[] { "mage_fireball", "neutral_river_croc" },
                store.Pool.Cards.Select(c => c.CardId));
            Assert.Empty(store.LastErrors);
        }

        [Fact]
        public void A_Rejected_Reload_Keeps_The_Last_Successful_Pool()
        {
            // Requirement 1.5: a bad edit must not degrade a build that already has data.
            CardPoolStore store = NewStore();
            store.Reload(ValidMinion);
            CardPool loaded = store.Pool;

            ParseOutcome outcome = store.Reload(OutOfRangeMinion);

            Assert.False(outcome.Success);
            Assert.Null(outcome.Pool);
            Assert.Equal(LoadStatus.Loaded, store.Status);
            Assert.Same(loaded, store.Pool);
            Assert.Equal("neutral_river_croc", Assert.Single(store.Pool.Cards).CardId);
        }

        [Fact]
        public void A_Rejected_Reload_Without_A_Prior_Success_Stays_NotLoaded_And_Empty()
        {
            // Requirement 1.11.
            CardPoolStore store = NewStore();

            ParseOutcome outcome = store.Reload(OutOfRangeMinion);

            Assert.False(outcome.Success);
            Assert.Equal(LoadStatus.NotLoaded, store.Status);
            Assert.Same(CardPool.Empty, store.Pool);
            Assert.Equal(0, store.Pool.Count);
        }

        [Fact]
        public void A_Rejection_Exposes_Every_Error_And_A_Later_Success_Clears_Them()
        {
            CardPoolStore store = NewStore();

            ParseOutcome rejected = store.Reload(OutOfRangeMinion + "\nnot json at all");

            Assert.Equal(rejected.Errors, store.LastErrors);
            Assert.Equal(2, store.LastErrors.Count);
            Assert.Equal(new[] { 1, 2 }, store.LastErrors.Select(e => e.LineNumber));

            store.Reload(ValidSpell);

            Assert.Empty(store.LastErrors);
        }

        [Fact]
        public void Each_Successful_Reload_Replaces_The_Previous_Pool()
        {
            CardPoolStore store = NewStore();

            store.Reload(ValidMinion);
            Assert.Equal(new[] { "neutral_river_croc" }, store.Pool.Cards.Select(c => c.CardId));

            store.Reload(ValidSpell);

            // A replacement, not a merge: the earlier card is gone.
            Assert.Equal(LoadStatus.Loaded, store.Status);
            Assert.Equal(new[] { "mage_fireball" }, store.Pool.Cards.Select(c => c.CardId));
        }

        [Fact]
        public void An_Empty_Text_Loads_An_Empty_Pool_As_A_Success()
        {
            // Distinct from NotLoaded: a card file that legitimately holds no entries is a
            // successful load, and Status is what tells the two apart.
            CardPoolStore store = NewStore();

            ParseOutcome outcome = store.Reload(string.Empty);

            Assert.True(outcome.Success);
            Assert.Equal(LoadStatus.Loaded, store.Status);
            Assert.Equal(0, store.Pool.Count);
        }

        [Fact]
        public void Null_Arguments_Are_Rejected()
        {
            Assert.Throws<ArgumentNullException>(() => new CardPoolStore(null!));
            Assert.Throws<ArgumentNullException>(() => NewStore().Reload(null!));
        }
    }
}
