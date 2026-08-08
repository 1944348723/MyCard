using System;
using System.Collections.Generic;
using System.Linq;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using Xunit;

namespace MyCard.Core.Tests.Examples
{
    /// <summary>
    /// Unit tests for <see cref="DeckCodeCodec"/> (task 3.2).
    /// </summary>
    /// <remarks>
    /// These pin the round trip of Requirement 3.11, the shape promised by Requirement 3.10
    /// (visible ASCII, ≤ 256 characters), and one example of every failure category of
    /// Requirement 3.12. The categories are asserted individually because the import surface
    /// branches on them, and because a corruption that could plausibly report two categories
    /// must report the declared one — a code from a foreign pool has to say PoolMismatch
    /// rather than UnknownCardOrdinal.
    /// </remarks>
    public class DeckCodeCodecTests
    {
        private const HeroClass DeckClass = HeroClass.Mage;

        private static CardDefinition Card(
            string cardId,
            int manaCost = 1,
            Rarity rarity = Rarity.Common,
            HeroClass heroClass = HeroClass.Neutral)
        {
            return new CardDefinition(
                cardId, "名称", string.Empty, manaCost, CardType.Minion, rarity, heroClass,
                string.Empty, baseAttack: 1, baseHealth: 1);
        }

        /// <summary>c00..c19 plus a Legendary: enough for a 30-card deck of 15 entries.</summary>
        private static CardPool BuildPool()
        {
            var cards = new List<CardDefinition>();
            for (int i = 0; i < 20; i++)
            {
                cards.Add(Card("c" + i.ToString("00"), manaCost: i % 9, heroClass: DeckClass));
            }

            cards.Add(Card("legend", rarity: Rarity.Legendary, heroClass: DeckClass));
            return new CardPool(cards);
        }

        private static CardIndexRegistry Registry()
        {
            return BuildPool().IndexRegistry;
        }

        /// <summary>15 entries x 2 copies = 30 cards.</summary>
        private static Deck LegalDeck(string name = "套牌")
        {
            return new Deck(
                name, DeckClass,
                Enumerable.Range(0, 15).Select(i => new DeckEntry("c" + i.ToString("00"), 2)));
        }

        private static string Encode(Deck deck, CardIndexRegistry? registry = null)
        {
            return DeckCodeCodec.Instance.Encode(deck, registry ?? Registry());
        }

        private static DeckCodeResult Decode(string code, CardIndexRegistry? registry = null)
        {
            return DeckCodeCodec.Instance.Decode(code, registry ?? Registry());
        }

        /// <summary>
        /// Rebuilds a code from a body edited in place, so a test can corrupt one field
        /// without disturbing the rest of the layout.
        /// </summary>
        private static string ReEncode(byte[] body)
        {
            return Convert.ToBase64String(body)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static byte[] BodyOf(string code)
        {
            string padded = code.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - (padded.Length % 4)) % 4);
            return Convert.FromBase64String(padded);
        }

        [Fact]
        public void Round_Trip_Preserves_Class_And_Entries()
        {
            Deck deck = LegalDeck();
            DeckCodeResult result = Decode(Encode(deck));

            Assert.True(result.Success);
            Assert.Equal(DeckClass, result.Deck!.Class);
            Assert.Equal(deck.TotalCopies, result.Deck.TotalCopies);
            Assert.Equal(
                deck.Entries.OrderBy(e => e.CardId, StringComparer.Ordinal).ToArray(),
                result.Deck.Entries.OrderBy(e => e.CardId, StringComparer.Ordinal).ToArray());
        }

        [Fact]
        public void Round_Trip_Is_Insensitive_To_Entry_Order()
        {
            Deck ascending = LegalDeck();
            Deck shuffled = ascending.WithEntries(ascending.Entries.Reverse());

            // Entries are sorted by ordinal before encoding, so player-facing order cannot
            // change the code — one deck, one code.
            Assert.Equal(Encode(ascending), Encode(shuffled));
        }

        [Fact]
        public void Round_Trip_Preserves_Single_Copy_Legendary()
        {
            var entries = Enumerable.Range(0, 14)
                .Select(i => new DeckEntry("c" + i.ToString("00"), 2))
                .Append(new DeckEntry("legend", 1))
                .Append(new DeckEntry("c14", 1))
                .ToArray();
            var deck = new Deck("套牌", DeckClass, entries);

            DeckCodeResult result = Decode(Encode(deck));

            Assert.True(result.Success);
            Assert.Equal(1, result.Deck!.CopiesOf("legend"));
            Assert.Equal(30, result.Deck.TotalCopies);
        }

        [Fact]
        public void Encoded_Code_Is_Visible_Ascii_Within_The_Length_Limit()
        {
            // The worst case for the format is 30 single-copy entries, spread to the ends of
            // the pool so the deltas are as large as the pool allows.
            var entries = Enumerable.Range(0, 15)
                .Select(i => new DeckEntry("c" + i.ToString("00"), 2))
                .ToArray();
            string code = Encode(new Deck("套牌", DeckClass, entries));

            Assert.InRange(code.Length, 1, DeckCodeFormat.MaxCodeLength);
            Assert.All(code, c => Assert.True(DeckCodeFormat.IsVisibleAscii(c), "'" + c + "'"));
        }

