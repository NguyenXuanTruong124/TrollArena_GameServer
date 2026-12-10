using System;
using System.Collections.Generic;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class GiftNetworkBridge : NetworkBehaviour
    {
        // Process-wide publication clock; no NetworkVariable or snapshot layout changes.
        private static ulong publicationRevision;
        public static ulong NextStateRevision() => ++publicationRevision;
        private static readonly Dictionary<ulong, ulong> carryRevisions = new();
        private static readonly Dictionary<ulong, ulong> scoreRevisions = new();
        private static readonly Dictionary<PlayerTeam, ulong> teamRevisions = new();
        private static readonly Dictionary<ulong, (ulong Revision, PlayerCarrySnapshot Snapshot)> carryCache = new();
        private static readonly Dictionary<ulong, (ulong Revision, PlayerScoreSnapshot Snapshot)> scoreCache = new();
        private static readonly Dictionary<PlayerTeam, (ulong Revision, TeamScoreSnapshot Snapshot)> teamCache = new();
        public static bool TryGetCarryAfter(ulong id, ulong baseline, out PlayerCarrySnapshot snapshot)
        {
            snapshot = default;
            if (!carryCache.TryGetValue(id, out var entry) || entry.Revision <= baseline) return false;
            snapshot = entry.Snapshot; return true;
        }
        public static bool TryGetScoreAfter(ulong id, ulong baseline, out int score)
        {
            score = 0;
            if (!scoreCache.TryGetValue(id, out var entry) || entry.Revision <= baseline) return false;
            score = entry.Snapshot.TotalScore; return true;
        }
        public static bool TryGetTeamScoreAfter(PlayerTeam team, ulong baseline, out int score)
        {
            score = 0;
            if (!teamCache.TryGetValue(team, out var entry) || entry.Revision <= baseline) return false;
            score = entry.Snapshot.Score; return true;
        }
        private static GiftNetworkBridge receivingBridge;
        public static bool IsReceivingReady => receivingBridge != null && receivingBridge.IsSpawned;
        public static ulong CarryRevision(ulong id) => carryRevisions.TryGetValue(id, out ulong value) ? value : 0;
        public static ulong ScoreRevision(ulong id) => scoreRevisions.TryGetValue(id, out ulong value) ? value : 0;
        public static ulong TeamRevision(PlayerTeam team) => teamRevisions.TryGetValue(team, out ulong value) ? value : 0;
        private static bool AcceptRevision<T>(Dictionary<T, ulong> revisions, T key, ulong revision)
        {
            if (revision == 0 || (revisions.TryGetValue(key, out ulong previous) && revision <= previous)) return false;
            revisions[key] = revision;
            return true;
        }
        public static void RegisterReconnectBaseline(ulong revision, ulong localClientId, ulong[] scoreIds)
        {
            if (revision > CarryRevision(localClientId)) carryRevisions[localClientId] = revision;
            foreach (ulong id in scoreIds)
                if (revision > ScoreRevision(id)) scoreRevisions[id] = revision;
            foreach (PlayerTeam team in new[] { PlayerTeam.TEAM_A, PlayerTeam.TEAM_B })
                if (revision > TeamRevision(team)) teamRevisions[team] = revision;
        }
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsClient)
            {
                receivingBridge = this;
                carryRevisions.Clear(); scoreRevisions.Clear(); teamRevisions.Clear();
                carryCache.Clear(); scoreCache.Clear(); teamCache.Clear();
            }
        }
        public override void OnNetworkDespawn()
        {
            if (receivingBridge == this)
            {
                receivingBridge = null;
                carryRevisions.Clear(); scoreRevisions.Clear(); teamRevisions.Clear();
                carryCache.Clear(); scoreCache.Clear(); teamCache.Clear();
            }
            base.OnNetworkDespawn();
        }
        public static event Action<int, ulong, GiftNetworkBridge> PickupGiftRequested;
        public static event Action<PlayerCarrySnapshot> CarrySnapshotReceived;
        public static event Action<ulong, GiftNetworkBridge> DepositRequested;
        public static event Action<PlayerScoreSnapshot> ScoreUpdated;
        public static event Action<TeamScoreSnapshot> TeamScoreUpdated;
        public static event Action<DepositScorePopupData[], DepositComboPopupData> DepositScorePopupReceived;
        public static event Action<double, float> DepositStarted;
        public static event Action DepositCompleted;
        public static event Action DepositCancelled;
        public static event Action<ulong, GiftNetworkBridge> DepositCancelRequested;
        public static event Action<ulong, GiftNetworkBridge> ScoreSyncRequested;

        [Rpc(SendTo.Server)]
        public void RequestScoreSyncRpc(RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            ScoreSyncRequested?.Invoke(senderClientId, this);
        }

        [Rpc(SendTo.Server)]
        public void PickupGiftRequestRpc(
            int giftInstanceId,
            RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            PickupGiftRequested?.Invoke(giftInstanceId, senderClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncCarrySnapshotRpc(
            PlayerCarrySnapshot playerCarrySnapshot, ulong stateRevision,
            RpcParams rpcParams)
        {
            if (receivingBridge != this || !AcceptRevision(carryRevisions, playerCarrySnapshot.ClientId, stateRevision)) return;
            carryCache[playerCarrySnapshot.ClientId] = (stateRevision, playerCarrySnapshot);
            for (int i = 0; i < playerCarrySnapshot.Count; i++)
            {
                CarriedGiftSnapshot gift = playerCarrySnapshot.CarriedGiftSnapshots[i];
            }
            CarrySnapshotReceived?.Invoke(playerCarrySnapshot);
        }

        [Rpc(SendTo.Server)]
        public void DepositGiftRequestRpc(
            RpcParams rpcParams = default)
        {
            Debug.Log("Send deposit request to server");
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            Debug.Log(
        $"[DEPOSIT RPC] Received | " +
        $"Client={senderClientId} | " +
        $"Subscribers={DepositRequested?.GetInvocationList().Length ?? 0}"
    );
            DepositRequested?.Invoke(senderClientId, this);
        }

        [Rpc(SendTo.Server)]
        public void CancelDepositRequestRpc(
            RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;

            DepositCancelRequested?.Invoke(clientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositStartedRpc(
            double startServerTime,
            float duration,
            RpcParams rpcParams = default)
        {
            DepositStarted?.Invoke(
                startServerTime,
                duration
            );
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositCompletedRpc(
            RpcParams rpcParams = default)
        {
            DepositCompleted?.Invoke();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositCancelledRpc(
            RpcParams rpcParams = default)
        {
            DepositCancelled?.Invoke();
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncPlayerScoreRpc(
            PlayerScoreSnapshot playerScoreSnapshot, ulong stateRevision,
            RpcParams rpcParams = default)
        {
            if (receivingBridge != this || playerScoreSnapshot == null || !AcceptRevision(scoreRevisions, playerScoreSnapshot.ClientId, stateRevision)) return;
            scoreCache[playerScoreSnapshot.ClientId] = (stateRevision, playerScoreSnapshot);
            ScoreUpdated?.Invoke(playerScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncTeamScoreRpc(
            TeamScoreSnapshot teamScoreSnapshot, ulong stateRevision,
            RpcParams rpcParams = default)
        {
            if (receivingBridge != this || !AcceptRevision(teamRevisions, teamScoreSnapshot.Team, stateRevision)) return;
            teamCache[teamScoreSnapshot.Team] = (stateRevision, teamScoreSnapshot);
            TeamScoreUpdated?.Invoke(teamScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositScorePopupRpc(
            DepositScorePopupData[] giftScores,
            DepositComboPopupData combo,
            RpcParams rpcParams = default)
        {
            DepositScorePopupReceived?.Invoke(giftScores, combo);
        }
    }
}
