#nullable enable

namespace MyCard.Core.Rules
{
    /// <summary>Which countdown a <see cref="TimerExpiry"/> reports as reached.</summary>
    /// <remarks>
    /// The engine never reads a clock, so a countdown reaching its end is an input like any
    /// other. The kind is carried explicitly rather than inferred from the phase, so that a
    /// timer the host sends late — after the phase it belonged to has already ended — is
    /// recognisable as stale and can be rejected instead of being mistaken for the current
    /// phase's timer.
    /// </remarks>
    public enum TimerKind
    {
        MulliganDeadline,
        TurnDeadline,
        DisconnectedTurnAutoEnd
    }
}
