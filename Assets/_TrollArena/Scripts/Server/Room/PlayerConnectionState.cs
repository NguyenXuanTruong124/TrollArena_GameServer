namespace TrollArena.Server.Room
{
    public enum PlayerConnectionState
    {
        Connected = 0,
        AwaitingReconnect = 1,
        Restoring = 2,
        ReconnectExpired = 3,
        PermanentlyRemoved = 4
    }
}