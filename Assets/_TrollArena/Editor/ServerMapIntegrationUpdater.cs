using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrollArena.Server.Editor
{
    /// <summary>
    /// Updates Bootstrap.unity on TrollArena_GameServer to align Winter (MapId.Winter)
    /// and Fire (MapId.Arena) with the authoritative final map spawns, 16+13 Gift anchors,
    /// Special Gift positions, Fire SantaBase deposit zone, and map-specific FallRespawnZones.
    /// Preserves all existing server systems (ServerMapController, ScoringGiftSpawnSystem, etc.).
    /// </summary>
    public static class ServerMapIntegrationUpdater
    {
        private const string BootstrapScenePath = "Assets/_TrollArena/Scenes/Bootstrap/Bootstrap.unity";
        private static readonly string ReportPath =
            @"C:\Users\cphuc\.gemini\antigravity\brain\d09d9b63-3997-4fb3-bea3-b9272feb447d\scratch\ServerAudit\server_validation_report.txt";

        private static readonly (string Name, Vector3 Pos)[] WinterCommonAnchors =
        {
            ("GS_LAKE_C_01",  new Vector3(16.500f, -0.170f, 35.800f)),
            ("GS_LAKE_C_02",  new Vector3(23.500f, -0.150f, 38.600f)),
            ("GS_SHORE_C_01", new Vector3(42.000f,  0.350f, 56.000f)),
            ("GS_SHORE_C_02", new Vector3(43.500f, -0.010f, 72.000f)),
            ("GS_WEST_C_01",  new Vector3(-22.300f, 0.500f, 32.300f)),
            ("GS_WEST_C_02",  new Vector3(-30.500f, 0.660f, 41.500f)),
            ("GS_WEST_C_03",  new Vector3(-16.500f, 0.510f, 43.500f)),
            ("GS_WEST_C_04",  new Vector3(-23.600f, 0.530f, 53.300f)),
            ("GS_WEST_C_05",  new Vector3(-29.500f, 0.390f, 60.000f)),
            ("GS_WEST_C_06",  new Vector3(-18.800f, 0.190f, 57.200f)),
        };

        private static readonly (string Name, Vector3 Pos)[] WinterValuableAnchors =
        {
            ("GS_ICE_V_01",   new Vector3(11.200f, -0.060f, 61.400f)),
            ("GS_ICE_V_02",   new Vector3(18.900f, -0.060f, 72.000f)),
            ("GS_LAKE_V_01",  new Vector3(29.500f, -0.160f, 43.200f)),
            ("GS_WEST_V_01",  new Vector3(-43.000f, 0.640f, 48.000f)),
            ("GS_WEST_V_02",  new Vector3(-29.500f, 0.500f, 68.000f)),
        };

        private static readonly (string Name, Vector3 Pos) WinterSpecialAnchor =
            ("GS_LAKE_SPECIAL_01", new Vector3(18.860f, -0.090f, 65.000f));

        private static readonly (string Name, Vector3 Pos)[] FireCommonAnchors =
        {
            ("GS_FIRE_SAFE_C_01",     new Vector3(96.000f,  14.815f,   6.000f)),
            ("GS_FIRE_SAFE_C_02",     new Vector3(108.000f, 14.415f,  30.000f)),
            ("GS_FIRE_SAFE_C_03",     new Vector3(126.000f, 14.415f, -18.000f)),
            ("GS_FIRE_SAFE_C_04",     new Vector3(150.000f, 14.815f, -30.000f)),
            ("GS_FIRE_ALT_C_01",      new Vector3(84.000f,  15.108f,   6.000f)),
            ("GS_FIRE_ALT_C_02",      new Vector3(98.000f,  12.065f,  44.000f)),
            ("GS_FIRE_CONFLICT_C_01", new Vector3(114.000f, 14.415f,   0.000f)),
            ("GS_FIRE_CONFLICT_C_02", new Vector3(138.000f, 14.415f, -12.000f)),
        };

        private static readonly (string Name, Vector3 Pos)[] FireValuableAnchors =
        {
            ("GS_FIRE_ALT_V_01",      new Vector3(156.000f, 14.815f, -48.000f)),
            ("GS_FIRE_CONFLICT_V_01", new Vector3(150.000f, 17.633f,   6.000f)),
            ("GS_FIRE_RISK_V_01",     new Vector3(132.000f, 22.899f,  24.000f)),
            ("GS_FIRE_RISK_V_02",     new Vector3(132.000f, 17.633f,  42.000f)),
        };

        private static readonly (string Name, Vector3 Pos) FireSpecialAnchor =
            ("GS_FIRE_SPECIAL_01", new Vector3(130.812f, 17.571f, 11.542f));

        [MenuItem("TrollArena/Server Map Integration/Apply 2Map Winter + Fire Server Sync & Validate")]
        public static void ApplyAndValidate()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);

            ServerMapController mapCtrl = UnityEngine.Object.FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
            if (mapCtrl == null)
                throw new InvalidOperationException("ServerMapController not found in Bootstrap.unity.");

            var mapSo = new SerializedObject(mapCtrl);
            GameObject winterMap = mapSo.FindProperty("winterMap").objectReferenceValue as GameObject;
            GameObject fireMap = mapSo.FindProperty("arenaMap").objectReferenceValue as GameObject;
            MapSpawnPoints winterSpawns = mapSo.FindProperty("winterSpawnPoints").objectReferenceValue as MapSpawnPoints;
            MapSpawnPoints fireSpawns = mapSo.FindProperty("arenaSpawnPoints").objectReferenceValue as MapSpawnPoints;
            MapGiftSpawnPoints winterGifts = mapSo.FindProperty("winterGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;
            MapGiftSpawnPoints fireGifts = mapSo.FindProperty("arenaGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;

            // 1. Update Winter Gift Anchors (10 Common + 5 Valuable + 1 Special GS_LAKE_SPECIAL_01)
            WireGiftSpawnPoints(winterGifts, "Authoritative_Winter_GiftAnchors", WinterCommonAnchors, WinterValuableAnchors, WinterSpecialAnchor);

            // 2. Update Fire Gift Anchors (8 Common + 4 Valuable + 1 Special GS_FIRE_SPECIAL_01)
            WireGiftSpawnPoints(fireGifts, "Authoritative_Fire_GiftAnchors", FireCommonAnchors, FireValuableAnchors, FireSpecialAnchor);

            // 3. Update Fire 4 Safe Player Spawns (preserving P1/P4 = Team A, P2/P3 = Team B)
            UpdateFirePlayerSpawns(fireSpawns);

            // 4. Add Fire_DepositZone (SantaBase) under Fire_Map and register with SantaBaseSystem
            EnsureFireSantaBase(fireMap);

            // 5. Ensure Winter Lake FallRespawnZone and Fire Lava + OOB FallRespawnZones
            EnsureWinterHazards(winterMap);
            EnsureFireHazards(fireMap);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 6. Run Verification Checks
            RunValidationChecks(mapCtrl, winterMap, fireMap, winterSpawns, fireSpawns, winterGifts, fireGifts);
        }

        private static void WireGiftSpawnPoints(
            MapGiftSpawnPoints target,
            string containerName,
            (string Name, Vector3 Pos)[] phase1,
            (string Name, Vector3 Pos)[] phase2,
            (string Name, Vector3 Pos) special)
        {
            if (target == null) return;

            Transform existing = target.transform.Find(containerName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var container = new GameObject(containerName).transform;
            container.SetParent(target.transform, false);

            Transform[] p1 = CreateAnchors(container, phase1);
            Transform[] p2 = CreateAnchors(container, phase2);
            Transform sp = CreateAnchor(container, special.Name, special.Pos);

            var so = new SerializedObject(target);
            SetTransformArray(so.FindProperty("villageGiftAnchors"), p1);
            SetTransformArray(so.FindProperty("lakeGiftAnchors"), p2);
            so.FindProperty("caveSpecialGiftAnchor").objectReferenceValue = sp;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void UpdateFirePlayerSpawns(MapSpawnPoints fireSpawns)
        {
            if (fireSpawns == null || fireSpawns.FfaSpawnPoints == null || fireSpawns.FfaSpawnPoints.Length < 4)
                return;

            // Existing Fire_Map_SpawnPoints has TeamA = [P1, P4], TeamB = [P2, P3]
            Vector3 center = new Vector3(130.812f, 17.571f, 11.542f);
            Vector3[] positions =
            {
                new Vector3(95.00f,  14.765f,   5.00f), // P1 (Team A - West)
                new Vector3(127.00f, 14.365f, -19.00f), // P2 (Team B - South)
                new Vector3(151.00f, 14.765f, -27.00f), // P3 (Team B - SE)
                new Vector3(99.00f,  14.365f,  33.00f)  // P4 (Team A - NW)
            };

            for (int i = 0; i < 4; i++)
            {
                Transform t = fireSpawns.FfaSpawnPoints[i];
                if (t == null) continue;
                t.position = positions[i];
                Vector3 dir = center - positions[i];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                EditorUtility.SetDirty(t);
            }
            EditorUtility.SetDirty(fireSpawns);
        }

        private static void EnsureFireSantaBase(GameObject fireMap)
        {
            if (fireMap == null) return;
            Transform existing = fireMap.transform.Find("Fire_DepositZone");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var go = new GameObject("Fire_DepositZone");
            go.transform.SetParent(fireMap.transform, false);
            go.transform.position = new Vector3(126.0f, 17.6f, 6.0f);

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(9.0f, 6.0f, 9.0f);

            SantaBase santaBase = go.AddComponent<SantaBase>();
            var bso = new SerializedObject(santaBase);
            bso.FindProperty("mapId").intValue = (int)MapId.Arena;
            bso.FindProperty("depositZone").objectReferenceValue = box;
            bso.ApplyModifiedPropertiesWithoutUndo();

            SantaBaseSystem sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            if (sbs != null)
            {
                var so = new SerializedObject(sbs);
                var list = so.FindProperty("santaBaseList");

                // Clean nulls & duplicates, ensure Fire_DepositZone is registered
                var keep = new List<SantaBase>();
                for (int i = 0; i < list.arraySize; i++)
                {
                    SantaBase b = list.GetArrayElementAtIndex(i).objectReferenceValue as SantaBase;
                    if (b != null && b != santaBase && !keep.Contains(b))
                        keep.Add(b);
                }
                keep.Add(santaBase);

                list.arraySize = keep.Count;
                for (int i = 0; i < keep.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(sbs);
            }
        }

        private static void EnsureWinterHazards(GameObject winterMap)
        {
            if (winterMap == null) return;
            Transform existing = winterMap.transform.Find("Server_Winter_Lake_FallRespawnZone");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var lake = new GameObject("Server_Winter_Lake_FallRespawnZone");
            lake.transform.SetParent(winterMap.transform, false);
            lake.transform.position = new Vector3(13.70f, -2.20f, 64.00f);
            var box = lake.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(58.0f, 2.5f, 54.0f);
            lake.AddComponent<FallRespawnZone>();
        }

        private static void EnsureFireHazards(GameObject fireMap)
        {
            if (fireMap == null) return;
            Transform existing = fireMap.transform.Find("Server_Fire_Hazards");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var root = new GameObject("Server_Fire_Hazards").transform;
            root.SetParent(fireMap.transform, false);

            var lava = new GameObject("Lava_Hazard_Trigger");
            lava.transform.SetParent(root, false);
            lava.transform.position = new Vector3(125.0f, 9.5f, 5.0f);
            var lavaBox = lava.AddComponent<BoxCollider>();
            lavaBox.isTrigger = true;
            lavaBox.size = new Vector3(170.0f, 4.0f, 170.0f);
            lava.AddComponent<FallRespawnZone>();

            var oob = new GameObject("World_OutOfBounds_Trigger");
            oob.transform.SetParent(root, false);
            oob.transform.position = new Vector3(125.0f, -15.0f, 5.0f);
            var oobBox = oob.AddComponent<BoxCollider>();
            oobBox.isTrigger = true;
            oobBox.size = new Vector3(320.0f, 10.0f, 320.0f);
            oob.AddComponent<FallRespawnZone>();
        }

        private static void RunValidationChecks(
            ServerMapController mapCtrl,
            GameObject winterMap,
            GameObject fireMap,
            MapSpawnPoints winterSpawns,
            MapSpawnPoints fireSpawns,
            MapGiftSpawnPoints winterGifts,
            MapGiftSpawnPoints fireGifts)
        {
            var sb = new StringBuilder();
            int passed = 0, failed = 0;

            void Check(string name, bool ok, string details)
            {
                if (ok) passed++; else failed++;
                sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}: {details}");
            }

            // 1. Activate Winter
            bool winterAct = mapCtrl.ActivateMap(MapId.Winter);
            Physics.SyncTransforms();
            Check("ServerMapController.ActivateMap(Winter)",
                winterAct && winterMap.activeSelf && !fireMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            // 2. Winter Spawns (4 FFA, 2 TeamA, 2 TeamB)
            Check("Winter MapSpawnPoints (FFA=4, TeamA=2, TeamB=2)",
                winterSpawns.FfaSpawnPoints.Length == 4 && winterSpawns.TeamASpawnPoints.Length == 2 && winterSpawns.TeamBSpawnPoints.Length == 2,
                $"FFA={winterSpawns.FfaSpawnPoints.Length}, TeamA={winterSpawns.TeamASpawnPoints.Length}, TeamB={winterSpawns.TeamBSpawnPoints.Length}");

            // 3. Winter 16 Gift Anchors + Special GS_LAKE_SPECIAL_01
            float winterSpecErr = Vector3.Distance(winterGifts.CaveSpecialGiftAnchor.position, WinterSpecialAnchor.Pos);
            Check("Winter 16 Gift Anchors (10+5+1) & Special Position",
                winterGifts.VillageGiftAnchors.Length == 10 && winterGifts.LakeGiftAnchors.Length == 5 && winterSpecErr < 0.01f,
                $"P1={winterGifts.VillageGiftAnchors.Length}, P2={winterGifts.LakeGiftAnchors.Length}, Special={winterGifts.CaveSpecialGiftAnchor.name}@{winterGifts.CaveSpecialGiftAnchor.position:F3} (err={winterSpecErr:F3}m)");

            // 4. Winter SantaBase active & accepts summit deposit, rejects Fire pos
            SantaBaseSystem sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            bool winterDepositOk = sbs != null && sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out _);
            bool fireDepositBlockedInWinter = sbs != null && !sbs.TryFindBase(new Vector3(126.0f, 17.6f, 6.0f), out _);
            Check("Winter SantaBase active & isolated from Fire",
                winterDepositOk && fireDepositBlockedInWinter,
                $"WinterSummitDeposit={winterDepositOk}, FireDepositBlockedWhileWinterActive={fireDepositBlockedInWinter}");

            // 5. Winter FallRespawnZones
            int winterHazards = winterMap.GetComponentsInChildren<FallRespawnZone>(true).Length;
            Check("Winter FallRespawnZone hazards", winterHazards >= 2, $"Count={winterHazards}");

            // 6. Activate Fire (MapId.Arena)
            bool fireAct = mapCtrl.ActivateMap(MapId.Arena);
            Physics.SyncTransforms();
            Check("ServerMapController.ActivateMap(Arena/Fire)",
                fireAct && fireMap.activeSelf && !winterMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            // 7. Fire Spawns (4 FFA, 2 TeamA, 2 TeamB, well-spaced >= 20m)
            float minFireDist = float.MaxValue;
            for (int i = 0; i < 4; i++)
                for (int j = i + 1; j < 4; j++)
                    minFireDist = Mathf.Min(minFireDist, Vector3.Distance(fireSpawns.FfaSpawnPoints[i].position, fireSpawns.FfaSpawnPoints[j].position));
            Check("Fire MapSpawnPoints (FFA=4, TeamA=2, TeamB=2, spacing>=20m)",
                fireSpawns.FfaSpawnPoints.Length == 4 && fireSpawns.TeamASpawnPoints.Length == 2 && fireSpawns.TeamBSpawnPoints.Length == 2 && minFireDist >= 20f,
                $"FFA={fireSpawns.FfaSpawnPoints.Length}, TeamA={fireSpawns.TeamASpawnPoints.Length}, TeamB={fireSpawns.TeamBSpawnPoints.Length}, MinSpacing={minFireDist:F2}m");

            // 8. Fire 13 Gift Anchors + Special GS_FIRE_SPECIAL_01
            float fireSpecErr = Vector3.Distance(fireGifts.CaveSpecialGiftAnchor.position, FireSpecialAnchor.Pos);
            Check("Fire 13 Gift Anchors (8+4+1) & Special Position",
                fireGifts.VillageGiftAnchors.Length == 8 && fireGifts.LakeGiftAnchors.Length == 4 && fireSpecErr < 0.01f,
                $"P1={fireGifts.VillageGiftAnchors.Length}, P2={fireGifts.LakeGiftAnchors.Length}, Special={fireGifts.CaveSpecialGiftAnchor.name}@{fireGifts.CaveSpecialGiftAnchor.position:F3} (err={fireSpecErr:F3}m)");

            // 9. Fire SantaBase active & accepts Fire deposit, rejects Winter summit
            bool fireDepositOk = sbs != null && sbs.TryFindBase(new Vector3(126.0f, 17.6f, 6.0f), out _);
            bool winterDepositBlockedInFire = sbs != null && !sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out _);
            Check("Fire SantaBase active & isolated from Winter",
                fireDepositOk && winterDepositBlockedInFire,
                $"FireDeposit={fireDepositOk}, WinterSummitBlockedWhileFireActive={winterDepositBlockedInFire}");

            // 10. Fire FallRespawnZones (Lava + OOB)
            int fireHazards = fireMap.GetComponentsInChildren<FallRespawnZone>(true).Length;
            Check("Fire FallRespawnZone hazards (Lava + OOB)", fireHazards >= 2, $"Count={fireHazards}");

            // Restore both maps inactive in Bootstrap.unity (default server boot state)
            winterMap.SetActive(false);
            fireMap.SetActive(false);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            sb.Insert(0, $"=== TROLL ARENA GAME SERVER VALIDATION REPORT ===\nSummary: {passed}/{passed + failed} PASSED (Failed={failed})\n\n");
            File.WriteAllText(ReportPath, sb.ToString());
            Debug.Log(sb.ToString());
        }

        private static Transform[] CreateAnchors(Transform parent, (string Name, Vector3 Pos)[] list)
        {
            var result = new Transform[list.Length];
            for (int i = 0; i < list.Length; i++)
                result[i] = CreateAnchor(parent, list[i].Name, list[i].Pos);
            return result;
        }

        private static Transform CreateAnchor(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go.transform;
        }

        private static void SetTransformArray(SerializedProperty prop, Transform[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
