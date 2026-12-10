using TrollArena.Shared.Player;
using Unity.Netcode;

namespace TrollArena.Server.Room
{
    public class RoomPlayer
    {
        private ulong clientId;
        public ulong ClientId => clientId;
        private string playerId;
        public string PlayerId => playerId;
        private string avatarId;
        public string AvatarId => avatarId;
        private string userId;
        public string UserId => userId;
        private bool isReady;
        public bool IsReady => isReady;
        private PlayerTeam playerTeam;
        public PlayerTeam PlayerTeam => playerTeam;
        public RoomPlayerPhase Phase { get; private set; }
        public PlayerConnectionState ConnectionState { get; private set; } = PlayerConnectionState.Connected;

        public double DisconnectedAt { get; private set; }

        public double ReconnectDeadline { get; private set; }

        public uint ConnectionGeneration { get; private set; } = 1;
        public double RestoreStartedAt { get; private set; }
        // Gameplay dictionaries must keep this source until a coordinated transfer commits.
        public ulong GameplayClientId { get; private set; }
        private bool reconnectExpirationReported;
        private readonly System.Collections.Generic.HashSet<ulong> transportIdentities = new();
        public bool HasTransportIdentity(ulong id) => transportIdentities.Contains(id);
        public NetworkObject PlayerObject { get; private set; }

        public bool IsConnected => ConnectionState == PlayerConnectionState.Connected;

        public bool IsAwaitingReconnect => ConnectionState == PlayerConnectionState.AwaitingReconnect;
        public bool IsReconnectExpired => ConnectionState == PlayerConnectionState.ReconnectExpired;
        public RoomPlayer(ulong clientId, string playerId, string avatarId = "avatar_01", string userId = "")
        {
            this.clientId = clientId;
            GameplayClientId = clientId;
            transportIdentities.Add(clientId);
            this.playerId = playerId;
            this.avatarId = string.IsNullOrEmpty(avatarId) ? "avatar_01" : avatarId;
            this.userId = userId ?? "";
            this.isReady = false;
            this.playerTeam = PlayerTeam.NONE;
            this.Phase = RoomPlayerPhase.IN_LOBBY;
        }

        public void SetReady(bool isReady)
        {
            this.isReady = isReady;
        }

        public void SetPlayerTeam(PlayerTeam playerTeam) 
        {
            this.playerTeam = playerTeam;
        }

        public void SetAvatarId(string newAvatarId)
        {
            this.avatarId = string.IsNullOrEmpty(newAvatarId) ? "avatar_01" : newAvatarId;
        }

        public ulong PreviousClientId { get; private set; }

        public void UpdateClientId(ulong newClientId)
        {
            transportIdentities.Add(newClientId);
            this.PreviousClientId = this.clientId;
            this.clientId = newClientId;
        }
        internal void CommitGameplayIdentity(ulong id) { GameplayClientId = id; }
        internal void InterruptUnconfirmedCompletion(uint generation, double disconnectedAt, double deadline, double now)
        {
            if (ConnectionGeneration != generation || ConnectionState != PlayerConnectionState.Connected) return;
            ConnectionGeneration++;
            DisconnectedAt = disconnectedAt; ReconnectDeadline = deadline; RestoreStartedAt = 0;
            ConnectionState = now >= deadline ? PlayerConnectionState.ReconnectExpired : PlayerConnectionState.AwaitingReconnect;
        }
        internal void EndMatchConnectionState()
        {
            ConnectionGeneration++;
            RestoreStartedAt = 0;
            if (ConnectionState == PlayerConnectionState.Restoring)
                ConnectionState = PlayerConnectionState.ReconnectExpired;
        }
        public void ResetMatchConnectionState()
        {
            ConnectionGeneration++;
            ConnectionState = PlayerConnectionState.Connected;
            GameplayClientId = ClientId;
            DisconnectedAt = ReconnectDeadline = RestoreStartedAt = 0;
            reconnectExpirationReported = false;
            transportIdentities.Clear(); transportIdentities.Add(ClientId);
        }
        public void BindPlayerObject(NetworkObject playerObject)
        {
            PlayerObject = playerObject;
        }

