using System.Collections.Concurrent;
using System.Security.Cryptography;
using ServerManager.Models;

namespace ServerManager.Services
{
    public class RoomRegistry
    {
        private readonly ConcurrentDictionary<string, RoomInfo> rooms = new();

        private readonly object allocationLock = new();

        private const int StartPort = 7777;
        private const int EndPort = 7877;
        private readonly string publicIp;

        public RoomInfo? CreateRoom()
        {
            lock (allocationLock)
            {
                int port = Enumerable
                    .Range(StartPort, EndPort - StartPort + 1)
                    .FirstOrDefault(p => !rooms.Values.Any(r => r.Port == p));

                if (port == 0)
                    return null;

                string roomId;

                do
                {
                    roomId = Convert.ToHexString(
                        RandomNumberGenerator.GetBytes(3)
                    );
                }
                while (rooms.ContainsKey(roomId));

                var room = new RoomInfo
                {
                    RoomId = roomId,
                    ServerIp = publicIp,
                    Port = port
                };

                rooms[roomId] = room;

                return room;
            }
        }

        public RoomInfo? GetRoom(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
                return null;

            rooms.TryGetValue(
                roomId.Trim().ToUpperInvariant(),
                out var room
            );

            return room;
        }

        public IEnumerable<RoomInfo> GetAllRooms()
        {
            return rooms.Values.OrderBy(r => r.CreatedAt).ToArray();
        }

        public bool RemoveRoom(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
                return false;

            lock (allocationLock)
            {
                return rooms.TryRemove(
                    roomId.Trim().ToUpperInvariant(),
                    out _
                );
            }
        }

        public RoomRegistry(IConfiguration configuration)
        {
            publicIp = configuration["GameServer:PublicIp"]?.Trim()
                ?? throw new InvalidOperationException(
                    "GameServer:PublicIp is required.");

            if (string.IsNullOrWhiteSpace(publicIp))
            {
                throw new InvalidOperationException(
                    "GameServer:PublicIp cannot be empty.");
            }
        }
    }
}