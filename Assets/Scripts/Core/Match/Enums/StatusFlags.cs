using System;

namespace MyCard.Core.Match
{
    /// <summary>
    /// The status attributes a <see cref="CardInstance"/> can carry. Requirement 7.1 limits
    /// the attributes an effect may apply to Taunt and Charge, so the set is closed.
    /// </summary>
    /// <remarks>
    /// A flags enum rather than two bools: <c>ApplyStatus</c> effects, the attack legality
    /// check (Requirement 6.8) and the charge rule (Requirement 6.4) all ask "does this
    /// minion have attribute X", and a single field keeps <c>Clone</c> and the
    /// field-for-field comparison from growing a line per attribute.
    /// </remarks>
    [Flags]
    public enum StatusFlags
    {
        None = 0,

        /// <summary>Enemy attacks must target this minion first.</summary>
        Taunt = 1 << 0,

        /// <summary>May attack the turn it enters the board.</summary>
        Charge = 1 << 1
    }
}
