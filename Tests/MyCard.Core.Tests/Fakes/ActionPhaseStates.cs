using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Match;
using MyCard.Core.Rng;

namespace MyCard.Core.Tests.Fakes
{
    /// <summary>
    /// Builds action-phase <see cref="GameState"/> fixtures for the validator tests (task 6.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Assembled directly rather than played into through <c>MatchFactory</c> plus a mulligan,
    /// for two reasons. The opening state is decided by a coin flip (Requirement 4.3), so which
    /// side holds which class — and therefore which hero power — would depend on the seed; and
    /// the validator has to be exercised against boards, hands and mana levels that a legal
    /// opening cannot reach in one turn, such as a full board of 7 or a hand holding a card the
    /// player cannot afford. What is under test is a pure judgement over a state, so the state is
    /// stated outright.
    /// </para>
    /// <para>
    /// The pool is purpose-built and small: every card in it exists to make one rule reachable,
    /// and its cost and target rule are in its name. Loading <c>cards.jsonl</c> instead would let
    /// a card data edit silently change what these tests assert.
    /// </para>
    /// </remarks>
    internal static class ActionPhaseStates
    {
        public const HeroClass ClassFirst = HeroClass.Warrior;
        public const HeroClass ClassSecond = HeroClass.Mage;

        /// <summary>A 3 mana 2/3 minion, the default body for board and hand fixtures.</summary>
        public const string MinionCardId = "test_minion_cost3_2_3";

        /// <summary>A 0 mana 1/1 minion, for the tests where cost must not be the blocker.</summary>
        public const string FreeMinionCardId = "test_minion_cost0_1_1";

        /// <summary>A 9 mana minion, for the insufficient mana case (Requirement 5.7).</summary>
        public const string ExpensiveMinionCardId = "test_minion_cost9_5_5";

        /// <summary>A 0 mana spell that takes no target.</summary>
        public const string UntargetedSpellCardId = "test_spell_cost0_untargeted";

        /// <summary>A 1 mana spell that must be aimed at an enemy hero or minion.</summary>
        public const string EnemyTargetSpellCardId = "test_spell_cost1_enemy_any";

        /// <summary>A 1 mana spell that must be aimed at a friendly minion.</summary>
        public const string FriendlyMinionSpellCardId = "test_spell_cost1_friendly_minion";

        /// <summary>The first player's hero power: 2 mana, no target.</summary>
        public const string HeroPowerFirstCardId = "test_hero_power_warrior_untargeted";

        /// <summary>The second player's hero power: 2 mana, aimed at an enemy hero or minion.</summary>
        public const string HeroPowerSecondCardId = "test_hero_power_mage_enemy_any";

        /// <summary>
        /// The turn countdown the fixtures run with. The real value is set by the turn loop
        /// (task 6.3); the validator only compares against whatever the state carries.
        /// </summary>
        public const long TurnDeadlineMs = 75_000L;

        /// <summary>
        /// A state in the action phase: <paramref name="currentTurn"/> to play, both sides at 10
        /// crystals with 10 available, empty boards and hands, and the turn countdown running.
        /// </summary>
        /// <remarks>
        /// Mana starts full on purpose, so that a test which is not about mana cannot be refused
        /// for it; the mana tests lower it explicitly.
        /// </remarks>
        public static GameState Fresh(
            PlayerSide currentTurn = PlayerSide.First, long phaseDeadlineMs = TurnDeadlineMs)
        {
            var first = new PlayerState(
                PlayerSide.First,
                new HeroState(PlayerSide.First, ClassFirst, HeroPowerFirstCardId));
            var second = new PlayerState(
                PlayerSide.Second,
                new HeroState(PlayerSide.Second, ClassSecond, HeroPowerSecondCardId));

            var state = new GameState(
                "match-action", new MatchRandom(20240617UL), first, second,
                new MatchCardCatalog(Pool()));

            state.Phase = MatchPhase.Action;
            state.CurrentTurn = currentTurn;
            state.TurnNumber = 5;
            state.MatchClockMs = 0L;
            state.PhaseDeadlineMs = phaseDeadlineMs;

            for (int s = 0; s < 2; s++)
            {
                PlayerState player = state.PlayerOf(s == 0 ? PlayerSide.First : PlayerSide.Second);
                player.ManaCrystals = MatchLimits.MaxManaCrystals;
                player.AvailableMana = MatchLimits.MaxManaCrystals;
                player.MulliganSubmitted = true;
            }

            return state;
        }

        /// <summary>Puts a card from the fixture pool into <paramref name="side"/>'s hand.</summary>
        public static CardInstance AddToHand(
            GameState state, PlayerSide side, string cardId = MinionCardId)
        {
            CardInstance card = NewInstance(state, side, ZoneKind.Hand, cardId);
            state.PlayerOf(side).Hand.Add(card);
            return card;
        }

