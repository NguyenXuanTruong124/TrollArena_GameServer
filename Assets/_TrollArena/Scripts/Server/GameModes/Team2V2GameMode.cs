using System.Collections.Generic;
using TrollArena.Server.GameModes;
using TrollArena.Server.Room;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;

namespace TrollArena.Server.GameModes
{
    public class Team2V2GameMode : IGameModeRule
    {
        public GameMode Mode => GameMode.TEAM_2V2;

        public bool CanStart(IReadOnlyCollection<RoomPlayer> players)
        {
            return players.Count == 4;
        }

        public void SetupPlayers(IReadOnlyCollection<RoomPlayer> players)
        {
            foreach (RoomPlayer player in players)
            {
                player.SetPlayerTeam(PlayerTeam.NONE);
            }
            foreach (RoomPlayer player in players)
            {
                player.SetPlayerTeam(GetAvailableTeam(players));
            }
        }

        private PlayerTeam GetAvailableTeam(IReadOnlyCollection<RoomPlayer> players)
        {
            int teamA = 0;
            int teamB = 0;
            foreach (RoomPlayer player in players)
            {
                if (player.PlayerTeam == PlayerTeam.TEAM_A) teamA++;
                if (player.PlayerTeam == PlayerTeam.TEAM_B) teamB++;
            }
            if (teamA <= teamB) return PlayerTeam.TEAM_A;
            return PlayerTeam.TEAM_B;
        }
    }
}
