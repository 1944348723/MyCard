namespace MyCard.Core.Match
{
    /// <summary>
    /// The stage a match is in. The mulligan stage accepts only mulligan submissions and
    /// concedes; the action stage runs the turn loop; once finished the
    /// outcome never changes again.
    /// </summary>
    public enum MatchPhase
    {
        Mulligan,
        Action,
        Finished
    }
}