        /// <summary>
        /// Puts a minion on <paramref name="side"/>'s board, ready to attack unless told otherwise.
        /// </summary>
        /// <remarks>
        /// <paramref name="canAttack"/> defaults to true and <c>AttacksThisTurn</c> to 0, which is
        /// the state a minion is in at the start of its owner's turn (Requirement 6.5). The
        /// attacker-eligibility tests (Requirement 6.9) set those the other way.
        /// </remarks>
        public static CardInstance AddToBoard(
            GameState state,
            PlayerSide side,
            string cardId = MinionCardId,
            bool canAttack = true,
            bool taunt = false,
            int? attack = null,
            int attacksThisTurn = 0)
        {
            CardInstance card = NewInstance(state, side, ZoneKind.Board, cardId);
            card.CanAttack = canAttack;
            card.AttacksThisTurn = attacksThisTurn;

            if (attack.HasValue)
            {
                card.CurrentAttack = attack.Value;
            }

            if (taunt)
            {
                card.Status |= StatusFlags.Taunt;
            }

            state.PlayerOf(side).Board.Add(card);
            return card;
        }

        /// <summary>Fills <paramref name="side"/>'s board to the 7 minion limit.</summary>
        public static void FillBoard(GameState state, PlayerSide side)
        {
            while (state.PlayerOf(side).Board.Count < MatchLimits.MaxBoardMinions)
            {
                AddToBoard(state, side, FreeMinionCardId);
            }
        }

        /// <summary>
        /// An instance ID no entity in <paramref name="state"/> carries, for the unknown-instance
        /// cases.
        /// </summary>
        public static int UnknownInstanceId(GameState state)
        {
            return state.NextInstanceId + 1_000;
        }

        /// <summary>
        /// The fixture pool: one card per rule the validator has to reach, plus one hero power
        /// per class (the match factory requires exactly one).
        /// </summary>
        public static CardPool Pool()
        {
            var cards = new List<CardDefinition>
            {
                Minion(MinionCardId, manaCost: 3, attack: 2, health: 3),
                Minion(FreeMinionCardId, manaCost: 0, attack: 1, health: 1),
                Minion(ExpensiveMinionCardId, manaCost: 9, attack: 5, health: 5),
                Spell(UntargetedSpellCardId, manaCost: 0, rule: TargetRule.None),
                Spell(
                    EnemyTargetSpellCardId,
                    manaCost: 1,
                    rule: TargetRule.Require(TargetSides.Enemy, TargetKinds.Any)),
                Spell(
                    FriendlyMinionSpellCardId,
                    manaCost: 1,
                    rule: TargetRule.Require(TargetSides.Friendly, TargetKinds.Minion)),
                HeroPower(HeroPowerFirstCardId, ClassFirst, TargetRule.None),
                HeroPower(
                    HeroPowerSecondCardId,
                    ClassSecond,
                    TargetRule.Require(TargetSides.Enemy, TargetKinds.Any)),
            };

            return new CardPool(cards);
        }

        /// <summary>
        /// Mints an instance of <paramref name="cardId"/> with the stats its definition gives it,
        /// so a fixture cannot quietly hold a 2/3 that its card says is a 1/1.
        /// </summary>
        private static CardInstance NewInstance(
            GameState state, PlayerSide side, ZoneKind zone, string cardId)
        {
            CardDefinition definition = state.Catalog.Require(cardId);

            return new CardInstance(
                state.AllocateInstanceId(),
                cardId,
                side,
                zone,
                state.AllocateZoneEntrySeq(),
                definition.BaseAttack ?? 0,
                definition.BaseHealth ?? 0);
        }

        private static CardDefinition Minion(string cardId, int manaCost, int attack, int health)
        {
            return new CardDefinition(
                cardId, "随从 " + cardId, string.Empty, manaCost, CardType.Minion,
                Rarity.Common, HeroClass.Neutral, string.Empty,
                baseAttack: attack, baseHealth: health);
        }

        private static CardDefinition Spell(string cardId, int manaCost, TargetRule rule)
        {
            return new CardDefinition(
                cardId, "法术 " + cardId, string.Empty, manaCost, CardType.Spell,
                Rarity.Common, HeroClass.Neutral, "spell.test." + cardId,
                targetRule: rule);
        }

        private static CardDefinition HeroPower(string cardId, HeroClass heroClass, TargetRule rule)
        {
            return new CardDefinition(
                cardId, "英雄技能 " + cardId, string.Empty, 2, CardType.HeroPower,
                Rarity.Basic, heroClass, "hero_power.test." + cardId, targetRule: rule);
        }
    }
}
