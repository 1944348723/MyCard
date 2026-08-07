#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using MyCard.Core.Cards;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MyCard.Core.Cards.Editor
{
    /// <summary>
    /// Fails a player build whose shipped card data file does not reach the pool size
    /// Requirement 1.10 demands.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The floors are a property of the <em>shipped data</em>, not of the code, so no
    /// runtime type can enforce them: a build with 90 cards compiles and boots perfectly
    /// well and only fails later, when a player cannot assemble a legal deck for a class.
    /// A build-time gate is the last point at which that is still cheap to notice.
    /// </para>
    /// <para>
    /// This check deliberately counts entries rather than running <c>Card_Parser</c>.
    /// A full parse also resolves every <c>effectScriptRef</c> against the effect script
    /// registry (Requirement 1.7), which means it can only run once a host has composed
    /// its registry — a runtime concern the editor has no business reconstructing. Schema
    /// validity of the same file is asserted by the card pool example test, which does have
    /// a registry; the two checks are complementary, not redundant.
    /// </para>
    /// <para>
    /// Every shortfall is reported before the build is stopped, so one build attempt tells
    /// the whole story instead of surfacing the classes one at a time.
    /// </para>
    /// </remarks>
    public sealed class CardPoolSizeValidator : IPreprocessBuildWithReport
    {
        /// <summary>The shipped card data file, relative to <c>StreamingAssets</c>.</summary>
        public const string CardDataRelativePath = "CardData/cards.jsonl";

        private const string MenuPath = "Tools/MyCard/Validate Card Pool Size";

        /// <summary>
        /// Runs before every other build callback: a size shortfall should stop the build
        /// before it spends time on asset processing.
        /// </summary>
        public int callbackOrder => -10000;

        public void OnPreprocessBuild(BuildReport report)
        {
            IReadOnlyList<string> failures = Validate(AbsoluteCardDataPath());
            if (failures.Count == 0)
            {
                return;
            }

            for (int i = 0; i < failures.Count; i++)
            {
                Debug.LogError("[CardPoolSizeValidator] " + failures[i]);
            }

            // BuildFailedException is what actually aborts the build; LogError alone would
            // let a batch-mode build report success with a broken pool.
            throw new BuildFailedException(
                "Card pool size validation failed (Requirement 1.10): "
                    + failures.Count + " problem(s) in " + CardDataRelativePath
                    + ". See the preceding errors.");
        }

        /// <summary>
        /// Runs the same check on demand, so the pool can be verified while authoring cards
        /// instead of only when a build is attempted.
        /// </summary>
        [MenuItem(MenuPath)]
        public static void ValidateFromMenu()
        {
            string path = AbsoluteCardDataPath();
            IReadOnlyList<string> failures = Validate(path);
            if (failures.Count == 0)
            {
                Debug.Log(
                    "[CardPoolSizeValidator] Card pool size OK: " + Describe(path));
                return;
            }

            for (int i = 0; i < failures.Count; i++)
            {
                Debug.LogError("[CardPoolSizeValidator] " + failures[i]);
            }
        }

        /// <summary>
        /// Checks the card data file at <paramref name="absolutePath"/> against the
        /// <see cref="CardPoolScale"/> floors.
        /// </summary>
        /// <returns>
        /// One message per shortfall, empty when the pool is large enough. A missing or
        /// unreadable file is itself a failure: an absent card pool must never pass as
        /// "nothing to check".
        /// </returns>
        public static IReadOnlyList<string> Validate(string absolutePath)
        {
            if (absolutePath == null)
            {
                throw new ArgumentNullException(nameof(absolutePath));
            }

            var failures = new List<string>();

            string text;
            try
            {
                text = File.ReadAllText(absolutePath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                failures.Add("Cannot read the card data file at '" + absolutePath + "': " + ex.Message);
                return failures;
            }

            CardCounts counts = Count(text, failures);
            if (failures.Count > 0)
            {
                // A line that is not a JSON object makes every count downstream a guess;
                // report the malformed lines rather than a shortfall they caused.
                return failures;
            }

            if (counts.Total < CardPoolScale.MinTotalCards)
            {
                failures.Add(
                    "The card pool holds " + counts.Total + " card definition(s); Requirement 1.10 "
                        + "requires at least " + CardPoolScale.MinTotalCards + ".");
            }

            foreach (HeroClass heroClass in HeroClasses)
            {
                int actual = counts.PerClass[heroClass];
                int required = CardPoolScale.MinCardsFor(heroClass);
                if (actual < required)
                {
                    failures.Add(
                        "The card pool holds " + actual + " " + heroClass + " card definition(s); "
                            + "Requirement 1.10 requires at least " + required + ".");
                }
            }

            return failures;
        }

        /// <summary>The absolute path of the shipped card data file in this project.</summary>
        public static string AbsoluteCardDataPath()
        {
            return Path.Combine(Application.streamingAssetsPath, CardDataRelativePath)
                .Replace('\\', '/');
        }

        private static readonly HeroClass[] HeroClasses =
        {
            HeroClass.Neutral,
            HeroClass.Warrior,
            HeroClass.Mage,
            HeroClass.Hunter,
            HeroClass.Priest,
        };

        /// <summary>
        /// Counts entries per hero class, appending a message for any line that is not a
        /// single JSON object carrying a known <c>class</c> value.
        /// </summary>
        /// <remarks>
        /// Blank lines and <c>#</c> comment lines are skipped but still consume a line
        /// number, matching <c>Card_Parser</c> so a message here points at the same line an
        /// editor shows (Requirement 1.5).
        /// </remarks>
        private static CardCounts Count(string text, List<string> failures)
        {
            var perClass = new Dictionary<HeroClass, int>(HeroClasses.Length);
            for (int i = 0; i < HeroClasses.Length; i++)
            {
                perClass[HeroClasses[i]] = 0;
            }

            int total = 0;
            string[] lines = SplitLines(text);
            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                if (IsIgnorable(lines[i]))
                {
                    continue;
                }

                JObject? obj = TryParseObject(lines[i]);
                if (obj == null)
                {
                    failures.Add("Line " + lineNumber + " is not a single JSON object.");
                    continue;
                }

                total++;

                if (!obj.TryGetValue(CardFieldNames.Class, StringComparison.Ordinal, out JToken? token)
                    || token == null
                    || token.Type != JTokenType.String)
                {
                    failures.Add(
                        "Line " + lineNumber + " has no string '" + CardFieldNames.Class + "' field.");
                    continue;
                }

                string? raw = token.Value<string>();
                if (raw == null || !TryParseHeroClass(raw, out HeroClass heroClass))
                {
                    failures.Add(
                        "Line " + lineNumber + " has an unknown '" + CardFieldNames.Class + "' value '"
                            + raw + "'.");
                    continue;
                }

                perClass[heroClass] = perClass[heroClass] + 1;
            }

            return new CardCounts(total, perClass);
        }

        /// <summary>
        /// Matches a class name against the <see cref="HeroClass"/> spelling, ordinally.
        /// Case-sensitive for the same reason the parser is: the serializer writes the
        /// declared spelling, so anything else is data the round trip cannot reproduce.
        /// </summary>
        private static bool TryParseHeroClass(string raw, out HeroClass heroClass)
        {
            for (int i = 0; i < HeroClasses.Length; i++)
            {
                if (string.Equals(HeroClasses[i].ToString(), raw, StringComparison.Ordinal))
                {
                    heroClass = HeroClasses[i];
                    return true;
                }
            }

            heroClass = HeroClass.Neutral;
            return false;
        }

        private static JObject? TryParseObject(string line)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(line)))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    reader.SupportMultipleContent = true;

                    if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                    {
                        return null;
                    }

                    JObject obj = JObject.Load(reader);
                    return reader.Read() ? null : obj;
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string[] SplitLines(string text)
        {
            string body = text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;

            string[] lines = body.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length > 0 && line[line.Length - 1] == '\r')
                {
                    lines[i] = line.Substring(0, line.Length - 1);
                }
            }

            return lines;
        }

        private static bool IsIgnorable(string line)
        {
            foreach (char c in line)
            {
                if (char.IsWhiteSpace(c))
                {
                    continue;
                }

                return c == '#';
            }

            return true;
        }

        private static string Describe(string absolutePath)
        {
            var ignored = new List<string>();
            CardCounts counts = Count(File.ReadAllText(absolutePath), ignored);

            var parts = new List<string>(HeroClasses.Length);
            for (int i = 0; i < HeroClasses.Length; i++)
            {
                parts.Add(HeroClasses[i] + " " + counts.PerClass[HeroClasses[i]]);
            }

            return counts.Total + " cards (" + string.Join(", ", parts) + ").";
        }

        private readonly struct CardCounts
        {
            public CardCounts(int total, Dictionary<HeroClass, int> perClass)
            {
                Total = total;
                PerClass = perClass;
            }

            public int Total { get; }

            public Dictionary<HeroClass, int> PerClass { get; }
        }
    }
}
