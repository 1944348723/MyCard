using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Effects;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="EffectScriptRegistry"/>, its builder and the start-up
    /// composition (task 2.7).
    /// </summary>
    /// <remarks>
    /// The registry exists to answer one question for the parser — is this reference a
    /// script this build ships (Requirement 1.7) — so these focus on the answer being
    /// stable: the same reference resolves the same way on repeat calls and across two
    /// registries built from the same set, and a built registry cannot be changed
    /// afterwards. The last test drives the real parser through the real registry to confirm
    /// the two actually fit together.
    /// </remarks>
    public class EffectScriptRegistryTests
    {
        private sealed class ListSource : IEffectScriptSource
        {
            private readonly string[] _refs;

            public ListSource(params string[] refs)
            {
                _refs = refs;
            }

            public void RegisterInto(EffectScriptRegistryBuilder builder)
            {
                builder.RegisterRange(_refs);
            }
        }

        [Fact]
        public void The_Empty_Registry_Knows_Nothing()
        {
            Assert.Equal(0, EffectScriptRegistry.Empty.Count);
            Assert.Empty(EffectScriptRegistry.Empty.RegisteredRefs);
            Assert.False(EffectScriptRegistry.Empty.IsRegistered("spell.damage.single.6"));
        }

        [Fact]
        public void A_Registered_Reference_Resolves_And_An_Unregistered_One_Does_Not()
        {
            EffectScriptRegistry registry = new EffectScriptRegistryBuilder()
                .Register("spell.damage.single.6")
                .Register("minion.battlecry.draw.1")
                .Build();

            Assert.Equal(2, registry.Count);
            Assert.True(registry.IsRegistered("spell.damage.single.6"));
            Assert.True(registry.IsRegistered("minion.battlecry.draw.1"));
            Assert.False(registry.IsRegistered("spell.damage.single.7"));
        }

        [Fact]
        public void Resolution_Is_Ordinal_And_Case_Sensitive()
        {
            // Case-insensitive or culture-aware matching would make the answer depend on the
            // host locale, which the determinism requirement rules out.
            EffectScriptRegistry registry = new EffectScriptRegistryBuilder()
                .Register("spell.Damage")
                .Build();

            Assert.True(registry.IsRegistered("spell.Damage"));
            Assert.False(registry.IsRegistered("spell.damage"));
            Assert.False(registry.IsRegistered("SPELL.DAMAGE"));
        }

        [Fact]
        public void Repeated_Queries_Give_The_Same_Answer()
        {
            EffectScriptRegistry registry = new EffectScriptRegistryBuilder()
                .Register("spell.damage.single.6")
                .Build();

            for (int i = 0; i < 5; i++)
            {
                Assert.True(registry.IsRegistered("spell.damage.single.6"));
                Assert.False(registry.IsRegistered("spell.heal.single.2"));
            }
        }

        [Fact]
        public void Registration_Order_Does_Not_Affect_The_Result()
        {
            var refs = new[] { "c.script", "a.script", "b.script" };

            EffectScriptRegistry forward = new EffectScriptRegistryBuilder()
                .RegisterRange(refs).Build();
            EffectScriptRegistry reversed = new EffectScriptRegistryBuilder()
                .RegisterRange(refs.Reverse()).Build();

            Assert.Equal(new[] { "a.script", "b.script", "c.script" }, forward.RegisteredRefs);
            Assert.Equal(forward.RegisteredRefs, reversed.RegisteredRefs);
            foreach (string r in refs)
            {
                Assert.True(forward.IsRegistered(r));
                Assert.True(reversed.IsRegistered(r));
            }
        }

        [Fact]
        public void A_Built_Registry_Is_Unaffected_By_Later_Registrations()
        {
            var builder = new EffectScriptRegistryBuilder().Register("first.script");
            EffectScriptRegistry snapshot = builder.Build();

            builder.Register("second.script");

            Assert.Equal(1, snapshot.Count);
            Assert.False(snapshot.IsRegistered("second.script"));
            Assert.True(builder.Build().IsRegistered("second.script"));
        }

        [Fact]
        public void An_Empty_Builder_Builds_The_Empty_Registry()
        {
            Assert.Same(EffectScriptRegistry.Empty, new EffectScriptRegistryBuilder().Build());
        }

        [Fact]
        public void Contains_Reports_What_Has_Been_Registered()
        {
            var builder = new EffectScriptRegistryBuilder();

            Assert.False(builder.Contains("spell.damage.single.6"));
            builder.Register("spell.damage.single.6");
            Assert.True(builder.Contains("spell.damage.single.6"));
            Assert.Equal(1, builder.Count);
        }

        [Fact]
        public void Registering_The_Same_Reference_Twice_Is_Rejected()
        {
            // Two sources claiming one name would otherwise be resolved by start-up order.
            var builder = new EffectScriptRegistryBuilder().Register("spell.damage.single.6");

            Assert.Throws<ArgumentException>(() => builder.Register("spell.damage.single.6"));
            Assert.Equal(1, builder.Count);
        }

        [Fact]
        public void References_No_Card_Field_Could_Hold_Are_Rejected()
        {
            var builder = new EffectScriptRegistryBuilder();

            Assert.Throws<ArgumentNullException>(() => builder.Register(null!));
            Assert.Throws<ArgumentException>(() => builder.Register(string.Empty));
            Assert.Throws<ArgumentException>(() =>
                builder.Register(new string('a', CardLimits.EffectScriptRefMaxLength + 1)));
            // Unpaired high surrogate: not well-formed UTF-16 (Requirement 1.1).
            Assert.Throws<ArgumentException>(() => builder.Register("bad\uD800ref"));

            Assert.Equal(0, builder.Count);
            // The longest legal reference is still accepted.
            builder.Register(new string('a', CardLimits.EffectScriptRefMaxLength));
            Assert.Equal(1, builder.Count);
        }

        [Fact]
        public void Startup_Composes_Every_Source_In_Order()
        {
            EffectScriptRegistry registry = EffectScriptStartup.BuildRegistry(
                new ListSource("spell.damage.single.6", "spell.heal.single.2"),
                new ListSource("minion.deathrattle.summon.1"));

            Assert.Equal(3, registry.Count);
            Assert.True(registry.IsRegistered("spell.damage.single.6"));
            Assert.True(registry.IsRegistered("spell.heal.single.2"));
            Assert.True(registry.IsRegistered("minion.deathrattle.summon.1"));
        }

        [Fact]
        public void Startup_Rejects_Null_Input_And_Overlapping_Sources()
        {
            Assert.Throws<ArgumentNullException>(() =>
                EffectScriptStartup.BuildRegistry((IEnumerable<IEffectScriptSource>)null!));
            Assert.Throws<ArgumentNullException>(() =>
                EffectScriptStartup.BuildRegistry(new ListSource("a.script"), null!));
            Assert.Throws<ArgumentException>(() =>
                EffectScriptStartup.BuildRegistry(
                    new ListSource("a.script"), new ListSource("a.script")));
        }

        [Fact]
        public void Startup_With_No_Sources_Yields_The_Empty_Registry()
        {
            Assert.Same(EffectScriptRegistry.Empty, EffectScriptStartup.BuildRegistry());
        }

        [Fact]
        public void BuildRegistryFromRefs_Registers_Each_Reference()
        {
            EffectScriptRegistry registry = EffectScriptStartup.BuildRegistryFromRefs(
                new[] { "spell.damage.single.6", "spell.heal.single.2" });

            Assert.Equal(2, registry.Count);
            Assert.True(registry.IsRegistered("spell.heal.single.2"));
        }

        [Fact]
        public void The_Parser_Accepts_Registered_Scripts_And_Rejects_Unregistered_Ones()
        {
            // Requirement 1.7 end to end: the concrete registry drives the real parser.
            EffectScriptRegistry registry = EffectScriptStartup.BuildRegistryFromRefs(
                new[] { "spell.damage.single.6" });
            var parser = new JsonLinesCardParser(registry);

            const string Registered =
                @"{""cardId"":""mage_fireball"",""name"":""火球术"",""text"":""造成 6 点伤害。""," +
                @"""manaCost"":4,""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""spell.damage.single.6""}";
            const string Unregistered =
                @"{""cardId"":""mage_unknown"",""name"":""未知法术"",""text"":"""",""manaCost"":1," +
                @"""type"":""Spell"",""rarity"":""Basic"",""class"":""Mage""," +
                @"""effectScriptRef"":""spell.does.not.exist""}";

            Assert.True(parser.Parse(Registered).Success);

            ParseOutcome rejected = parser.Parse(Unregistered);

            Assert.False(rejected.Success);
            ParseError error = Assert.Single(rejected.Errors);
            Assert.Equal(ParseErrorKind.UnknownEffectScript, error.Kind);
            Assert.Equal("mage_unknown", error.CardId);
        }
    }
}
