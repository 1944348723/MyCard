#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Cards;
using MyCard.Core.Match;

namespace MyCard.Core.Effects
{
    /// <summary>
    /// The <see cref="ITargetSelector"/> over the target rules that exist today: a side filter
    /// (friendly, enemy or either) crossed with a kind filter (hero, minion or either).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only entities that are actually in play can be aimed at: the two heroes, and minions on a
    /// board. A card in a hand, in a draw pile or in a graveyard is never a target, which is what
    /// makes "the target left the zone it was chosen in" a real case for the effect resolver to
    /// skip (Requirement 7.6) rather than an impossible one.
    /// </para>
    /// <para>
    /// The enumeration order is fixed and part of the contract: friendly hero, friendly board in
    /// board index order, enemy hero, enemy board in board index order. Requirement 12.7 breaks a
    /// tie between equally scored AI moves by taking the lowest index in the legal action list,
    /// so that list has to be ordered by something stable — an order that varied run to run would
    /// make the AI's choice unreproducible.
    /// </para>
    /// <para>
    /// Task 7.2 replaces this with the selector for the full rule vocabulary. The two-axis rules
    /// below are what <see cref="TargetRule"/> can express today, so this is complete against it
    /// rather than a stand-in that approximates.
    /// </para>
    /// </remarks>
    public sealed class TargetSelector : ITargetSelector
    {
        public static readonly TargetSelector Instance = new TargetSelector();

        private static readonly int[] NoTargets = new int[0];

        /// <inheritdoc/>
        public IReadOnlyList<int> LegalTargets(GameState state, PlayerSide side, TargetRule rule)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (!MatchLimits.IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            if (!rule.RequiresTarget)
            {
                return NoTargets;
            }

            var targets = new List<int>();
            Collect(state, side, rule, TargetSides.Friendly, targets);
            Collect(state, side, rule, TargetSides.Enemy, targets);
            return targets;
        }

        /// <inheritdoc/>
        public bool IsLegalTarget(
            GameState state, PlayerSide side, TargetRule rule, int targetInstanceId)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (!MatchLimits.IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            if (!rule.RequiresTarget)
            {
                return false;
            }

            HeroState? hero = state.FindHero(targetInstanceId);
            if (hero != null)
            {
                return rule.Admits(SideRelativeTo(side, hero.Owner), TargetKinds.Hero);
            }

            CardInstance? card = state.FindInstance(targetInstanceId);

            // Only a minion on a board is in play. Anywhere else it is not a target at all.
            if (card == null || card.Zone != ZoneKind.Board)
            {
                return false;
            }

            return rule.Admits(SideRelativeTo(side, card.Owner), TargetKinds.Minion);
        }

        /// <summary>
        /// Appends the entities on <paramref name="which"/> side of <paramref name="side"/> that
        /// <paramref name="rule"/> admits: the hero first, then the board in index order.
        /// </summary>
        private static void Collect(
            GameState state,
            PlayerSide side,
            TargetRule rule,
            TargetSides which,
            List<int> targets)
        {
            PlayerSide owner = which == TargetSides.Friendly
                ? side
                : MatchLimits.Opponent(side);
            PlayerState player = state.PlayerOf(owner);

            if (rule.Admits(which, TargetKinds.Hero))
            {
                targets.Add(player.Hero.InstanceId);
            }

            if (!rule.Admits(which, TargetKinds.Minion))
            {
                return;
            }

            List<CardInstance> board = player.Board;
            for (int i = 0; i < board.Count; i++)
            {
                targets.Add(board[i].InstanceId);
            }
        }

        /// <summary>
        /// Whether <paramref name="owner"/> is <paramref name="side"/>'s own or the opponent's.
        /// </summary>
        private static TargetSides SideRelativeTo(PlayerSide side, PlayerSide owner)
        {
            return owner == side ? TargetSides.Friendly : TargetSides.Enemy;
        }
    }
}
