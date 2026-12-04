namespace TrollArena.Shared.Room
{
    public enum ReconnectFailureReason
    {
        None, AuthenticationRequired, MatchNotFound, MatchEnded, InvalidParticipant,
        PermanentlyRemoved, DeadlineExpired, DuplicateConnection, RestoreInProgress,
        MissingCharacter, StateCollision, SynchronizationUnavailable, RestoreFailed, MatchIdentityRequired
    }
}
