using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Result
{
    public struct MatchResultSnapshot : INetworkSerializable
    {
        private GameMode currentGameMode;
        public GameMode CurrentGameMode => currentGameMode;
        private PlayerMatchResultSnapshot[] playerMatchResultSnapshots;
        public PlayerMatchResultSnapshot[] PlayerMatchResultSnapshots => playerMatchResultSnapshots;
        private int teamAScore;
        public int TeamAScore => teamAScore;
        private int teamBScore;
        public int TeamBScore => teamBScore;
        private PlayerTeam winningTeam;
        public PlayerTeam WinningTeam => winningTeam;
        public MatchResultSnapshot(
           GameMode currentGameMode,
           PlayerMatchResultSnapshot[] playerMatchResultSnapshots,
           int teamAScore,
           int teamBScore,
           PlayerTeam winningTeam)
        {
            this.currentGameMode = currentGameMode;
            this.playerMatchResultSnapshots = playerMatchResultSnapshots;
            this.teamAScore = teamAScore;
            this.teamBScore = teamBScore;
            this.winningTeam = winningTeam;
        }
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref currentGameMode);
            serializer.SerializeValue(ref teamAScore);
            serializer.SerializeValue(ref teamBScore);
            serializer.SerializeValue(ref winningTeam);

            int playerCount = 0;

            if (serializer.IsWriter)
            {
                playerCount = playerMatchResultSnapshots?.Length ?? 0;
            }

            serializer.SerializeValue(ref playerCount);

            if (serializer.IsReader)
            {
                playerMatchResultSnapshots = new PlayerMatchResultSnapshot[playerCount];
            }

            for (int i = 0; i < playerCount; i++)
            {
                PlayerMatchResultSnapshot snapshot = playerMatchResultSnapshots[i];

                snapshot.NetworkSerialize(serializer);

                if (serializer.IsReader)
                {
                    playerMatchResultSnapshots[i] = snapshot;
                }
            }
        }
    }
}
