using MyCard.Core.Cards;
using MyCard.Core.Decks;

namespace MyCard.Core.Tests.Generators
{
    /// <summary>
    /// The kind of damage applied to an otherwise legal deck code, named after the damage
    /// rather than after the failure it is expected to produce.
    /// </summary>
    /// <remarks>
    /// Property 8 quantifies over the eight damages Requirement 3.12 names and asserts that
    /// each maps onto one <see cref="DeckCodeFailureKind"/>. Keeping the damage and the
    /// reported category in separate types is what makes that mapping something the test can
    /// check rather than something it assumes:
    /// <see cref="DeckCodeCorruptionGen.FailureKindOf"/> is the map, and
    /// <c>Property8_Corruption_Kinds_Map_One_To_One_Onto_Failure_Kinds</c> pins it as a
    /// bijection.
    /// </remarks>
    public enum DeckCodeCorruptionKind
    {
        /// <summary>The code is padded past the 256-character ceiling (超长).</summary>
        Overlong,

        /// <summary>A character outside 0x21..0x7E is spliced in (混入非可见 ASCII).</summary>
        NonVisibleAscii,

        /// <summary>
        /// The Base64Url envelope, or the byte layout inside it, is broken (Base64 破坏).
        /// </summary>
        MalformedBase64,

        /// <summary>The leading version byte is changed (版本号篡改).</summary>
        TamperedVersion,

        /// <summary>The class field is set to no defined class (职业归属不可识别).</summary>
        UnrecognisableClass,

        /// <summary>
        /// The code and the reading pool disagree on the ordinal mapping (卡池指纹不匹配).
        /// </summary>
        ForeignPool,

        /// <summary>An ordinal is pushed outside the pool (卡牌序号未注册).</summary>
        OutOfRangeOrdinal,

        /// <summary>
        /// The body still parses and every ordinal resolves, but the deck it describes
        /// breaks the copy or Legendary rules (解码结果违反份数或传说约束).
        /// </summary>
        BrokenDeckRules,
    }

    /// <summary>
    /// One corrupted deck code together with everything Property 8 needs to judge it: the
    /// legal code it was derived from, the registry it is to be read against, the category
    /// the damage must be reported as, and the deck the player is editing at import time.
    /// </summary>
    public sealed class CorruptedDeckCode
    {
        internal CorruptedDeckCode(
            DeckCodeCorruptionKind corruption,
            string code,
            string legalCode,
            CardIndexRegistry registry,
            CardIndexRegistry sourceRegistry,
            Deck sourceDeck,
            Deck editingDeck,
            DeckViolationKind? expectedViolation,
            string description)
        {
            Corruption = corruption;
            Code = code;
            LegalCode = legalCode;
            Registry = registry;
            SourceRegistry = sourceRegistry;
            SourceDeck = sourceDeck;
            EditingDeck = editingDeck;
            ExpectedViolation = expectedViolation;
            Description = description;
        }

        /// <summary>The damage applied.</summary>
        public DeckCodeCorruptionKind Corruption { get; }

        /// <summary>The category the damage must be reported as.</summary>
        public DeckCodeFailureKind ExpectedFailure => DeckCodeCorruptionGen.FailureKindOf(Corruption);

        /// <summary>
        /// The deck rule the damage breaks, for
        /// <see cref="DeckCodeCorruptionKind.BrokenDeckRules"/> only; null otherwise. Lets
        /// the property check that the rules reported alongside
        /// <see cref="DeckCodeFailureKind.ViolatesDeckRules"/> name the rule actually broken,
        /// not merely that some rule was.
        /// </summary>
        public DeckViolationKind? ExpectedViolation { get; }

        /// <summary>The corrupted code, i.e. what the player pastes in.</summary>
        public string Code { get; }

        /// <summary>The legal code the damage was applied to.</summary>
        public string LegalCode { get; }

        /// <summary>
        /// The registry the corrupted code is to be read against. The same as
        /// <see cref="SourceRegistry"/> except for the
        /// <see cref="DeckCodeCorruptionKind.ForeignPool"/> flavours that swap the pool
        /// instead of editing the code.
        /// </summary>
        public CardIndexRegistry Registry { get; }

        /// <summary>The registry <see cref="LegalCode"/> was minted against.</summary>
        public CardIndexRegistry SourceRegistry { get; }

        /// <summary>The legal deck <see cref="LegalCode"/> encodes.</summary>
        public Deck SourceDeck { get; }

        /// <summary>
        /// The deck open in the builder when the import is attempted. Unrelated to
        /// <see cref="SourceDeck"/>, and possibly incomplete — Requirement 3.9 allows that,
        /// and Requirement 3.12 asks for it to survive a failed import untouched.
        /// </summary>
        public Deck EditingDeck { get; }

        /// <summary>What was done to the code, for the counterexample message.</summary>
        public string Description { get; }

        public override string ToString()
        {
            return Corruption + " (" + Description + ") expects " + ExpectedFailure
                + (ExpectedViolation.HasValue ? "/" + ExpectedViolation.Value : string.Empty);
        }
    }
}
