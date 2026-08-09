#nullable enable
using System;
using MyCard.Core.Cards;

namespace MyCard.Core.Match
{
    /// <summary>
    /// A runtime card produced from a <see cref="CardDefinition"/> for one match: a unique
    /// instance ID plus the mutable state the rules act on (current attack, current health,
    /// status attributes, which zone it sits in).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The mutable properties have <c>internal</c> setters: the rules engine and the effect
    /// resolver live in this assembly and mutate them in place, while callers outside it
    /// (AI, client, tests of the read-only view) only ever observe. That keeps
    /// "who may change match state" answerable by assembly boundary rather than by
    /// convention.
    /// </para>
    /// <para>
    /// <see cref="InstanceId"/> and <see cref="ZoneEntrySeq"/> come from counters on the
    /// owning <see cref="GameState"/>, not from <c>Guid.NewGuid</c>: Requirement 4.9 asks a
    /// replay of the same seed and inputs to be equal field for field, which a fresh GUID
    /// per run would break immediately.
    /// </para>
    /// </remarks>
    public sealed class CardInstance
    {
        public int InstanceId { get; }
        public string CardId { get; }
        public PlayerSide Owner { get; }
        public ZoneKind Zone { get; internal set; }

        /// <summary>
        /// A match-global monotonic number stamped each time the instance enters a zone. It
        /// orders trigger resolution when several triggers fire on the same event
        /// (Requirement 7.8) and orders deathrattles by the order minions entered the board
        /// (Requirement 6.10).
        /// </summary>
        public int ZoneEntrySeq { get; internal set; }
        public int CurrentAttack { get; internal set; }

        /// <summary>
        /// Current health. May be 0 or below between a damage step and the death resolution
        /// fixpoint; once that fixpoint completes, no instance on either
        /// board is at or below 0 (Requirement 7.13).
        /// </summary>
        public int CurrentHealth { get; internal set; }
        public int MaxHealth { get; internal set; }

        /// <summary>Attacks made this turn; reset at turn start.</summary>
        public int AttacksThisTurn { get; internal set; }
        public bool CanAttack { get; internal set; }
        public StatusFlags Status { get; internal set; }
        public bool IsCoin { get; }
        public bool IsDead => CurrentHealth <= 0;

        /// <param name="instanceId">
        /// From <see cref="GameState.AllocateInstanceId"/>; must not collide with the
        /// reserved hero IDs.
        /// </param>
        /// <param name="cardId">The <see cref="CardDefinition"/> ID this was created from.</param>
        /// <param name="owner">The side that owns it; ownership never changes.</param>
        /// <param name="zone">The zone it starts in.</param>
        /// <param name="zoneEntrySeq">From <see cref="GameState.AllocateZoneEntrySeq"/>.</param>
        /// <param name="currentAttack">0..99 for a minion or weapon, 0 otherwise.</param>
        /// <param name="currentHealth">
        /// The minion's health. Meaningless for a spell, which carries 0.
        /// </param>
        /// <param name="isCoin">
        /// Whether this is the mana crystal compensation card (Requirement 4.5), which may
        /// not be mulliganed away (Requirement 4.11).
        /// </param>
        public CardInstance(
            int instanceId,
            string cardId,
            PlayerSide owner,
            ZoneKind zone,
            int zoneEntrySeq,
            int currentAttack,
            int currentHealth,
            bool isCoin = false)
        {
            if (instanceId < MatchLimits.FirstCardInstanceId)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(instanceId), instanceId,
                    "A card instance ID starts at " + MatchLimits.FirstCardInstanceId
                        + "; lower values are reserved for heroes.");
            }

            if (!CardLimits.IsCardIdLengthValid(cardId))
            {
                throw new ArgumentException(
                    "Card ID must be " + CardLimits.CardIdMinLength + ".."
                        + CardLimits.CardIdMaxLength + " characters.", nameof(cardId));
            }

            if (!MatchLimits.IsDefinedPlayerSide(owner))
            {
                throw new ArgumentOutOfRangeException(nameof(owner), owner, "Undefined player side.");
            }

            if (!MatchLimits.IsDefinedZoneKind(zone))
            {
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "Undefined zone.");
            }

            if (zoneEntrySeq < MatchLimits.FirstZoneEntrySeq)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(zoneEntrySeq), zoneEntrySeq,
                    "A zone entry sequence starts at " + MatchLimits.FirstZoneEntrySeq + ".");
            }

            if (currentAttack < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentAttack), currentAttack, "Current attack must not be negative.");
            }

            InstanceId = instanceId;
            CardId = cardId;
            Owner = owner;
            Zone = zone;
            ZoneEntrySeq = zoneEntrySeq;
            CurrentAttack = currentAttack;
            CurrentHealth = currentHealth;
            MaxHealth = currentHealth;
            IsCoin = isCoin;
        }

        // Clone用
        private CardInstance(CardInstance source)
        {
            InstanceId = source.InstanceId;
            CardId = source.CardId;
            Owner = source.Owner;
            Zone = source.Zone;
            ZoneEntrySeq = source.ZoneEntrySeq;
            CurrentAttack = source.CurrentAttack;
            CurrentHealth = source.CurrentHealth;
            MaxHealth = source.MaxHealth;
            AttacksThisTurn = source.AttacksThisTurn;
            CanAttack = source.CanAttack;
            Status = source.Status;
            IsCoin = source.IsCoin;
        }

        /// <summary>
        /// 深拷贝
        /// </summary>
        public CardInstance Clone()
        {
            return new CardInstance(this);
        }

        public bool HasStatus(StatusFlags flag)
        {
            return (Status & flag) == flag;
        }

        /// <summary>
        /// 刻意没有重写Equals，因为CardInstance状态是可变的，不应该能被用作哈希表的键
        /// </summary>
        public bool FieldsEqual(CardInstance? other)
        {
            if (ReferenceEquals(this, other))
            {
                return true;
            }

            if (other == null)
            {
                return false;
            }

            return InstanceId == other.InstanceId
                && string.Equals(CardId, other.CardId, StringComparison.Ordinal)
                && Owner == other.Owner
                && Zone == other.Zone
                && ZoneEntrySeq == other.ZoneEntrySeq
                && CurrentAttack == other.CurrentAttack
                && CurrentHealth == other.CurrentHealth
                && MaxHealth == other.MaxHealth
                && AttacksThisTurn == other.AttacksThisTurn
                && CanAttack == other.CanAttack
                && Status == other.Status
                && IsCoin == other.IsCoin;
        }

        public override string ToString()
        {
            return "#" + InstanceId + " " + CardId + " (" + Owner + "/" + Zone + ", "
                + CurrentAttack + "/" + CurrentHealth + ")";
        }
    }
}