        [Fact]
        public void Decode_Names_The_Deck_And_Accepts_A_Caller_Supplied_Name()
        {
            string code = Encode(LegalDeck());

            Assert.Equal(DeckCodeCodec.DefaultDeckName, Decode(code).Deck!.Name);
            Assert.Equal(
                "我的套牌",
                DeckCodeCodec.Instance.Decode(code, Registry(), "我的套牌").Deck!.Name);
        }

        [Fact]
        public void Decode_Rejects_A_Code_Over_The_Length_Limit()
        {
            string code = Encode(LegalDeck())
                .PadRight(DeckCodeFormat.MaxCodeLength + 1, 'A');

            Assert.Equal(DeckCodeFailureKind.TooLong, Decode(code).Failure);
        }

        [Theory]
        [InlineData(' ')]
        [InlineData('\t')]
        [InlineData('\n')]
        [InlineData('中')]
        [InlineData('\u007F')]
        public void Decode_Rejects_A_Code_Holding_A_Non_Visible_Ascii_Character(char injected)
        {
            string code = Encode(LegalDeck()) + injected;

            Assert.Equal(DeckCodeFailureKind.NonAsciiChar, Decode(code).Failure);
        }

        [Theory]
        [InlineData("!!!!")]        // visible ASCII, outside the Base64Url alphabet
        [InlineData("AAAA+")]       // '+' belongs to standard Base64, not Base64Url
        [InlineData("AAAA/")]
        [InlineData("A")]           // no group of 6-bit units leaves one character over
        [InlineData("")]            // decodes to no bytes at all, so there is no version byte
        public void Decode_Rejects_A_Code_That_Is_Not_Well_Formed_Base64Url(string code)
        {
            Assert.Equal(DeckCodeFailureKind.BadBase64, Decode(code).Failure);
        }

        [Fact]
        public void Decode_Rejects_A_Truncated_Body()
        {
            byte[] body = BodyOf(Encode(LegalDeck()));
            string truncated = ReEncode(body.Take(body.Length - 1).ToArray());

            Assert.Equal(DeckCodeFailureKind.BadBase64, Decode(truncated).Failure);
        }

        [Fact]
        public void Decode_Rejects_Trailing_Bytes_Past_The_Last_Entry()
        {
            byte[] body = BodyOf(Encode(LegalDeck()));
            string extended = ReEncode(body.Append((byte)0x00).ToArray());

            Assert.Equal(DeckCodeFailureKind.BadBase64, Decode(extended).Failure);
        }

        [Fact]
        public void Decode_Rejects_An_Unknown_Version()
        {
            byte[] body = BodyOf(Encode(LegalDeck()));
            body[0] = DeckCodeFormat.Version + 1;

            Assert.Equal(DeckCodeFailureKind.BadVersion, Decode(ReEncode(body)).Failure);
        }

        [Fact]
        public void Decode_Rejects_An_Unrecognisable_Hero_Class()
        {
            byte[] body = BodyOf(Encode(LegalDeck()));
            body[1] = 0x7F;   // a one-byte varint well past the last defined HeroClass

            Assert.Equal(DeckCodeFailureKind.UnknownHeroClass, Decode(ReEncode(body)).Failure);
        }

        [Fact]
        public void Decode_Rejects_A_Code_Minted_Against_Another_Pool()
        {
            string code = Encode(LegalDeck());

            // A pool one card larger has a different fingerprint. Its ordinals would still
            // resolve, so this is exactly the case the fingerprint exists to catch.
            CardPool otherPool = new CardPool(
                BuildPool().Cards.Append(Card("zz_extra", heroClass: DeckClass)));

            Assert.Equal(
                DeckCodeFailureKind.PoolMismatch,
                Decode(code, otherPool.IndexRegistry).Failure);
        }

        [Fact]
        public void Decode_Rejects_An_Ordinal_Outside_The_Pool()
        {
            CardIndexRegistry registry = Registry();
            byte[] body = BodyOf(Encode(LegalDeck(), registry));

            // The first entry's delta is its absolute ordinal; pushing it past the pool
            // leaves the fingerprint intact, so the ordinal itself is what fails.
            int firstDeltaIndex = 1 + 1 + DeckCodeFormat.FingerprintByteCount + 1;
            body[firstDeltaIndex] = (byte)registry.Count;

            Assert.Equal(
                DeckCodeFailureKind.UnknownCardOrdinal, Decode(ReEncode(body), registry).Failure);
        }

