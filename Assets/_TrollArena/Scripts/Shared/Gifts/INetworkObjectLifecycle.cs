using System;

namespace TrollArena.Shared
{
    public interface INetworkObjectLifecycle
    {
        event Action Spawned;
        event Action Despawned;

        bool IsNetworkSpawned { get; }
    }
}