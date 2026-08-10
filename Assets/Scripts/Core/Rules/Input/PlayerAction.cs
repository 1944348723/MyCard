#nullable enable
using System;
using System.Collections.Generic;
using MyCard.Core.Match;

namespace MyCard.Core.Rules
{
    public sealed class PlayerAction
    {
        /// <summary>The empty selection, shared by every action that carries no mulligan list.</summary>
        private static readonly int[] NoInstanceIds = new int[0];

        public ActionKind Kind { get; }
        public PlayerSide Side { get; }

        /// <summary>
        /// The submitter's own monotonic sequence number, used by the host to deduplicate a
        /// resubmission of the same action and recorded in the match log
        /// </summary>
        public int ActionSeq { get; }

        /// <summary>The card being played, or the attacking minion.</summary>
        public int? SourceInstanceId { get; }
        public int? TargetInstanceId { get; }

        /// <summary>Where a minion is inserted into the board, left to right.</summary>
        public int? BoardIndex { get; }

        /// <summary>
        /// The cards a <see cref="ActionKind.SubmitMulligan"/> asks to replace.
        /// Empty for every other kind, and never null.
        /// </summary>
        public IReadOnlyList<int> MulliganInstanceIds { get; }

        public PlayerAction(
            ActionKind kind,
            PlayerSide side,
            int actionSeq,
            int? sourceInstanceId = null,
            int? targetInstanceId = null,
            int? boardIndex = null,
            IReadOnlyList<int>? mulliganInstanceIds = null)
        {
            if (!MatchLimits.IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            Kind = kind;
            Side = side;
            ActionSeq = actionSeq;
            SourceInstanceId = sourceInstanceId;
            TargetInstanceId = targetInstanceId;
            BoardIndex = boardIndex;
            MulliganInstanceIds = mulliganInstanceIds ?? NoInstanceIds;
        }

        // 会复制传入的instanceIds
        public static PlayerAction SubmitMulligan(
            PlayerSide side, int actionSeq, IReadOnlyList<int>? instanceIds)
        {
            int[] copy;
            if (instanceIds == null || instanceIds.Count == 0)
            {
                copy = NoInstanceIds;
            }
            else
            {
                copy = new int[instanceIds.Count];
                for (int i = 0; i < instanceIds.Count; i++)
                {
                    copy[i] = instanceIds[i];
                }
            }

            return new PlayerAction(
                ActionKind.SubmitMulligan, side, actionSeq, mulliganInstanceIds: copy);
        }

        public static PlayerAction SubmitMulligan(
            PlayerSide side, int actionSeq, params int[] instanceIds)
        {
            return SubmitMulligan(side, actionSeq, (IReadOnlyList<int>?)instanceIds);
        }

        public static PlayerAction Concede(PlayerSide side, int actionSeq)
        {
            return new PlayerAction(ActionKind.Concede, side, actionSeq);
        }

        public override string ToString()
        {
            if (Kind == ActionKind.SubmitMulligan)
            {
                return Kind + " by " + Side + " #" + ActionSeq + " ("
                    + MulliganInstanceIds.Count + " cards)";
            }

            return Kind + " by " + Side + " #" + ActionSeq;
        }
    }
}