        [Fact]
        public void Decode_Rejects_A_Deck_Whose_Copies_Do_Not_Sum_To_Thirty()
        {
            // 14 entries x 2 copies = 28, structurally fine but incomplete: Requirement 3.12
            // refuses it on import even though Requirement 3.9 lets it be saved.
            var deck = new Deck(
                "套牌", DeckClass,
                Enumerable.Range(0, 14).Select(i => new DeckEntry("c" + i.ToString("00"), 2)));

            DeckCodeResult result = Decode(Encode(deck));

            Assert.Equal(DeckCodeFailureKind.ViolatesDeckRules, result.Failure);
            Assert.True(result.HasViolation(DeckViolationKind.TotalCount));
            Assert.Null(result.Deck);
        }

        [Fact]
        public void Decode_Rejects_A_Card_Held_In_Three_Copies()
        {
            CardIndexRegistry registry = Registry();
            byte[] body = BodyOf(Encode(LegalDeck(), registry));

            // The copies field of the first entry, raised to 3: unrepresentable in a
            // DeckEntry, so it can only arrive through a hand-edited code.
            int firstCopiesIndex = 1 + 1 + DeckCodeFormat.FingerprintByteCount + 1 + 1;
            body[firstCopiesIndex] = 3;

            DeckCodeResult result = Decode(ReEncode(body), registry);

            Assert.Equal(DeckCodeFailureKind.ViolatesDeckRules, result.Failure);
            Assert.True(result.HasViolation(DeckViolationKind.DuplicateOrCopies));
        }

        [Fact]
        public void Decode_Rejects_A_Legendary_Held_Twice()
        {
            var entries = Enumerable.Range(0, 14)
                .Select(i => new DeckEntry("c" + i.ToString("00"), 2))
                .Append(new DeckEntry("legend", 2))
                .ToArray();

            DeckCodeResult result = Decode(Encode(new Deck("套牌", DeckClass, entries)));

            Assert.Equal(DeckCodeFailureKind.ViolatesDeckRules, result.Failure);
            Assert.True(result.HasViolation(DeckViolationKind.LegendaryLimit));
        }

        [Fact]
        public void Decode_Rejects_A_Repeated_Card()
        {
            CardIndexRegistry registry = Registry();

            // Two entries naming one card: a zero delta on the second. Deck permits it, the
            // validator calls it DuplicateOrCopies, and so must the codec.
            var entries = Enumerable.Range(0, 14)
                .Select(i => new DeckEntry("c" + i.ToString("00"), 2))
                .Append(new DeckEntry("c00", 1))
                .Append(new DeckEntry("c01", 1))
                .ToArray();

            DeckCodeResult result = Decode(Encode(new Deck("套牌", DeckClass, entries), registry));

            Assert.Equal(DeckCodeFailureKind.ViolatesDeckRules, result.Failure);
            Assert.True(result.HasViolation(DeckViolationKind.DuplicateOrCopies));
        }

        [Fact]
        public void Decode_Reports_Pool_Mismatch_Before_Unknown_Ordinal()
        {
            // A deck encoded against the larger pool, read back against the smaller one: the
            // last ordinal genuinely does not exist there. The fingerprint is checked first,
            // so the player is told the pools differ rather than sent hunting for a card.
            CardPool bigPool = new CardPool(
                BuildPool().Cards.Append(Card("zz_extra", heroClass: DeckClass)));
            var entries = Enumerable.Range(0, 14)
                .Select(i => new DeckEntry("c" + i.ToString("00"), 2))
                .Append(new DeckEntry("zz_extra", 2))
                .ToArray();

            string code = Encode(new Deck("套牌", DeckClass, entries), bigPool.IndexRegistry);

            Assert.Equal(DeckCodeFailureKind.PoolMismatch, Decode(code).Failure);
        }

        [Fact]
        public void Encode_Refuses_A_Deck_Naming_A_Card_Outside_The_Pool()
        {
            var deck = new Deck("套牌", DeckClass, new[] { new DeckEntry("absent", 2) });

            Assert.Throws<ArgumentException>(() => Encode(deck));
        }

        [Fact]
        public void Codec_Refuses_Null_Arguments()
        {
            CardIndexRegistry registry = Registry();

            Assert.Throws<ArgumentNullException>(() => Encode(null!, registry));
            Assert.Throws<ArgumentNullException>(
                () => DeckCodeCodec.Instance.Encode(LegalDeck(), null!));
            Assert.Throws<ArgumentNullException>(() => Decode(null!, registry));
            Assert.Throws<ArgumentNullException>(
                () => DeckCodeCodec.Instance.Decode("AA", null!));
        }

        [Fact]
        public void Decode_Refuses_An_Unusable_Deck_Name()
        {
            string code = Encode(LegalDeck());

            Assert.Throws<ArgumentException>(
                () => DeckCodeCodec.Instance.Decode(code, Registry(), "   "));
            Assert.Throws<ArgumentException>(
                () => DeckCodeCodec.Instance.Decode(
                    code, Registry(), new string('x', DeckLimits.NameMaxLength + 1)));
        }
    }
}
