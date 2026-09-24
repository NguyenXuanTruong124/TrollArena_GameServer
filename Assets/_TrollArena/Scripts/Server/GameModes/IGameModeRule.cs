using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;

namespace TrollArena.Server.GameModes
{
    public interface IGameModeRule
    {
        GameMode Mode { get; }
        bool CanStart(IReadOnlyCollection<RoomPlayer> players);
        void SetupPlayers(IReadOnlyCollection<RoomPlayer> players);
    }
}

