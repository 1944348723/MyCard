#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Match
{
    /// <summary>
    /// Everything one side of a match owns: its hero, its mana, its four zones and the
    /// per-side counters the turn loop resets.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The zones are exposed as mutable <see cref="List{T}"/>s rather than read-only views
    /// because index order carries meaning the engine edits directly: board index is the
    /// left-to-right layout a minion is inserted into (Requirement 6.1), and draw pile index
    /// 0 is the top of the deck (Requirement 5.3). Mutation stays inside this assembly by
    /// convention here; <see cref="StateInvariants"/> is the backstop that catches a zone
    /// edit which broke Requirement 7.13.
    /// </para>
    /// <para>
    /// <see cref="AvailableMana"/> and <see cref="BonusMana"/> are separate so that
    /// "available mana never exceeds the crystal cap" (Requirement 7.13) survives the mana
    /// crystal compensation card: the Coin adds to <see cref="BonusMana"/>, payment draws
    /// from bonus first, and turn end clears both (Requirement 5.13). Folding the Coin into
    /// <see cref="AvailableMana"/> would put an 11th point into a 10-crystal budget and make
    /// the invariant unstateable.
    /// </para>
    /// </remarks>
    public sealed class PlayerState
    {
        public PlayerSide Side { get; }
        public HeroState Hero { get; }

        /// <summary>The crystal cap, 0..10.</summary>
        public int ManaCrystals { get; internal set; }
        public int AvailableMana { get; internal set; }

        /// <summary>
        /// Temporary mana from the Coin, outside the crystal budget.
        /// Spent before <see cref="AvailableMana"/> and cleared at turn end.
        /// </summary>
        public int BonusMana { get; internal set; }

        /// <summary>
        /// How many times this side has gone to fatigue(疲劳); the next fatigue hit equals the
        /// incremented value.
        /// </summary>
        public int FatigueCount { get; internal set; }
        public int HeroPowerUsesThisTurn { get; internal set; }
        public bool MulliganSubmitted { get; internal set; }
        public bool IsDisconnected { get; internal set; }

        public List<CardInstance> Hand => _hand;
        public List<CardInstance> Board => _board;
        public List<CardInstance> DrawPile => _drawPile;
        public List<CardInstance> Graveyard => _graveyard;

        public int SpendableMana => AvailableMana + BonusMana;

        private readonly List<CardInstance> _hand;
        private readonly List<CardInstance> _board;
        private readonly List<CardInstance> _drawPile;
        private readonly List<CardInstance> _graveyard;

        /// <param name="side">Which side this is; must match <paramref name="hero"/>'s owner.</param>
        /// <param name="hero">The hero, already constructed at full health.</param>
        public PlayerState(PlayerSide side, HeroState hero)
        {
            if (!MatchLimits.IsDefinedPlayerSide(side))
            {
                throw new ArgumentOutOfRangeException(nameof(side), side, "Undefined player side.");
            }

            if (hero == null)
            {
                throw new ArgumentNullException(nameof(hero));
            }

            if (hero.Owner != side)
            {
                throw new ArgumentException(
                    "The hero belongs to " + hero.Owner + " but was given to " + side + ".",
                    nameof(hero));
            }

            Side = side;
            Hero = hero;
            _hand = new List<CardInstance>();
            _board = new List<CardInstance>();
            _drawPile = new List<CardInstance>();
            _graveyard = new List<CardInstance>();
        }

        // Clone用
        private PlayerState(PlayerState source)
        {
            Side = source.Side;
            Hero = source.Hero.Clone();
            ManaCrystals = source.ManaCrystals;
            AvailableMana = source.AvailableMana;
            BonusMana = source.BonusMana;
            FatigueCount = source.FatigueCount;
            HeroPowerUsesThisTurn = source.HeroPowerUsesThisTurn;
            MulliganSubmitted = source.MulliganSubmitted;
            IsDisconnected = source.IsDisconnected;
            _hand = CloneZone(source._hand);
            _board = CloneZone(source._board);
            _drawPile = CloneZone(source._drawPile);
            _graveyard = CloneZone(source._graveyard);
        }

        public List<CardInstance> ZoneList(ZoneKind zone)
        {
            switch (zone)
            {
                case ZoneKind.Hand:
                    return _hand;
                case ZoneKind.Board:
                    return _board;
                case ZoneKind.DrawPile:
                    return _drawPile;
                case ZoneKind.Graveyard:
                    return _graveyard;
                default:
                    throw new ArgumentOutOfRangeException(nameof(zone), zone, "Undefined zone.");
            }
        }

        public CardInstance? FindInstance(int instanceId)
        {
            for (int z = 0; z < MatchLimits.AllZones.Length; z++)
            {
                List<CardInstance> zone = ZoneList(MatchLimits.AllZones[z]);
                for (int i = 0; i < zone.Count; i++)
                {
                    CardInstance card = zone[i];
                    if (card != null && card.InstanceId == instanceId)
                    {
                        return card;
                    }
                }
            }

            return null;
        }

        /// <summary>Deep copy: the hero and every card in every zone are copied too.</summary>
        public PlayerState Clone()
        {
            return new PlayerState(this);
        }

        public bool FieldsEqual(PlayerState? other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            if (other == null)
            {
                return false;
            }

            if (Side != other.Side
                || ManaCrystals != other.ManaCrystals
                || AvailableMana != other.AvailableMana
                || BonusMana != other.BonusMana
                || FatigueCount != other.FatigueCount
                || HeroPowerUsesThisTurn != other.HeroPowerUsesThisTurn
                || MulliganSubmitted != other.MulliganSubmitted
                || IsDisconnected != other.IsDisconnected)
            {
                return false;
            }

            if (!Hero.FieldsEqual(other.Hero))
            {
                return false;
            }

            for (int z = 0; z < MatchLimits.AllZones.Length; z++)
            {
                ZoneKind zone = MatchLimits.AllZones[z];
                if (!ZonesEqual(ZoneList(zone), other.ZoneList(zone)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Compares two zones by content and order; order is rules-significant.</summary>
        private static bool ZonesEqual(List<CardInstance> left, List<CardInstance> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            for (int i = 0; i < left.Count; i++)
            {
                CardInstance a = left[i];
                CardInstance b = right[i];
                if (a == null || b == null)
                {
                    if (!ReferenceEquals(a, b))
                    {
                        return false;
                    }

                    continue;
                }

                if (!a.FieldsEqual(b))
                {
                    return false;
                }
            }

            return true;
        }

        private static List<CardInstance> CloneZone(List<CardInstance> source)
        {
            var copy = new List<CardInstance>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                CardInstance card = source[i];
                copy.Add(card == null ? null! : card.Clone());
            }

            return copy;
        }

        public override string ToString()
        {
            return Side + " (mana " + AvailableMana + "+" + BonusMana + "/" + ManaCrystals
                + ", hand " + _hand.Count + ", board " + _board.Count
                + ", deck " + _drawPile.Count + ")";
        }
    }
}
