using System;
using System.Collections.Generic;
using System.Text;
using CsCheck;
using MyCard.Core.Cards;

namespace MyCard.Core.Tests.Generators
{
    /// <summary>
    /// CsCheck generators for <see cref="CardDefinition"/> and <see cref="CardPool"/>
    /// (task 2.5), used by the round-trip property (Requirements 1.4, 1.8, 1.9).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Everything produced here is <em>valid</em> by construction. The
    /// <see cref="CardDefinition"/> constructor rejects an out-of-range field, so a
    /// generator that emitted an illegal card would throw inside the generator rather than
    /// fail the property, and the round trip would never be exercised. Validity is
    /// therefore encoded in the shape of the generator: the card type is drawn first and
    /// then decides which optional numeric fields exist and whether the effect script
    /// reference may be empty. Invalid input is the subject of Property 2 (task 2.6),
    /// which corrupts serialized <em>text</em> instead of bypassing the model.
    /// </para>
    /// <para>
    /// Strings are assembled from tokens rather than from a raw character generator so
    /// that the interesting classes are reached on purpose instead of by luck: printable
    /// ASCII, CJK, astral characters that only exist as surrogate pairs, the seven
    /// characters JSON gives a short escape, and the C0 controls that need
    /// <c>\uXXXX</c>. Lengths are drawn with weight on both bounds, because
    /// Requirement 1.1's limits are inclusive and an off-by-one there is exactly the kind
    /// of defect a uniform draw over 1..64 almost never hits.
    /// </para>
    /// <para>
    /// Unpaired surrogates are absent from the tokens because Requirement 1.1 requires
    /// well-formed UTF-16 and <see cref="CardDefinition"/> now rejects them, so they are
    /// <em>illegal</em> input rather than merely awkward input. They are exposed as
    /// <see cref="LoneSurrogateToken"/> for the rejection direction (task 2.6). The
    /// constraint exists because an unpaired surrogate has no UTF-8 encoding: the
    /// serializer must escape it and a JSON reader substitutes U+FFFD for the escape, so
    /// such text cannot round-trip through a data file at all.
    /// </para>
    /// <para>
    /// <see cref="CardDefinition.TargetRule"/> is deliberately left at its default. The
    /// card data format has no key for it — the rule is what the effect script declares
    /// once the registry resolves the reference — so a generated non-default rule would
    /// fail the round trip for a reason that is about derived state, not about
    /// serialization.
    /// </para>
    /// </remarks>
    public static class CardDefinitionGen
    {
        /// <summary>
        /// The 1-code-unit character used when the next drawn token would overshoot the
        /// target length. Lengths are measured in UTF-16 code units, matching
        /// <see cref="CardLimits"/>, so a surrogate pair counts as 2 and an exact-length
        /// string cannot always end on a token boundary.
        /// </summary>
        private const char Filler = 'x';

        private static readonly string[] AsciiTokens =
        {
            "a", "m", "z", "A", "M", "Z", "0", "5", "9", "_", "-", ".", "/", " ", "{", "}", ":", "#",
        };

        private static readonly string[] CjkTokens = { "火", "球", "术", "中", "名", "龙", "嘲", "讽" };

        /// <summary>Astral characters, each a surrogate pair (2 code units).</summary>
        private static readonly string[] AstralTokens = { "🐊", "🔥", "🎴", "𠀋" };

        /// <summary>The characters JSON must escape, and those with a short escape form.</summary>
        private static readonly string[] EscapeTokens = { "\"", "\\", "\n", "\r", "\t", "\b", "\f" };

        /// <summary>C0 controls without a short escape; these force <c>\uXXXX</c>.</summary>
        private static readonly string[] ControlTokens = { "\u0000", "\u0001", "\u000b", "\u001f" };

        private static readonly string[] LoneSurrogateTokens = { "\ud800", "\udbff", "\udc00", "\udfff" };

        /// <summary>Characters an effect script reference is spelled from.</summary>
        private static readonly string[] ScriptRefTokens =
        {
            "a", "e", "i", "o", "u", "s", "t", "z", "0", "7", ".", "_",
        };

