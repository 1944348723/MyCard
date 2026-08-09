#nullable enable
using System;
using MyCard.Core.Cards;

namespace MyCard.Core.Match
{
    public sealed class HeroState
    {
        public int InstanceId { get; }
        public PlayerSide Owner { get; }
        public HeroClass Class { get; }
        public string HeroPowerCardId { get; }
        public int CurrentHealth { get; internal set; }
        public int MaxHealth { get; internal set; }
        public int Armor { get; internal set; }
        public bool IsDown => CurrentHealth <= 0;

        public HeroState(
            PlayerSide owner,
            HeroClass heroClass,
            string heroPowerCardId,
            int maxHealth = MatchLimits.HeroStartingHealth)
        {
            if (!MatchLimits.IsDefinedPlayerSide(owner))
            {
                throw new ArgumentOutOfRangeException(nameof(owner), owner, "Undefined player side.");
            }

            if (!CardLimits.IsDefinedHeroClass(heroClass))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(heroClass), heroClass, "Undefined hero class.");
            }

            if (!CardLimits.IsCardIdLengthValid(heroPowerCardId))
            {
                throw new ArgumentException(
                    "Hero power card ID must be " + CardLimits.CardIdMinLength + ".."
                        + CardLimits.CardIdMaxLength + " characters.", nameof(heroPowerCardId));
            }

            if (maxHealth <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxHealth), maxHealth, "Max health must be greater than zero.");
            }

            InstanceId = MatchLimits.HeroInstanceIdOf(owner);
            Owner = owner;
            Class = heroClass;
            HeroPowerCardId = heroPowerCardId;
            MaxHealth = maxHealth;
            CurrentHealth = maxHealth;
            Armor = 0;
        }

        // Clone用
        private HeroState(HeroState source)
        {
            InstanceId = source.InstanceId;
            Owner = source.Owner;
            Class = source.Class;
            HeroPowerCardId = source.HeroPowerCardId;
            CurrentHealth = source.CurrentHealth;
            MaxHealth = source.MaxHealth;
            Armor = source.Armor;
        }


        /// <summary>深拷贝</summary>
        public HeroState Clone()
        {
            return new HeroState(this);
        }

        public bool FieldsEqual(HeroState? other)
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
                && Owner == other.Owner
                && Class == other.Class
                && string.Equals(HeroPowerCardId, other.HeroPowerCardId, StringComparison.Ordinal)
                && CurrentHealth == other.CurrentHealth
                && MaxHealth == other.MaxHealth
                && Armor == other.Armor;
        }

        public override string ToString()
        {
            return Owner + " hero (" + Class + ", " + CurrentHealth + "/" + MaxHealth
                + ", armor " + Armor + ")";
        }
    }
}
