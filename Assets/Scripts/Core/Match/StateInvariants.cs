#nullable enable
using System;
using System.Collections.Generic;

namespace MyCard.Core.Match
{
    /// <summary>The kind of invariant a <see cref="GameState"/> was found to break.</summary>
    public enum InvariantViolationKind
    {
        /// <summary>A side's board holds more than 7 minions.</summary>
        BoardOverflow,

        /// <summary>A side's hand holds more than 10 cards (Requirement 7.13).</summary>
        HandOverflow,

        /// <summary>Available mana exceeds the side's crystal cap (Requirement 7.13).</summary>
        AvailableManaExceedsCrystals,

        /// <summary>A zone list holds a null entry, so a card is unaccounted for.</summary>
        NullInstance,

        /// <summary>One instance ID appears in more than one place (Requirement 7.13).</summary>
        DuplicateInstanceId,

        /// <summary>
        /// A card's <see cref="CardInstance.Zone"/> disagrees with the zone list it is in, so
        /// it is not consistently in exactly one zone (Requirement 7.13).
        /// </summary>
        ZoneMismatch,

        /// <summary>A card sits in a zone belonging to a side other than its owner.</summary>
        OwnerMismatch,

        /// <summary>A minion on the board is at 0 health or below (Requirement 7.13).</summary>
        DeadMinionOnBoard
    }

    /// <summary>One broken invariant, with enough detail to point at the offending card.</summary>
    public readonly struct InvariantViolation
    {
        /// <summary>Used where a violation is about a side rather than one card.</summary>
        public const int NoInstanceId = -1;

        public InvariantViolation(
            InvariantViolationKind kind, PlayerSide side, int instanceId, string description)
        {
            Kind = kind;
            Side = side;
            InstanceId = instanceId;
            Description = description;
        }

        public InvariantViolationKind Kind { get; }

        public PlayerSide Side { get; }

        /// <summary>
        /// The offending card's instance ID, or <see cref="NoInstanceId"/> for a
        /// side-level violation.
        /// </summary>
        public int InstanceId { get; }

        public string Description { get; }

        public override string ToString()
        {
            return Kind + " (" + Side + "): " + Description;
        }
    }

    /// <summary>
    /// Checks the invariants Requirement 7.13 requires of every <c>Game_State</c> the engine
    /// hands out: each side's board holds at most 7 minions, each side's hand at most 10
    /// cards, available mana never exceeds the crystal cap, every card instance is in exactly
    /// one of the four zones, and no minion sits on a board at 0 health or below.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Check"/> is the assertion the engine runs at the end of <c>Apply</c>, after
    /// effect resolution, the death fixpoint and the outcome judgement — the last point
    /// before the state becomes observable. <see cref="Collect"/> answers "which invariant
    /// broke", which is what makes a property-test failure diagnosable instead of just
    /// "false".
    /// </para>
    /// <para>
    /// Note on the health rule: it is checked on the <em>boards</em> only, not on all four
    /// zones, even though Requirement 7.13 words it as "no Card_Instance with current health
    /// at or below 0". Checking every zone would be wrong in two ways. A dead minion legally
    /// comes to rest in the graveyard still holding the health that killed it — that is
    /// exactly where the death resolution fixpoint of Requirement 7.12 puts it — so a
    /// graveyard full of 0-health corpses is the expected steady state, not a fault. And a
    /// spell or hero power instance carries no meaningful health at all: it has no health
    /// field of its own in the card data (Requirement 1.2 gives base health to minions only),
    /// so it sits at 0 in hand and in the draw pile from the moment it is created. Read
    /// literally over all zones the invariant would be unsatisfiable from the opening hand
    /// onward. The board is the only zone where "still alive" is a real claim, and it is the
    /// zone the requirement is protecting: nothing the opponent can be asked to attack or
    /// target should already be dead.
    /// </para>
    /// </remarks>
    public static class StateInvariants
    {
        /// <summary>
        /// Whether <paramref name="state"/> satisfies every invariant of Requirement 7.13.
        /// Stops at the first violation and allocates nothing, so it is cheap enough to
        /// assert on every accepted action.
        /// </summary>
        public static bool Check(GameState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return Inspect(state, null);
        }

        /// <summary>
        /// Every invariant <paramref name="state"/> breaks, in a stable order. Empty exactly
        /// when <see cref="Check"/> returns true.
        /// </summary>
        public static IReadOnlyList<InvariantViolation> Collect(GameState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var violations = new List<InvariantViolation>();
            Inspect(state, violations);
            return violations;
        }