        /// <summary>
        /// The token mix for <see cref="CardDefinition.Name"/> and
        /// <see cref="CardDefinition.Text"/>: readable characters dominate, with every
        /// escape-triggering class kept frequent enough to appear within 100 iterations.
        /// </summary>
        private static readonly Gen<string> DisplayToken = Gen.Frequency(
            (10, Gen.OneOfConst(AsciiTokens)),
            (5, Gen.OneOfConst(CjkTokens)),
            (3, Gen.OneOfConst(AstralTokens)),
            (4, Gen.OneOfConst(EscapeTokens)),
            (2, Gen.OneOfConst(ControlTokens)));

        /// <summary>
        /// An unpaired surrogate: text Requirement 1.1 forbids. Exposed for the
        /// parse-rejection property (task 2.6), which needs illegal text; the valid
        /// generators here never produce one.
        /// </summary>
        public static readonly Gen<string> LoneSurrogateToken = Gen.OneOfConst(LoneSurrogateTokens);

        /// <summary>
        /// The token mix for <see cref="CardDefinition.CardId"/>. Identifier-ish, plus the
        /// two mandatory JSON escapes so that quoting of the ordering key is covered; no
        /// lone surrogates, because the ID is also a dictionary key and an ordering key and
        /// nothing in the format asks it to carry unencodable text.
        /// </summary>
        private static readonly Gen<string> CardIdToken = Gen.Frequency(
            (12, Gen.OneOfConst(AsciiTokens)),
            (4, Gen.OneOfConst(CjkTokens)),
            (2, Gen.OneOfConst(AstralTokens)),
            (1, Gen.OneOfConst(new[] { "\"", "\\" })));

        private static readonly Gen<string> ScriptRefToken = Gen.OneOfConst(ScriptRefTokens);

        private static readonly Gen<string> CardIdGen =
            StringOfBoundedLength(CardIdToken, CardLimits.CardIdMinLength, CardLimits.CardIdMaxLength);

        private static readonly Gen<string> NameGen =
            StringOfBoundedLength(DisplayToken, CardLimits.NameMinLength, CardLimits.NameMaxLength);

        private static readonly Gen<string> TextGen =
            StringOfBoundedLength(DisplayToken, CardLimits.TextMinLength, CardLimits.TextMaxLength);

        private static readonly Gen<int> ManaCostGen =
            BoundedInt(CardLimits.ManaCostMin, CardLimits.ManaCostMax);

        /// <summary>Every declared card type, so all four branches are exercised.</summary>
        private static readonly Gen<CardType> CardTypeGen = Gen.OneOfConst(
            CardType.Minion, CardType.Spell, CardType.Weapon, CardType.HeroPower);

        private static readonly Gen<Rarity> RarityGen = Gen.OneOfConst(
            Rarity.Basic, Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary);

        private static readonly Gen<HeroClass> HeroClassGen = Gen.OneOfConst(
            HeroClass.Neutral, HeroClass.Warrior, HeroClass.Mage, HeroClass.Hunter, HeroClass.Priest);

        /// <summary>A single valid card definition of any type.</summary>
        public static readonly Gen<CardDefinition> Card = CardTypeGen.SelectMany(CardOfType);

        /// <summary>A single valid card definition of <paramref name="type"/>.</summary>
        public static Gen<CardDefinition> CardOfType(CardType type)
        {
            return Gen.Select(
                CardIdGen,
                NameGen,
                TextGen,
                ManaCostGen,
                RarityGen,
                HeroClassGen,
                EffectScriptRefFor(type),
                NumericFieldsFor(type),
                (cardId, name, text, manaCost, rarity, heroClass, scriptRef, numbers) =>
                    new CardDefinition(
                        cardId, name, text, manaCost, type, rarity, heroClass, scriptRef,
                        baseAttack: numbers.Item1,
                        baseHealth: numbers.Item2,
                        durability: numbers.Item3));
        }

        /// <summary>
        /// A pool of 0 to <paramref name="maxCount"/> cards with unique IDs.
        /// </summary>
        /// <remarks>
        /// IDs are deduplicated rather than resampled until distinct: a duplicate is what
        /// <see cref="CardPool"/> refuses to represent, and dropping the later occurrence
        /// keeps the generator total. The realised count can therefore be below the drawn
        /// count, which is harmless — the property quantifies over pools, not over sizes.
        /// The ceiling stays small because the property serializes and parses the whole
        /// pool on every iteration; entry-count limits are Property 2's concern.
        /// </remarks>
        public static Gen<CardPool> Pool(int minCount = 0, int maxCount = 30)
        {
            return UniqueCards(minCount, maxCount).Select(cards => new CardPool(cards));
        }

