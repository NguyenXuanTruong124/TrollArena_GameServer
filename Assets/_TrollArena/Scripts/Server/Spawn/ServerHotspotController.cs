
using System;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Room;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Spawn
{
    [DisallowMultipleComponent]
    public class ServerHotspotController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private ServerMapController serverMapController;
        [SerializeField] private RoomManager roomManager;

        [Header("Hotspot Region Order")]
        [SerializeField]
        private int[] hotspotRegionOrder =
        {
            1, 2, 3
        };

        private GameRoom activeRoom;

        public int CurrentPhase { get; private set; }
        public double LastHotspotChangeTime { get; private set; }
        public SpawnRegion CurrentHotspot { get; private set; }
        public SpawnRegion SecondaryHotspot { get; private set; }

        public MapSpawnRegions ActiveRegions { get; private set; }

        public bool IsRunning { get; private set; }

        public event Action<SpawnRegion, SpawnRegion, int>
            HotspotChanged;

        private void OnEnable()
        {
            if (roomManager == null)
                return;

            roomManager.RoomStateChanged += HandleRoomStateChanged;
            roomManager.RoomRemoved += HandleRoomRemoved;
        }

        private void OnDisable()
        {
            if (roomManager != null)
            {
                roomManager.RoomStateChanged -= HandleRoomStateChanged;
                roomManager.RoomRemoved -= HandleRoomRemoved;
            }

            StopMatch();
        }

        public bool InitializeMatch(GameRoom room)
        {
            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
            {
                return false;
            }

            if (room == null ||
                room.RoomState != RoomState.IN_MATCH)
            {
                return false;
            }

            StopMatch();

            if (serverMapController == null ||
                !serverMapController.IsMapReady ||
                serverMapController.ActiveMapId != room.SelectedMapId)
            {
                Debug.LogError("[HOTSPOT] Active map is invalid.");
                return false;
            }

            MapSpawnRegions regions =
                serverMapController.ActiveSpawnRegions;

            if (regions == null)
            {
                Debug.LogWarning("[HOTSPOT] Spawn regions missing.");
                return false;
            }

            if (room.MatchDuration <= 0d ||
                !TryResolvePhaseRegions(regions, 1, out _, out _))
            {
                Debug.LogError("[HOTSPOT] Invalid configuration.");
                return false;
            }

            activeRoom = room;
            ActiveRegions = regions;
            IsRunning = true;

            RefreshHotspot();

            return true;
        }

        private void Update()
        {
            if (!IsRunning)
                return;

            if (NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer ||
                activeRoom == null ||
                activeRoom.RoomState != RoomState.IN_MATCH)
            {
                StopMatch();
                return;
            }

            if (NetworkManager.Singleton.ServerTime.Time >=
                activeRoom.MatchEndTime)
            {
                StopMatch();
                return;
            }

            RefreshHotspot();
        }

        private int ResolvePhase()
        {
            double elapsed = Math.Max(
                0d,
                NetworkManager.Singleton.ServerTime.Time
                - activeRoom.MatchStartTime
            );

            double phaseDuration =
                activeRoom.MatchDuration / 3d;

            if (elapsed < phaseDuration)
                return 1;

            if (elapsed < phaseDuration * 2d)
                return 2;

            return 3;
        }

        private void RefreshHotspot()
        {
            int newPhase = ResolvePhase();

            if (newPhase == CurrentPhase) return;
            if (!TryResolvePhaseRegions(ActiveRegions, newPhase,
                out SpawnRegion nextRegion, out SpawnRegion secondaryRegion))
            {
                Debug.LogError("[HOTSPOT] Region unavailable.");
                StopMatch();
                return;
            }

            SpawnRegion previousRegion = CurrentHotspot;

            CurrentPhase = newPhase;
            CurrentHotspot = nextRegion;
            SecondaryHotspot = secondaryRegion;
            LastHotspotChangeTime = NetworkManager.Singleton.ServerTime.Time;
            Debug.Log(
                $"[HOTSPOT] Room={activeRoom.RoomId} | " +
                $"Map={activeRoom.SelectedMapId} | " +
                $"Phase={CurrentPhase} | " +
                $"Region={CurrentHotspot.RegionName}" +
                $"Secondary={SecondaryHotspot.RegionName}"
            );

            HotspotChanged?.Invoke(
                previousRegion,
                CurrentHotspot,
                CurrentPhase
            );
        }

        // Small maps can use one volume for all three timed phases.
        // Multi-region maps retain the configured unique three-region rotation.
        private bool TryResolvePhaseRegions(
            MapSpawnRegions regions, int phase,
            out SpawnRegion primary, out SpawnRegion secondary)
        {
            primary = null;
            secondary = null;
            if (regions == null || regions.Regions == null || phase < 1 || phase > 3)
                return false;

            if (regions.Regions.Count == 1)
            {
                primary = regions.Regions[0];
                secondary = primary;
                return primary != null && primary.isActiveAndEnabled;
            }

            if (hotspotRegionOrder == null || hotspotRegionOrder.Length != 3)
                return false;

            var usedIds = new System.Collections.Generic.HashSet<int>();
            foreach (int id in hotspotRegionOrder)
            {
                SpawnRegion region = regions.GetRegionById(id);
                if (region == null || !region.isActiveAndEnabled || !usedIds.Add(id))
                    return false;
            }

            int index = phase - 1;
            primary = regions.GetRegionById(hotspotRegionOrder[index]);
            secondary = regions.GetRegionById(
                hotspotRegionOrder[(index + 1) % hotspotRegionOrder.Length]);
            return true;
        }

        public bool IsHotspot(SpawnRegion region)
        {
            return IsRunning &&
                   region != null &&
                   region == CurrentHotspot;
        }

        public double GetTimeUntilNextHotspot()
        {
            if (!IsRunning || activeRoom == null ||
                CurrentPhase >= 3 ||
                NetworkManager.Singleton == null)
            {
                return 0d;
            }

            double nextPhaseTime =
                activeRoom.MatchStartTime +
                activeRoom.MatchDuration / 3d * CurrentPhase;

            return Math.Max(
                0d,
                nextPhaseTime -
                NetworkManager.Singleton.ServerTime.Time
            );
        }

        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room != activeRoom)
                return;

            if (room.RoomState != RoomState.IN_MATCH)
            {
                StopMatch();
            }
        }

        private void HandleRoomRemoved(GameRoom room)
        {
            if (room == activeRoom)
            {
                StopMatch();
            }
        }

        public void StopMatch()
        {
            bool wasRunning = IsRunning;

            IsRunning = false;
            CurrentPhase = 0;
            CurrentHotspot = null;
            SecondaryHotspot = null;
            ActiveRegions = null;
            activeRoom = null;
            LastHotspotChangeTime = 0d;
            if (wasRunning)
            {
                Debug.Log("[HOTSPOT] Match stopped.");
            }
        }
        public bool CanStartMigration(float delay)
        {
            if (!IsRunning ||
                activeRoom == null ||
                activeRoom.RoomState != RoomState.IN_MATCH ||
                CurrentHotspot == null ||
                CurrentPhase < 2 ||
                NetworkManager.Singleton == null ||
                !NetworkManager.Singleton.IsServer)
            {
                return false;
            }

            double serverTime =
                NetworkManager.Singleton.ServerTime.Time;

            if (serverTime >= activeRoom.MatchEndTime)
                return false;

            return serverTime - LastHotspotChangeTime
                >= Mathf.Max(0f, delay);
        }
    }
}
