using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Decks;
using MyCard.Core.Rules;

namespace MyCard.Core.Tests.Fakes
{
    /// <summary>
    /// Builds <see cref="MatchSetup"/> fixtures for the opening-state tests (task 5.2).
    /// </summary>
    /// <remarks>
    /// The pool is hand-built rather than loaded from <c>cards.jsonl</c> so that a card data
    /// edit cannot silently change what these tests assert. It carries one hero power per
    /// class, because <see cref="MatchFactory.ResolveHeroPowerCardId"/> requires exactly one.
    /// </remarks>
    internal static class MatchSetups
    {
        public const HeroClass ClassA = HeroClass.Warrior;
        public const HeroClass ClassB = HeroClass.Mage;

        public const string HeroPowerA = "warrior_hero_power_armor_up";
        public const string HeroPowerB = "mage_hero_power_fireblast";

        /// <summary>
        /// A pool with 15 minions and 15 spells per class plus one hero power each, enough for
        /// two 30-card decks of distinct cards.
        /// </summary>
        public static CardPool Pool()
        {
            var cards = new List<CardDefinition>();
            AddClassCards(cards, ClassA, "wa");
            AddClassCards(cards, ClassB, "ma");
            cards.Add(HeroPower(HeroPowerA, ClassA, "hero_power.warrior.armor_up"));
            cards.Add(HeroPower(HeroPowerB, ClassB, "hero_power.mage.fireblast"));
            return new CardPool(cards);
        }

        /// <summary>A 30-card deck of 15 distinct cards at 2 copies each.</summary>
        public static Deck Deck(HeroClass heroClass, string name = "套牌")
        {
            string prefix = heroClass == ClassA ? "wa" : "ma";
            var entries = new List<DeckEntry>();
            for (int i = 0; i < 15; i++)
            {
                entries.Add(new DeckEntry(prefix + "_card_" + i, 2));
            }

            return new Deck(name, heroClass, entries);
        }

        public static MatchSetup Setup(ulong seed = 20240617UL, string matchId = "match-1")
        {
            return new MatchSetup(matchId, seed, Pool(), Deck(ClassA, "A 套牌"), Deck(ClassB, "B 套牌"));
        }

        /// <summary>
        /// 15 cards for <paramref name="heroClass"/>: the even-indexed ones are minions with
        /// distinct stats, the odd ones spells, so a dealt instance's stats identify its card.
        /// </summary>
        private static void AddClassCards(List<CardDefinition> cards, HeroClass heroClass, string prefix)
        {
            for (int i = 0; i < 15; i++)
            {
                string cardId = prefix + "_card_" + i;
                if (i % 2 == 0)
                {
                    cards.Add(new CardDefinition(
                        cardId, "随从 " + cardId, string.Empty, i % 10, CardType.Minion,
                        Rarity.Common, heroClass, string.Empty,
                        baseAttack: i % 8, baseHealth: 1 + (i % 7)));
                }
                else
                {
                    cards.Add(new CardDefinition(
                        cardId, "法术 " + cardId, string.Empty, i % 10, CardType.Spell,
                        Rarity.Common, heroClass, "spell.test." + cardId));
                }
            }
        }

        private static CardDefinition HeroPower(string cardId, HeroClass heroClass, string effectRef)
        {
            return new CardDefinition(
                cardId, "英雄技能", string.Empty, 2, CardType.HeroPower, Rarity.Basic,
                heroClass, effectRef);
        }
    }
}
