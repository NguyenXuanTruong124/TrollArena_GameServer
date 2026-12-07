namespace TrollArena.Shared.Room
{
    [System.Serializable] public sealed class ReconnectRequest
    {
        public string RoomId;
        public string MatchSessionId;
        public ReconnectMode Mode;
        public uint RequestId;
        public uint ConnectionGeneration;
        public ulong SynchronizationRevision;
        public ulong CharacterObjectId;
        public string StateFingerprint;
        public bool FinalReceipt;
    }
}
