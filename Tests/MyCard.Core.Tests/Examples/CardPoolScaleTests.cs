using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Effects;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Example tests asserting the shipped card data file reaches the pool size
    /// Requirement 1.10 demands, and that it is schema-valid while doing so (task 2.9).
    /// </summary>
    /// <remarks>
    /// <para>
    /// These run against the real <c>Assets/StreamingAssets/CardData/cards.jsonl</c>, not a
    /// fixture: the floors are a property of the data a player receives, so a fixture would
    /// assert nothing. The file is copied into the test output by this project's csproj, so
    /// the path resolves from the test assembly's own directory and does not depend on the
    /// working directory or on Unity being present.
    /// </para>
    /// <para>
    /// This is the parser-side half of a pair. <c>CardPoolSizeValidator</c> gates a player
    /// build on the same <see cref="CardPoolScale"/> constants, but it is an editor-only
    /// assembly that never runs under <c>dotnet test</c>, and it deliberately counts entries
    /// instead of parsing because it has no effect script registry to resolve against. Here
    /// the file goes through the real <see cref="JsonLinesCardParser"/>, so a shortfall and
    /// a schema break are both caught in CI rather than only at build time. Both sides read
    /// the floors from <see cref="CardPoolScale"/> so the two checks cannot drift apart.
    /// </para>
    /// </remarks>
    public class CardPoolScaleTests
    {
        /// <summary>The shipped data file, as copied next to the test assembly.</summary>
        private const string CardDataRelativePath = "CardData/cards.jsonl";

        /// <summary>
        /// The classes a player can pick, i.e. every <see cref="HeroClass"/> except
        /// <see cref="HeroClass.Neutral"/>, each of which carries its own floor.
        /// </summary>
        public static TheoryData<HeroClass> PlayableClasses => new TheoryData<HeroClass>
        {
            HeroClass.Warrior,
            HeroClass.Mage,
            HeroClass.Hunter,
            HeroClass.Priest,
        };

        [Fact]
        public void The_Shipped_Card_Data_Parses_With_No_Errors()
        {
            // Requirement 1.10 counts Card_Definitions, so the file has to be loadable at
            // all before a count means anything: 133 malformed lines are 0 definitions.
            ParseOutcome outcome = ParseShippedCardData();

            Assert.True(
                outcome.Success,
                "The shipped card data must parse cleanly, but "
                    + outcome.Errors.Count + " error(s) were reported: "
                    + DescribeErrors(outcome.Errors));
            Assert.Empty(outcome.Errors);
        }

        [Fact]
        public void The_Shipped_Card_Pool_Meets_The_Total_Floor()
        {
            CardPool pool = LoadShippedCardPool();

            Assert.True(
                pool.Count >= CardPoolScale.MinTotalCards,
                "The shipped card pool holds " + pool.Count + " card definition(s), "
                    + (CardPoolScale.MinTotalCards - pool.Count) + " short of the "
                    + CardPoolScale.MinTotalCards + " Requirement 1.10 demands.");
        }

        [Fact]
        public void The_Shipped_Card_Pool_Meets_The_Neutral_Floor()
        {
            // Neutral carries a higher floor than a class does because every deck draws on
            // it: it is the shared half of all four class pools.
            CardPool pool = LoadShippedCardPool();
            int actual = CountOf(pool, HeroClass.Neutral);
            int required = CardPoolScale.MinCardsFor(HeroClass.Neutral);

            Assert.True(
                actual >= required,
                "The shipped card pool holds " + actual + " Neutral card definition(s), "
                    + (required - actual) + " short of the " + required
                    + " Requirement 1.10 demands.");
        }

        [Theory]
        [MemberData(nameof(PlayableClasses))]
        public void The_Shipped_Card_Pool_Meets_The_Floor_For_Each_Playable_Class(HeroClass heroClass)
        {
            // One case per class rather than one assertion over all four: a shortfall names
            // the class that is short in the test name, without a passing class masking it.
            CardPool pool = LoadShippedCardPool();
            int actual = CountOf(pool, heroClass);
            int required = CardPoolScale.MinCardsFor(heroClass);

            Assert.True(
                actual >= required,
                "The shipped card pool holds " + actual + " " + heroClass
                    + " card definition(s), " + (required - actual) + " short of the "
                    + required + " Requirement 1.10 demands.");
        }

        [Fact]
        public void Every_Hero_Class_Is_Represented_In_The_Shipped_Pool()
        {
            // Guards the counting itself: were the class field read wrongly, the per-class
            // assertions above could all be measuring the same bucket.
            CardPool pool = LoadShippedCardPool();

            Assert.Equal(
                pool.Count,
                CountOf(pool, HeroClass.Neutral)
                    + CountOf(pool, HeroClass.Warrior)
                    + CountOf(pool, HeroClass.Mage)
                    + CountOf(pool, HeroClass.Hunter)
                    + CountOf(pool, HeroClass.Priest));
        }

        private static int CountOf(CardPool pool, HeroClass heroClass)
        {
            return pool.Cards.Count(c => c.Class == heroClass);
        }

        /// <summary>
        /// Parses the shipped card data with a registry built from the references the data
        /// itself carries.
        /// </summary>
        /// <remarks>
        /// The registry goes through the real <see cref="EffectScriptStartup"/> entry point,
        /// so every reference is still bounds- and duplicate-checked by
        /// <see cref="EffectScriptRegistryBuilder"/>. It cannot yet be built from a shipped
        /// <see cref="IEffectScriptSource"/>, because no effect script source exists — the
        /// script bodies arrive with the effect script model in a later task. Harvesting the
        /// references from the data is therefore the narrowest honest registry available:
        /// it makes the Requirement 1.7 resolution check vacuous for this one test, while
        /// leaving every other schema rule (types, ranges, required and inapplicable fields,
        /// duplicate IDs, well-formed UTF-16) under real scrutiny. Once a script source
        /// ships, this should switch to it so that a card naming a script the build does not
        /// have also fails here.
        /// </remarks>
        private static ParseOutcome ParseShippedCardData()
        {
            string text = ReadShippedCardData();
            EffectScriptRegistry registry =
                EffectScriptStartup.BuildRegistryFromRefs(HarvestEffectScriptRefs(text));

            return new JsonLinesCardParser(registry).Parse(text);
        }

        private static CardPool LoadShippedCardPool()
        {
            ParseOutcome outcome = ParseShippedCardData();
            Assert.True(
                outcome.Success,
                "The shipped card data does not parse, so its size cannot be assessed: "
                    + DescribeErrors(outcome.Errors));

            return outcome.Pool!;
        }

        /// <summary>
        /// Collects the distinct non-empty <c>effectScriptRef</c> values in the text.
        /// </summary>
        /// <remarks>
        /// Reads only that one field and ignores anything it cannot understand: a line this
        /// cannot read is a line the parser will reject on its own, and swallowing it here
        /// keeps that rejection as the reported failure instead of an exception from the
        /// harvest.
        /// </remarks>
        private static IEnumerable<string> HarvestEffectScriptRefs(string text)
        {
            var refs = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#' || trimmed[0] != '{')
                {
                    continue;
                }

                JObject obj;
                try
                {
                    obj = JObject.Parse(trimmed);
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    continue;
                }

                if (!obj.TryGetValue(
                        CardFieldNames.EffectScriptRef, StringComparison.Ordinal, out JToken? token)
                    || token == null
                    || token.Type != JTokenType.String)
                {
                    continue;
                }

                string? value = token.Value<string>();
                if (!string.IsNullOrEmpty(value) && seen.Add(value!))
                {
                    refs.Add(value!);
                }
            }

            return refs;
        }

        private static string ReadShippedCardData()
        {
            string path = Path.Combine(AppContext.BaseDirectory, CardDataRelativePath);

            // An absent file must fail loudly. Treating "no card data" as "nothing to
            // check" would let the pool be deleted without a single test noticing.
            Assert.True(
                File.Exists(path),
                "The shipped card data file was not found at '" + path
                    + "'. It is copied into the test output by MyCard.Core.Tests.csproj.");

            return File.ReadAllText(path);
        }

        private static string DescribeErrors(IReadOnlyList<ParseError> errors)
        {
            const int Shown = 10;
            string listed = string.Join("; ", errors.Take(Shown).Select(e => e.ToString()));

            return errors.Count > Shown
                ? listed + "; (" + (errors.Count - Shown) + " more)"
                : listed;
        }
    }
}
