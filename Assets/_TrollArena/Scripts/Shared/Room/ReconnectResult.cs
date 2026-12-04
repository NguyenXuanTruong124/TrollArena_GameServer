namespace TrollArena.Shared.Room
{
    public enum ReconnectStage { Prepared, Completed, ReceiptConfirmed }
    [System.Serializable] public sealed class ReconnectResult
    {
        public bool Accepted;
        public uint RequestId;
        public ReconnectFailureReason FailureReason;
        public string RoomId;
        public string MatchSessionId;
        public double ReconnectDeadline;
        public uint ConnectionGeneration;
        public bool RequiresSynchronization;
        public ReconnectStage Stage;
        public ReconnectMode Mode;
        public ulong TransportClientId;
        public ulong SynchronizationRevision;
        public bool HasCharacter;
        public ulong CharacterObjectId;
        public string StateFingerprint;
        public ulong[] VisibleObjectIds;
        public double CapturedServerTime;
        public double RestoreDeadline;
        public double DisconnectedAt;
        public UnityEngine.Vector3 Position;
        public UnityEngine.Quaternion Rotation;
        public float VerticalVelocity;
        public uint RespawnEpoch;
        public bool WaitingForRespawnAck;
        public uint MovementEpoch;
        public bool ForcedMovementLocked;
        public RoomState RoomState;
        public GameMode GameMode;
        public MapId Map;
        public double MatchStartTime;
        public double MatchEndTime;
        public int Team;
        public int HotspotPhase;
        public int[] GiftIds;
        public int[] GiftTypes;
        public int[] GiftWeights;
        public ulong[] ScoreClientIds;
        public int[] Scores;
        public int TeamAScore;
        public int TeamBScore;
        public int ComboCount;
        public double LastDepositTime;
        public float ComboWindow;

        public bool MatchesIdentity(ReconnectRequest ack, ulong sender, string authenticatedUser, string participantUser)
        {
            return ack != null && !string.IsNullOrEmpty(authenticatedUser) && authenticatedUser == participantUser &&
                sender == TransportClientId && ack.RoomId == RoomId && ack.MatchSessionId == MatchSessionId &&
                ack.RequestId == RequestId && ack.ConnectionGeneration == ConnectionGeneration &&
                ack.Mode == Mode &&
                ack.SynchronizationRevision == SynchronizationRevision && HasCharacter &&
                ack.CharacterObjectId == CharacterObjectId && !string.IsNullOrEmpty(StateFingerprint) &&
                ack.StateFingerprint == StateFingerprint;
        }
        public bool CanAcknowledge(ReconnectRequest ack, ulong sender, string authenticatedUser,
            string participantUser, double now)
        {
            return Accepted && Stage == ReconnectStage.Prepared && RequiresSynchronization && ack != null && !ack.FinalReceipt &&
                (Mode == ReconnectMode.Manual || now < ReconnectDeadline) &&
                now < RestoreDeadline && (RoomState == RoomState.STARTING || RoomState == RoomState.IN_MATCH) &&
                MatchesIdentity(ack, sender, authenticatedUser, participantUser);
        }
        public string SemanticKey()
        {
            // Only structural/lifecycle boundaries revise the baseline. Timers, scores and carry
            // continue on their existing reliable live streams; pose/stamina/buffs use live replication.
            return StateFingerprint + "|" + HasCharacter + "|" + CharacterObjectId + "|" + RespawnEpoch + "|" +
                WaitingForRespawnAck + "|" + MovementEpoch + "|" + ForcedMovementLocked + "|" + RoomState + "|" +
                Map + "|" + GameMode + "|" + Team + "|" +
                MatchStartTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                MatchEndTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                string.Join(",", VisibleObjectIds ?? System.Array.Empty<ulong>()) + "|" +
                string.Join(",", ScoreClientIds ?? System.Array.Empty<ulong>());
        }
    }
}