        /// <summary>
        /// Runs every check. With <paramref name="violations"/> null this returns at the first
        /// failure; otherwise it collects them all and returns whether the state was clean.
        /// One body serves both so the predicate and the report cannot disagree.
        /// </summary>
        private static bool Inspect(GameState state, List<InvariantViolation>? violations)
        {
            bool clean = true;

            // Instance IDs are checked across both sides at once: "exactly one zone" is a
            // claim about the whole state, not about one player's zones.
            var seenInstanceIds = new Dictionary<int, PlayerSide>();

            for (int s = 0; s < 2; s++)
            {
                PlayerSide side = s == 0 ? PlayerSide.First : PlayerSide.Second;
                PlayerState player = state.PlayerOf(side);

                if (player.Board.Count > MatchLimits.MaxBoardMinions)
                {
                    if (!Report(
                        violations,
                        InvariantViolationKind.BoardOverflow,
                        side,
                        InvariantViolation.NoInstanceId,
                        "Board holds " + player.Board.Count + " minions, the limit is "
                            + MatchLimits.MaxBoardMinions + "."))
                    {
                        return false;
                    }

                    clean = false;
                }

                if (player.Hand.Count > MatchLimits.MaxHandCards)
                {
                    if (!Report(
                        violations,
                        InvariantViolationKind.HandOverflow,
                        side,
                        InvariantViolation.NoInstanceId,
                        "Hand holds " + player.Hand.Count + " cards, the limit is "
                            + MatchLimits.MaxHandCards + "."))
                    {
                        return false;
                    }

                    clean = false;
                }

                // BonusMana is excluded on purpose: the Coin's mana lives outside the crystal
                // budget, which is the whole reason the two fields are separate.
                if (player.AvailableMana > player.ManaCrystals)
                {
                    if (!Report(
                        violations,
                        InvariantViolationKind.AvailableManaExceedsCrystals,
                        side,
                        InvariantViolation.NoInstanceId,
                        "Available mana " + player.AvailableMana + " exceeds "
                            + player.ManaCrystals + " crystals."))
                    {
                        return false;
                    }

                    clean = false;
                }

                for (int z = 0; z < MatchLimits.AllZones.Length; z++)
                {
                    ZoneKind zone = MatchLimits.AllZones[z];
                    List<CardInstance> cards = player.ZoneList(zone);

                    for (int i = 0; i < cards.Count; i++)
                    {
                        CardInstance card = cards[i];

                        if (card == null)
                        {
                            if (!Report(
                                violations,
                                InvariantViolationKind.NullInstance,
                                side,
                                InvariantViolation.NoInstanceId,
                                "Zone " + zone + " holds a null entry at index " + i + "."))
                            {
                                return false;
                            }

                            clean = false;
                            continue;
                        }

                        if (seenInstanceIds.TryGetValue(card.InstanceId, out PlayerSide firstSeenOn))
                        {
                            if (!Report(
                                violations,
                                InvariantViolationKind.DuplicateInstanceId,
                                side,
                                card.InstanceId,
                                "Instance " + card.InstanceId + " appears again in " + zone
                                    + "; already seen on " + firstSeenOn + "."))
                            {
                                return false;
                            }

                            clean = false;
                        }
                        else
                        {
                            seenInstanceIds.Add(card.InstanceId, side);
                        }

                        if (card.Zone != zone)
                        {
                            if (!Report(
                                violations,
                                InvariantViolationKind.ZoneMismatch,
                                side,
                                card.InstanceId,
                                "Instance " + card.InstanceId + " sits in " + zone
                                    + " but is marked " + card.Zone + "."))
                            {
                                return false;
                            }

                            clean = false;
                        }

                        if (card.Owner != side)
                        {
                            if (!Report(
                                violations,
                                InvariantViolationKind.OwnerMismatch,
                                side,
                                card.InstanceId,
                                "Instance " + card.InstanceId + " is owned by " + card.Owner
                                    + " but sits in " + side + "'s " + zone + "."))
                            {
                                return false;
                            }

                            clean = false;
                        }

                        // Board only; see the remarks on this class for why the graveyard and
                        // the other zones are excluded.
                        if (zone == ZoneKind.Board && card.CurrentHealth <= 0)
                        {
                            if (!Report(
                                violations,
                                InvariantViolationKind.DeadMinionOnBoard,
                                side,
                                card.InstanceId,
                                "Instance " + card.InstanceId + " is on the board at "
                                    + card.CurrentHealth + " health."))
                            {
                                return false;
                            }

                            clean = false;
                        }
                    }
                }
            }

            return clean;
        }

        /// <summary>
        /// Records a violation. Returns false when the caller asked for a predicate only
        /// (<paramref name="violations"/> is null) and should therefore stop immediately.
        /// </summary>
        private static bool Report(
            List<InvariantViolation>? violations,
            InvariantViolationKind kind,
            PlayerSide side,
            int instanceId,
            string description)
        {
            if (violations == null)
            {
                return false;
            }

            violations.Add(new InvariantViolation(kind, side, instanceId, description));
            return true;
        }
    }
}
