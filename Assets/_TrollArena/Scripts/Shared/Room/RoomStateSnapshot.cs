
using System.Collections.Generic;
using Unity.Netcode;

namespace TrollArena.Shared.Room
{
    public class RoomStateSnapshot : INetworkSerializable
    {
        private string roomId;
        public string RoomId => roomId;
        private ulong hostClientId;
        public ulong HostClientId => hostClientId;
        private RoomPlayerSnapshot[] players;
        public RoomPlayerSnapshot[] Players => players;
        private RoomState roomState;
        public RoomState RoomState => roomState;
        private GameMode gameMode;
        public GameMode GameMode => gameMode;
        private double matchStartTime;
        public double MatchStartTime => matchStartTime;

        public RoomStateSnapshot() { }
        public RoomStateSnapshot(string roomId, ulong hostClientId, RoomPlayerSnapshot[] players, RoomState roomState, GameMode gameMode, double matchStartTime) 
        { 
            this.roomId = roomId;
            this.hostClientId = hostClientId;
            this.players = players;
            this.roomState = roomState;
            this.gameMode = gameMode;
            this.matchStartTime = matchStartTime;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref roomId);
            serializer.SerializeValue(ref hostClientId);
            serializer.SerializeValue(ref players);
            serializer.SerializeValue(ref roomState);
            serializer.SerializeValue(ref gameMode);
            serializer.SerializeValue(ref matchStartTime);
        }
    }
}
