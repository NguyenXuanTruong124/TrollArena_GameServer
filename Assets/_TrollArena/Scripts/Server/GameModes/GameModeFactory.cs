using TrollArena.Shared.Room;

namespace TrollArena.Server.GameModes
{
    public static class GameModeFactory
    {
        public static IGameModeRule CreateGameMode(GameMode gameMode)
        {
            switch (gameMode)
            {
                case GameMode.FFA:
                    return new FFAGameMode();

                case GameMode.TEAM_2V2:
                    return new Team2V2GameMode();

                default: return null;
            }
        }
    }
}
