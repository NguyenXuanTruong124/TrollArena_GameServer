using System.Collections.Generic;
using TrollArena.Server.GameModes;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;

namespace TrollArena.Server.GameModes
{
    public class FFAGameMode : IGameModeRule
    {
        public GameMode Mode => GameMode.FFA;

        public bool CanStart(IReadOnlyCollection<RoomPlayer> players)
        {
            return players.Count >= 2;
        }

        public void SetupPlayers(IReadOnlyCollection<RoomPlayer> players)
        {
            foreach (RoomPlayer player in players)
            {
                player.SetPlayerTeam(PlayerTeam.NONE);
            }
        }
    }
}
