using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Result;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrollArena.Server.Editor
{
    [InitializeOnLoad]
    public static class ServerPlayModeBootVerifier
    {
        private const string BootstrapScenePath = "Assets/_TrollArena/Scenes/Bootstrap/Bootstrap.unity";
        private const string SessionKey = "TrollArena_RunServerPlayModeBootVerifier";
        private static readonly string ReportPath =
            @"C:\Users\cphuc\.gemini\antigravity\brain\d09d9b63-3997-4fb3-bea3-b9272feb447d\scratch\ServerAudit\server_playmode_report.txt";

        static ServerPlayModeBootVerifier()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("TrollArena/Server Map Integration/Run Live PlayMode Server Boot Test")]
        public static void RunLiveServerBootTest()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            SessionState.SetBool(SessionKey, true);
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            if (!SessionState.GetBool(SessionKey, false)) return;

            SessionState.SetBool(SessionKey, false);
            var go = new GameObject("ServerPlayModeBootVerifierRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }

        private class Driver : MonoBehaviour
        {
            private readonly List<string> lines = new();
            private int passed;
            private int failed;
            private int exceptions;
            private float startTime;
            private bool finished;

            private void OnEnable()
            {
                startTime = Time.realtimeSinceStartup;
                Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
                Application.logMessageReceived += OnLog;
            }

            private void OnDisable()
            {
                Application.logMessageReceived -= OnLog;
            }

            private void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Exception)
                {
                    if (!string.IsNullOrEmpty(stackTrace) && stackTrace.Contains("UnityEditor.Search.SearchDatabase"))
                        return;
                    exceptions++;
                    if (exceptions <= 15) lines.Add($"[EXCEPTION] {condition}");
                }
            }

            private void Update()
            {
                if (!finished && Time.realtimeSinceStartup - startTime > 30f)
                {
                    Record("Watchdog Timeout", false, "Exceeded 30s");
                    Finish(2);
                }
            }

            private void Start()
            {
                StartCoroutine(VerifyServer());
            }

            private IEnumerator VerifyServer()
            {
                lines.Add("=== TROLL ARENA DEDICATED SERVER PLAYMODE BOOT REPORT ===");
                yield return null;
                yield return null;
                yield return null;

                bool nmRunning = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.IsListening;
                Record("Dedicated Server NetworkManager.StartServer()", nmRunning, $"IsServer={NetworkManager.Singleton?.IsServer}, IsListening={NetworkManager.Singleton?.IsListening}");

                var roomBridge = FindFirstObjectByType<RoomNetworkBridge>();
                var giftBridge = FindFirstObjectByType<GiftNetworkBridge>();
                var resultBridge = FindFirstObjectByType<MatchResultNetworkBridge>();
                Record("Core Network Bridges Spawned",
                    roomBridge != null && roomBridge.IsSpawned &&
                    giftBridge != null && giftBridge.IsSpawned &&
                    resultBridge != null && resultBridge.IsSpawned,
                    $"RoomBridge={roomBridge?.IsSpawned}, GiftBridge={giftBridge?.IsSpawned}, ResultBridge={resultBridge?.IsSpawned}");

                var mapCtrl = FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
                var sbs = FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);

                bool wOk = mapCtrl != null && mapCtrl.ActivateMap(MapId.Winter);
                yield return new WaitForFixedUpdate();
                bool wDeposit = sbs != null && sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out _);
                Record("Runtime Map Switch -> Winter + Summit SantaBase",
                    wOk && mapCtrl.ActiveMapId == MapId.Winter && wDeposit,
                    $"Active={mapCtrl?.ActiveMapId}, Spawns={mapCtrl?.ActiveSpawnPoints?.FfaSpawnPoints?.Length}, GiftP1={mapCtrl?.ActiveGiftSpawnPoints?.VillageGiftAnchors?.Length}, Deposit={wDeposit}");

                bool fOk = mapCtrl != null && mapCtrl.ActivateMap(MapId.Arena);
                yield return new WaitForFixedUpdate();
                bool fDeposit = sbs != null && sbs.TryFindBase(new Vector3(126.0f, 17.6f, 6.0f), out _);
                bool wBlocked = sbs != null && !sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out _);
                Record("Runtime Map Switch -> Fire (Arena) + Fire SantaBase",
                    fOk && mapCtrl.ActiveMapId == MapId.Arena && fDeposit && wBlocked,
                    $"Active={mapCtrl?.ActiveMapId}, Spawns={mapCtrl?.ActiveSpawnPoints?.FfaSpawnPoints?.Length}, GiftP1={mapCtrl?.ActiveGiftSpawnPoints?.VillageGiftAnchors?.Length}, FireDeposit={fDeposit}, WinterBlocked={wBlocked}");

                Record("Zero Unhandled Server Runtime Exceptions", exceptions == 0, $"Exceptions={exceptions}");

                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    NetworkManager.Singleton.Shutdown();

                Finish(failed == 0 ? 0 : 1);
            }

            private void Record(string name, bool ok, string details)
            {
                if (ok) passed++; else failed++;
                lines.Add($"[{(ok ? "PASS" : "FAIL")}] {name}: {details}");
            }

            private void Finish(int exitCode)
            {
                if (finished) return;
                finished = true;
                lines.Insert(1, $"Summary: {passed}/{passed + failed} PASSED (Failed={failed})");
                lines.Insert(2, "");
                File.WriteAllText(ReportPath, string.Join(Environment.NewLine, lines));
                Debug.Log(string.Join(Environment.NewLine, lines));

                if (Application.isBatchMode) EditorApplication.Exit(exitCode);
                else EditorApplication.ExitPlaymode();
            }
        }
    }
}
