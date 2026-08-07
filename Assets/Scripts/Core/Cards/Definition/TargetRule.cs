using System;
using System.Diagnostics.CodeAnalysis;

namespace MyCard.Core.Cards
{
    /// <summary>Which owner a target may belong to.</summary>
    [Flags]
    public enum TargetSides
    {
        None = 0,
        Friendly = 1 << 0,
        Enemy = 1 << 1,
        Any = Friendly | Enemy,
    }

    /// <summary>Which kind of entity a target may be.</summary>
    [Flags]
    public enum TargetKinds
    {
        None = 0,
        Hero = 1 << 0,
        Minion = 1 << 1,
        Any = Hero | Minion,
    }

    /// <summary>
    /// The rule describing the legal target set of a card, declared by its effect script
    /// and surfaced on <see cref="CardDefinition.TargetRule"/>.
    /// </summary>
    /// <remarks>
    /// This type only states <em>what may be targeted</em>; it deliberately holds no
    /// <c>GameState</c> reference. <c>Target_Selector</c> (task 7.2) turns a rule plus a
    /// state into a concrete instance-ID set, which is then the single source of truth
    /// for the engine's target check (Requirements 7.3, 7.4) and for UI highlighting
    /// (Requirement 14.5) — the two must agree exactly, so neither may reimplement the
    /// rule.
    /// <para>
    /// <see cref="None"/> means the card takes no target. A card whose rule requires a
    /// target but whose legal set turns out empty is still playable: the engine settles
    /// only its untargeted primitives and emits a skipped event (Requirement 7.5).
    /// </para>
    /// </remarks>
    public readonly struct TargetRule : IEquatable<TargetRule>
    {
        /// <summary>A card that takes no target at all.</summary>
        public static readonly TargetRule None = default;

        private readonly bool _requiresTarget;

        private TargetRule(TargetSides sides, TargetKinds kinds, bool requiresTarget)
        {
            Sides = sides;
            Kinds = kinds;
            _requiresTarget = requiresTarget;
        }

        public TargetSides Sides { get; }

        public TargetKinds Kinds { get; }

        public bool RequiresTarget
        {
            get { return _requiresTarget; }
        }

        /// <summary>
        /// 工厂方法
        /// </summary>
        public static TargetRule Require(TargetSides sides, TargetKinds kinds)
        {
            if (sides == TargetSides.None)
            {
                throw new ArgumentException(
                    "A rule that requires a target must allow at least one side.", nameof(sides));
            }

            if (kinds == TargetKinds.None)
            {
                throw new ArgumentException(
                    "A rule that requires a target must allow at least one kind.", nameof(kinds));
            }

            return new TargetRule(sides, kinds, true);
        }

        public bool Admits(TargetSides side, TargetKinds kind)
        {
            if (!_requiresTarget)
            {
                return false;
            }

            return (Sides & side) != TargetSides.None && (Kinds & kind) != TargetKinds.None;
        }

        public bool Equals(TargetRule other)
        {
            return _requiresTarget == other._requiresTarget
                && Sides == other.Sides
                && Kinds == other.Kinds;
        }

        public override bool Equals([AllowNull] object obj)
        {
            return obj is TargetRule other && Equals(other);
        }

        public override int GetHashCode()
        {
            int hash = _requiresTarget ? 1 : 0;
            hash = (hash * 397) ^ (int)Sides;
            hash = (hash * 397) ^ (int)Kinds;
            return hash;
        }

        public static bool operator ==(TargetRule left, TargetRule right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(TargetRule left, TargetRule right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            return _requiresTarget ? Sides + "/" + Kinds : "None";
        }
    }
}
