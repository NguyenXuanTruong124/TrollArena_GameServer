using System.Collections.Generic;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;

namespace TrollArena.Server.Room
{
    public static class RoomObjectVisibility
    {
        private sealed class MatchScope
        {
            private readonly RoomManager roomManager;
            private readonly GameRoom room;
            private readonly string matchSessionId;

            public MatchScope(RoomManager roomManager, GameRoom room)
            {
                this.roomManager = roomManager;
                this.room = room;
                matchSessionId = room.MatchSessionId;
            }

            public bool Allows(ulong clientId)
            {
                return !string.IsNullOrEmpty(matchSessionId) &&
                       room.MatchSessionId == matchSessionId &&
                       CanObserve(roomManager, room, clientId);
            }
        }
        public static bool CanObserve(RoomManager roomManager, GameRoom room, ulong clientId)
        {
            if (roomManager == null || room == null)
                return false;

            if (room.RoomState != RoomState.STARTING && room.RoomState != RoomState.IN_MATCH)
                return false;

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom clientRoom)) return false;

            if (clientRoom != room) return false;

            if (!room.Players.TryGetValue(clientId, out RoomPlayer player)) return false;

            if (player == null || player.ClientId != clientId || player.GameplayClientId != clientId) return false;

            if (!room.TryGetOriginalPlayer(player.UserId, out RoomPlayer original)) return false;

            if (original != player) return false;

            return player.ConnectionState == PlayerConnectionState.Connected || player.ConnectionState == PlayerConnectionState.Restoring;
        }
        public static void Configure(
            NetworkObject networkObject,
            RoomManager roomManager,
            GameRoom room)
        {
            MatchScope scope = new MatchScope(roomManager, room);

            networkObject.CheckObjectVisibility = scope.Allows;
            networkObject.SpawnWithObservers = true;
        }
        public static void ConfigureFromCharacter(
    NetworkObject spawnedObject,
    NetworkObject characterObject)
        {
            if (spawnedObject == null ||
                characterObject == null ||
                !characterObject.IsSpawned ||
                characterObject.CheckObjectVisibility == null ||
                !(characterObject.CheckObjectVisibility.Target
                    is MatchScope scope) ||
                !scope.Allows(characterObject.OwnerClientId))
            {
                throw new System.InvalidOperationException(
                    "[VISIBILITY] Invalid character match scope."
                );
            }

            spawnedObject.CheckObjectVisibility = scope.Allows;
            spawnedObject.SpawnWithObservers = true;
        }
        public static void HideUnauthorizedForClient(ulong clientId)
        {
            NetworkManager manager = NetworkManager.Singleton;

            if (manager == null || !manager.IsServer)
                return;

            if (clientId == NetworkManager.ServerClientId)
                return;

            if (!manager.ConnectedClients.ContainsKey(clientId))
                return;

            var objects = new List<NetworkObject>(
                manager.SpawnManager.SpawnedObjectsList
            );

            foreach (NetworkObject obj in objects)
            {
                if (obj == null || !obj.IsSpawned)
                    continue;

                if (obj.CheckObjectVisibility == null ||
                    !(obj.CheckObjectVisibility.Target is MatchScope scope))
                    continue;

                if (scope.Allows(clientId))
                    continue;

                if (obj.IsNetworkVisibleTo(clientId))
                {
                    obj.NetworkHide(clientId);
                }
            }
        }
        public static void ShowAuthorizedForClient(ulong clientId)
        {
            NetworkManager manager = NetworkManager.Singleton;

            if (manager == null || !manager.IsServer ||
                !manager.ConnectedClients.ContainsKey(clientId))
                return;

            var objects = new List<NetworkObject>(
                manager.SpawnManager.SpawnedObjectsList
            );

            foreach (NetworkObject obj in objects)
            {
                if (obj == null || !obj.IsSpawned)
                    continue;

                if (obj.CheckObjectVisibility == null ||
                    !(obj.CheckObjectVisibility.Target is MatchScope scope))
                    continue;

                if (!scope.Allows(clientId))
                    continue;

                if (!obj.IsNetworkVisibleTo(clientId))
                {
                    obj.NetworkShow(clientId);
                }
            }
        }
    }
}