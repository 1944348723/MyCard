namespace MyCard.Core.Match
{
    public enum EndReason
    {
        /// <summary>Still running: the match has not ended, so it has no reason yet.</summary>
        None,

        /// <summary>Exactly one hero's health dropped to 0 or below.</summary>
        HeroDown,

        /// <summary>Both heroes dropped to 0 or below at once.</summary>
        BothHeroesDown,

        /// <summary>A side conceded.</summary>
        Concede,

        /// <summary>A disconnected side did not reconnect in time.</summary>
        ReconnectTimeout,

        /// <summary>The engine threw and the match was aborted.</summary>
        ServerError
    }
}