        /// <summary>
        /// Cards with unique IDs, before they are wrapped in a <see cref="CardPool"/>.
        /// </summary>
        public static Gen<List<CardDefinition>> UniqueCards(int minCount = 0, int maxCount = 30)
        {
            if (minCount < 0 || maxCount < minCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxCount), maxCount, "The count range must be non-negative and ordered.");
            }

            return Gen.Int[minCount, maxCount]
                .SelectMany(count => Card.Array[count])
                .Select(DedupeById);
        }

        private static List<CardDefinition> DedupeById(CardDefinition[] cards)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kept = new List<CardDefinition>(cards.Length);
            for (int i = 0; i < cards.Length; i++)
            {
                if (seen.Add(cards[i].CardId))
                {
                    kept.Add(cards[i]);
                }
            }

            return kept;
        }

        /// <summary>
        /// The effect script reference for <paramref name="type"/>: non-empty where
        /// Requirement 1.12 demands it, otherwise free to be empty.
        /// </summary>
        private static Gen<string> EffectScriptRefFor(CardType type)
        {
            int min = CardLimits.RequiresNonEmptyEffectScriptRef(type)
                ? 1
                : CardLimits.EffectScriptRefMinLength;

            return StringOfBoundedLength(ScriptRefToken, min, CardLimits.EffectScriptRefMaxLength);
        }

        /// <summary>
        /// The (baseAttack, baseHealth, durability) triple that applies to
        /// <paramref name="type"/> — exactly the fields <see cref="CardLimits"/> says the
        /// type carries, and nothing else (Requirements 1.2, 1.3).
        /// </summary>
        private static Gen<(int?, int?, int?)> NumericFieldsFor(CardType type)
        {
            if (type == CardType.Minion)
            {
                return Gen.Select(
                    BoundedInt(CardLimits.BaseAttackMin, CardLimits.BaseAttackMax),
                    BoundedInt(CardLimits.BaseHealthMin, CardLimits.BaseHealthMax),
                    (attack, health) => ((int?)attack, (int?)health, (int?)null));
            }

            if (type == CardType.Weapon)
            {
                return Gen.Select(
                    BoundedInt(CardLimits.BaseAttackMin, CardLimits.BaseAttackMax),
                    BoundedInt(CardLimits.DurabilityMin, CardLimits.DurabilityMax),
                    (attack, durability) => ((int?)attack, (int?)null, (int?)durability));
            }

            return Gen.Const<(int?, int?, int?)>((null, null, null));
        }

        /// <summary>
        /// An integer in <paramref name="min"/>..<paramref name="max"/> with extra weight
        /// on both inclusive bounds.
        /// </summary>
        private static Gen<int> BoundedInt(int min, int max)
        {
            return Gen.Frequency(
                (3, Gen.Const(min)),
                (3, Gen.Const(max)),
                (4, Gen.Int[min, max]));
        }

        /// <summary>
        /// A string of <paramref name="minLength"/>..<paramref name="maxLength"/> code
        /// units drawn from <paramref name="token"/>, weighted towards both bounds.
        /// </summary>
        private static Gen<string> StringOfBoundedLength(
            Gen<string> token, int minLength, int maxLength)
        {
            return BoundedInt(minLength, maxLength).SelectMany(length => StringOfLength(token, length));
        }

        private static Gen<string> StringOfLength(Gen<string> token, int length)
        {
            if (length == 0)
            {
                return Gen.Const(string.Empty);
            }

            // One token per code unit is always enough, since every token is at least one
            // code unit long; Compose stops as soon as the target length is reached.
            return token.Array[length].Select(tokens => Compose(tokens, length));
        }

        /// <summary>
        /// Concatenates tokens up to exactly <paramref name="length"/> code units,
        /// substituting <see cref="Filler"/> for a token that would overshoot.
        /// </summary>
        private static string Compose(string[] tokens, int length)
        {
            var builder = new StringBuilder(length);
            for (int i = 0; i < tokens.Length && builder.Length < length; i++)
            {
                string token = tokens[i];
                if (builder.Length + token.Length <= length)
                {
                    builder.Append(token);
                }
                else
                {
                    builder.Append(Filler);
                }
            }

            return builder.ToString();
        }
    }
}