        public void ClearPlayerObject()
        {
            PlayerObject = null;
        }
        public void ReturnToLobby()
        {
            Phase = RoomPlayerPhase.IN_LOBBY;
        }

        public void ViewResult()
        {
            Phase = RoomPlayerPhase.VIEWING_RESULT;
        }
        public bool TryMarkDisconnected(double serverTime, double graceDuration)
        {
            if (ConnectionState != PlayerConnectionState.Connected) return false;

            if (graceDuration <= 0) return false;

            ConnectionState = PlayerConnectionState.AwaitingReconnect;
            reconnectExpirationReported = false;

            DisconnectedAt = serverTime;

            ReconnectDeadline = serverTime + graceDuration;

            return true;
        }
        public bool CanReconnect(double serverTime)
        {
            return ConnectionState == PlayerConnectionState.AwaitingReconnect && serverTime < ReconnectDeadline;
        }
        public bool TryBeginRestore(ulong newClientId, double serverTime, bool isManualRejoin = false)
        {
            bool canRestore = isManualRejoin ? CanRejoin() : CanReconnect(serverTime);

            if (!canRestore) return false;

            if (newClientId != ClientId)
            {
                UpdateClientId(newClientId);
            }

            ConnectionGeneration++;

            ConnectionState = PlayerConnectionState.Restoring;
            RestoreStartedAt = serverTime;

            return true;
        }
        public bool TryCompleteRestore(ulong clientId, uint generation, double serverTime)
        {
            if (ConnectionState != PlayerConnectionState.Restoring)
            {
                return false;
            }

            if (ClientId != clientId) return false;

            if (ConnectionGeneration != generation) return false;

            ConnectionState = PlayerConnectionState.Connected;
            GameplayClientId = ClientId;
            RestoreStartedAt = 0;

            DisconnectedAt = 0;
            ReconnectDeadline = 0;

            return true;
        }
        public bool TryInterruptRestore(ulong clientId, uint generation, double serverTime)
        {
            if (ConnectionState != PlayerConnectionState.Restoring)
            {
                return false;
            }

            if (ClientId != clientId) return false;

            if (ConnectionGeneration != generation) return false;

            ConnectionState = serverTime >= ReconnectDeadline ? PlayerConnectionState.ReconnectExpired : PlayerConnectionState.AwaitingReconnect;
            RestoreStartedAt = 0;

            return true;
        }
        public bool HasReconnectExpired(double serverTime)
        {
            if (ConnectionState == PlayerConnectionState.ReconnectExpired)
            {
                return true;
            }

            return ConnectionState == PlayerConnectionState.AwaitingReconnect && serverTime >= ReconnectDeadline;
        }
        public void MarkPermanentlyRemoved()
        {
            if (ConnectionState == PlayerConnectionState.PermanentlyRemoved) return;
            ConnectionGeneration++;
            ConnectionState = PlayerConnectionState.PermanentlyRemoved;
            RestoreStartedAt = 0;

            DisconnectedAt = 0;
            ReconnectDeadline = 0;
        }
        public bool CanRejoin()
        {
            return ConnectionState == PlayerConnectionState.AwaitingReconnect || ConnectionState == PlayerConnectionState.ReconnectExpired;
        }
        public bool TryMarkReconnectExpired(double serverTime)
        {
            if (ConnectionState != PlayerConnectionState.AwaitingReconnect) return false;

            if (serverTime < ReconnectDeadline) return false;

            ConnectionState = PlayerConnectionState.ReconnectExpired;

            return true;
        }
        internal bool TryReportReconnectExpiration()
        {
            if (ConnectionState != PlayerConnectionState.ReconnectExpired || reconnectExpirationReported)
                return false;
            reconnectExpirationReported = true;
            return true;
        }
    }
}
