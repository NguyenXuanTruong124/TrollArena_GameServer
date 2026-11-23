using System;
using System.Collections.Generic;
using System.IO;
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
    /// Synchronizes Bootstrap.unity on TrollArena_GameServer with the approved
    /// Winter (MapId.Winter=1) and Fire (MapId.Arena=2) map spawns, 16+13 Gift anchors,
    /// hazards, safe respawn points, and Fire SantaBase, then runs validation checks.
    /// </summary>
    public static class ServerMapSyncTool
    {
        private const string BootstrapScenePath = "Assets/_TrollArena/Scenes/Bootstrap/Bootstrap.unity";
        private const string ReportRelativePath = "Temp/server_map_sync_report.txt";

        private static readonly (string Name, Vector3 Pos)[] WinterPlayerSpawns =
        {
            ("Spawn_P1", new Vector3(-2.000f, 0.464f, -15.000f)),
            ("Spawn_P2", new Vector3( 2.000f, 0.464f, -15.000f)),
            ("Spawn_P3", new Vector3(-2.000f, 0.337f, -18.000f)),
            ("Spawn_P4", new Vector3( 2.000f, 0.336f, -18.000f)),
        };

        private static readonly (string Name, Vector3 Pos)[] FirePlayerSpawns =
        {
            ("PlayerSpawn_01", new Vector3( 95.000f, 14.765f,   5.000f)),
            ("PlayerSpawn_02", new Vector3( 99.000f, 14.365f,  33.000f)),
            ("PlayerSpawn_03", new Vector3(127.000f, 14.365f, -19.000f)),
            ("PlayerSpawn_04", new Vector3(151.000f, 14.765f, -27.000f)),
        };

        private static readonly (string Name, Vector3 Pos)[] WinterCommonAnchors =
        {
            ("GS_LAKE_C_01",  new Vector3( 16.500f, -0.170f, 35.800f)),
            ("GS_LAKE_C_02",  new Vector3( 23.500f, -0.150f, 38.600f)),
            ("GS_SHORE_C_01", new Vector3( 42.000f,  0.350f, 56.000f)),
            ("GS_SHORE_C_02", new Vector3( 43.500f, -0.010f, 72.000f)),
            ("GS_WEST_C_01",  new Vector3(-22.300f,  0.500f, 32.300f)),
            ("GS_WEST_C_02",  new Vector3(-30.500f,  0.660f, 41.500f)),
            ("GS_WEST_C_03",  new Vector3(-16.500f,  0.510f, 43.500f)),
            ("GS_WEST_C_04",  new Vector3(-23.600f,  0.530f, 53.300f)),
            ("GS_WEST_C_05",  new Vector3(-29.500f,  0.390f, 60.000f)),
            ("GS_WEST_C_06",  new Vector3(-18.800f,  0.190f, 57.200f)),
        };

        private static readonly (string Name, Vector3 Pos)[] WinterValuableAnchors =
        {
            ("GS_ICE_V_01",   new Vector3( 11.200f, -0.060f, 61.400f)),
            ("GS_ICE_V_02",   new Vector3( 18.900f, -0.060f, 72.000f)),
            ("GS_LAKE_V_01",  new Vector3( 29.500f, -0.160f, 43.200f)),
            ("GS_WEST_V_01",  new Vector3(-43.000f,  0.640f, 48.000f)),
            ("GS_WEST_V_02",  new Vector3(-29.500f,  0.500f, 68.000f)),
        };

        private static readonly (string Name, Vector3 Pos) WinterSpecialAnchor =
            ("GS_LAKE_SPECIAL_01", new Vector3(18.860f, -0.090f, 65.000f));

        private static readonly (string Name, Vector3 Pos)[] FireCommonAnchors =
        {
            ("GS_FIRE_ALT_C_01",      new Vector3( 84.000f, 15.108f,   6.000f)),
            ("GS_FIRE_ALT_C_02",      new Vector3( 98.000f, 12.065f,  44.000f)),
            ("GS_FIRE_CONFLICT_C_01", new Vector3(114.000f, 14.415f,   0.000f)),
            ("GS_FIRE_CONFLICT_C_02", new Vector3(138.000f, 14.415f, -12.000f)),
            ("GS_FIRE_SAFE_C_01",     new Vector3( 96.000f, 14.815f,   6.000f)),
            ("GS_FIRE_SAFE_C_02",     new Vector3(108.000f, 14.415f,  30.000f)),
            ("GS_FIRE_SAFE_C_03",     new Vector3(126.000f, 14.415f, -18.000f)),
            ("GS_FIRE_SAFE_C_04",     new Vector3(150.000f, 14.815f, -30.000f)),
        };

        private static readonly (string Name, Vector3 Pos)[] FireValuableAnchors =
        {
            ("GS_FIRE_ALT_V_01",      new Vector3(156.000f, 14.815f, -48.000f)),
            ("GS_FIRE_CONFLICT_V_01", new Vector3(150.000f, 17.633f,   6.000f)),
            ("GS_FIRE_RISK_V_01",     new Vector3(119.000f, 17.633f,  20.000f)),
            ("GS_FIRE_RISK_V_02",     new Vector3(132.000f, 17.633f,  42.000f)),
        };

        private static readonly (string Name, Vector3 Pos) FireSpecialAnchor =
            ("GS_FIRE_SPECIAL_01", new Vector3(130.812f, 17.571f, 11.542f));

        [MenuItem("TrollArena/Server Map Sync/Apply 2Map Sync & Validate")]
        public static void ApplyAndValidate()
        {
            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            var mapCtrl = UnityEngine.Object.FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
            if (mapCtrl == null)
                throw new InvalidOperationException("ServerMapController not found in Bootstrap.unity.");

            var mapSo = new SerializedObject(mapCtrl);
            var winterMap = mapSo.FindProperty("winterMap").objectReferenceValue as GameObject;
            var fireMap = mapSo.FindProperty("arenaMap").objectReferenceValue as GameObject;
            var winterSpawns = mapSo.FindProperty("winterSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var fireSpawns = mapSo.FindProperty("arenaSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var winterGifts = mapSo.FindProperty("winterGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;
            var fireGifts = mapSo.FindProperty("arenaGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;

            if (winterMap == null || fireMap == null || winterSpawns == null || fireSpawns == null || winterGifts == null || fireGifts == null)
                throw new InvalidOperationException("One or more ServerMapController serialized references are null.");

            // 1. Align Winter 4 player spawns (exact match to SPAWN_COORDINATES.csv)
            SyncWinterPlayerSpawns(winterSpawns);

            // 2. Align Fire 4 player spawns (exact match to SPAWN_COORDINATES.csv, TeamA=P1/P2, TeamB=P3/P4)
            SyncFirePlayerSpawns(fireSpawns);

            // 3. Align Winter 16 Gift anchors (10 Common + 5 Valuable + 1 Special GS_LAKE_SPECIAL_01)
            WireGiftSpawnPoints(winterGifts, "Authoritative_Winter_GiftAnchors", WinterCommonAnchors, WinterValuableAnchors, WinterSpecialAnchor);

            // 4. Align Fire 13 Gift anchors (8 Common + 4 Valuable incl. relocated GS_FIRE_RISK_V_01 + 1 Special GS_FIRE_SPECIAL_01)
            WireGiftSpawnPoints(fireGifts, "Authoritative_Fire_GiftAnchors", FireCommonAnchors, FireValuableAnchors, FireSpecialAnchor);

            // 5. Ensure Winter hazard triggers (Lake_Fall_Reset_Trigger + World_OutOfBounds_Trigger) have FallRespawnZone -> Spawn_P1
            Transform winterSafeRespawn = winterSpawns.FfaSpawnPoints[0];
            EnsureWinterHazards(winterMap, winterSafeRespawn);

            // 6. Ensure Fire hazard triggers (Lava_Hazard_Trigger + World_OutOfBounds_Trigger) have FallRespawnZone -> PlayerSpawn_01
            Transform fireSafeRespawn = fireSpawns.FfaSpawnPoints[0];
            EnsureFireHazards(fireMap, fireSafeRespawn);

            // 7. Ensure Fire_DepositZone (SantaBase) exists and is registered in SantaBaseSystem
            EnsureFireSantaBase(fireMap);

            // Restore default server boot state (both maps inactive until ActivateMap)
            winterMap.SetActive(false);
            fireMap.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 8. Run full validation suite
            bool allPassed = RunValidation(mapCtrl, winterMap, fireMap, winterSpawns, fireSpawns, winterGifts, fireGifts);

            // Restore inactive state after validation
            winterMap.SetActive(false);
            fireMap.SetActive(false);
            EditorSceneManager.SaveScene(scene);

            if (!allPassed)
            {
                throw new Exception("ServerMapSyncTool validation FAILED. See " + ReportRelativePath);
            }
        }

        private static void SyncWinterPlayerSpawns(MapSpawnPoints winterSpawns)
        {
            var so = new SerializedObject(winterSpawns);
            so.FindProperty("mapId").intValue = (int)MapId.Winter;
            Transform[] ffa = winterSpawns.FfaSpawnPoints;
            if (ffa == null || ffa.Length < 4)
                throw new InvalidOperationException("Winter MapSpawnPoints has fewer than 4 FFA spawn points.");

            for (int i = 0; i < 4; i++)
            {
                if (ffa[i] == null)
                    throw new InvalidOperationException($"Winter FFA spawn point index {i} is null.");
                ffa[i].position = WinterPlayerSpawns[i].Pos;
                EditorUtility.SetDirty(ffa[i]);
            }

            SetTransformArray(so.FindProperty("ffaSpawnPoints"), new[] { ffa[0], ffa[1], ffa[2], ffa[3] });
            SetTransformArray(so.FindProperty("teamASpawnPoints"), new[] { ffa[0], ffa[2] });
            SetTransformArray(so.FindProperty("teamBSpawnPoints"), new[] { ffa[1], ffa[3] });
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(winterSpawns);
        }

        private static void SyncFirePlayerSpawns(MapSpawnPoints fireSpawns)
        {
            var so = new SerializedObject(fireSpawns);
            so.FindProperty("mapId").intValue = (int)MapId.Arena;
            Transform[] ffa = fireSpawns.FfaSpawnPoints;
            if (ffa == null || ffa.Length < 4)
                throw new InvalidOperationException("Fire MapSpawnPoints has fewer than 4 FFA spawn points.");

            Vector3 center = FireSpecialAnchor.Pos;
            for (int i = 0; i < 4; i++)
            {
                Transform t = ffa[i];
                if (t == null)
                    throw new InvalidOperationException($"Fire FFA spawn point index {i} is null.");
                t.gameObject.name = FirePlayerSpawns[i].Name;
                t.position = FirePlayerSpawns[i].Pos;
                Vector3 dir = center - t.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                EditorUtility.SetDirty(t);
            }

            SetTransformArray(so.FindProperty("ffaSpawnPoints"), new[] { ffa[0], ffa[1], ffa[2], ffa[3] });
            SetTransformArray(so.FindProperty("teamASpawnPoints"), new[] { ffa[0], ffa[1] });
            SetTransformArray(so.FindProperty("teamBSpawnPoints"), new[] { ffa[2], ffa[3] });
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fireSpawns);
        }

        private static void WireGiftSpawnPoints(
            MapGiftSpawnPoints target,
            string containerName,
            (string Name, Vector3 Pos)[] phase1,
            (string Name, Vector3 Pos)[] phase2,
            (string Name, Vector3 Pos) special)
        {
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

        private static void EnsureWinterHazards(GameObject winterMap, Transform safeRespawn)
        {
            // Find existing Lake_Fall_Reset_Trigger and World_OutOfBounds_Trigger inside Winter_Map
            Transform lake = FindChildByName(winterMap.transform, "Lake_Fall_Reset_Trigger");
            if (lake == null)
            {
                var go = new GameObject("Lake_Fall_Reset_Trigger");
                go.transform.SetParent(winterMap.transform, false);
                lake = go.transform;
            }
            lake.position = new Vector3(13.700f, -2.200f, 64.000f);
            var lakeBox = lake.GetComponent<BoxCollider>() ?? lake.gameObject.AddComponent<BoxCollider>();
            lakeBox.isTrigger = true;
            lakeBox.center = Vector3.zero;
            lakeBox.size = new Vector3(58.0f, 2.5f, 54.0f);
            WireFallRespawnZone(lake.gameObject, safeRespawn);

            Transform oob = FindChildByName(winterMap.transform, "World_OutOfBounds_Trigger");
            if (oob == null)
            {
                var go = new GameObject("World_OutOfBounds_Trigger");
                go.transform.SetParent(winterMap.transform, false);
                oob = go.transform;
                oob.position = Vector3.zero;
                var oobBox = go.AddComponent<BoxCollider>();
                oobBox.isTrigger = true;
                oobBox.size = new Vector3(600f, 20f, 600f);
            }
            else
            {
                var oobBox = oob.GetComponent<BoxCollider>();
                if (oobBox != null) oobBox.isTrigger = true;
            }
            WireFallRespawnZone(oob.gameObject, safeRespawn);
        }

        private static void EnsureFireHazards(GameObject fireMap, Transform safeRespawn)
        {
            Transform existing = fireMap.transform.Find("Server_Fire_Hazards");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var root = new GameObject("Server_Fire_Hazards").transform;
            root.SetParent(fireMap.transform, false);

            var lava = new GameObject("Lava_Hazard_Trigger");
            lava.transform.SetParent(root, false);
            lava.transform.position = new Vector3(125.000f, 8.200f, 5.000f);
            var lavaBox = lava.AddComponent<BoxCollider>();
            lavaBox.isTrigger = true;
            lavaBox.center = Vector3.zero;
            lavaBox.size = new Vector3(260.0f, 6.0f, 260.0f);
            WireFallRespawnZone(lava, safeRespawn);

            var oob = new GameObject("World_OutOfBounds_Trigger");
            oob.transform.SetParent(root, false);
            oob.transform.position = new Vector3(125.000f, -15.000f, 5.000f);
            var oobBox = oob.AddComponent<BoxCollider>();
            oobBox.isTrigger = true;
            oobBox.center = Vector3.zero;
            oobBox.size = new Vector3(900.0f, 20.0f, 900.0f);
            WireFallRespawnZone(oob, safeRespawn);
        }

        private static void EnsureFireSantaBase(GameObject fireMap)
        {
            Transform existing = fireMap.transform.Find("Fire_DepositZone");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var go = new GameObject("Fire_DepositZone");
            go.transform.SetParent(fireMap.transform, false);
            go.transform.position = new Vector3(126.0f, 17.6f, 6.0f);

            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(9.0f, 6.0f, 9.0f);

            var santaBase = go.AddComponent<SantaBase>();
            var bso = new SerializedObject(santaBase);
            bso.FindProperty("mapId").intValue = (int)MapId.Arena;
            bso.FindProperty("depositZone").objectReferenceValue = box;
            bso.ApplyModifiedPropertiesWithoutUndo();

            var sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            if (sbs != null)
            {
                var so = new SerializedObject(sbs);
                var list = so.FindProperty("santaBaseList");
                var keep = new List<SantaBase>();
                for (int i = 0; i < list.arraySize; i++)
                {
                    var b = list.GetArrayElementAtIndex(i).objectReferenceValue as SantaBase;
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

        private static void WireFallRespawnZone(GameObject target, Transform safeRespawn)
        {
            var zone = target.GetComponent<FallRespawnZone>() ?? target.AddComponent<FallRespawnZone>();
            var so = new SerializedObject(zone);
            so.FindProperty("respawnPoint").objectReferenceValue = safeRespawn;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(zone);
        }

        private static bool RunValidation(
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

            void Check(string label, bool ok, string detail)
            {
                if (ok) passed++; else failed++;
                sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {label}: {detail}");
            }

            // 1. Missing script check on Bootstrap scene
            int missingScripts = 0;
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
            }
            Check("Bootstrap.unity Missing Scripts", missingScripts == 0, $"MissingScripts={missingScripts}");

            // 2. MapId enum compatibility
            Check("MapId Compatibility", (int)MapId.Winter == 1 && (int)MapId.Arena == 2,
                $"Winter={(int)MapId.Winter}, Arena={(int)MapId.Arena}");

            // 3. Activate Winter & validate
            bool wAct = mapCtrl.ActivateMap(MapId.Winter);
            Check("ActivateMap(Winter=1)", wAct && winterMap.activeSelf && !fireMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            int winterColliders = winterMap.GetComponentsInChildren<Collider>(true).Length;
            Check("Winter Collision Geometry", winterColliders > 50, $"Colliders={winterColliders}");

            int wPlayerOk = ValidatePoints("WinterPlayer", winterSpawns.FfaSpawnPoints, WinterPlayerSpawns, sb, checkGround: true);
            Check("Winter Player Spawns (4/4)", wPlayerOk == 4 && winterSpawns.TeamASpawnPoints.Length == 2 && winterSpawns.TeamBSpawnPoints.Length == 2,
                $"Matched={wPlayerOk}/4, TeamA={winterSpawns.TeamASpawnPoints.Length}, TeamB={winterSpawns.TeamBSpawnPoints.Length}");

            int wCommonOk = ValidatePoints("WinterCommon", winterGifts.VillageGiftAnchors, WinterCommonAnchors, sb, checkGround: true);
            int wValOk = ValidatePoints("WinterValuable", winterGifts.LakeGiftAnchors, WinterValuableAnchors, sb, checkGround: true);
            float wSpecErr = Vector3.Distance(winterGifts.CaveSpecialGiftAnchor.position, WinterSpecialAnchor.Pos);
            bool wSpecGround = HasGroundBelow(winterGifts.CaveSpecialGiftAnchor.position);
            Check("Winter Gift Anchors (16/16)", wCommonOk == 10 && wValOk == 5 && wSpecErr < 0.002f && wSpecGround,
                $"Common={wCommonOk}/10, Valuable={wValOk}/5, Special={winterGifts.CaveSpecialGiftAnchor.name}@{winterGifts.CaveSpecialGiftAnchor.position:F3} (err={wSpecErr:F4}m, ground={wSpecGround})");

            // Winter Hazards
            var wLake = FindChildByName(winterMap.transform, "Lake_Fall_Reset_Trigger");
            var wOob = FindChildByName(winterMap.transform, "World_OutOfBounds_Trigger");
            bool wHazOk = ValidateHazard(wLake, new Vector3(13.700f, -2.200f, 64.000f), WinterPlayerSpawns[0].Pos) &&
                          ValidateHazard(wOob, Vector3.zero, WinterPlayerSpawns[0].Pos);
            Check("Winter Hazards & SafeRespawn", wHazOk,
                $"LakeFound={wLake != null}, OOBFound={wOob != null}");

            // 4. Activate Fire & validate
            bool fAct = mapCtrl.ActivateMap(MapId.Arena);
            Check("ActivateMap(Arena/Fire=2)", fAct && fireMap.activeSelf && !winterMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            int fireColliders = fireMap.GetComponentsInChildren<Collider>(true).Length;
            Check("Fire Collision Geometry", fireColliders > 20, $"Colliders={fireColliders}");

            int fPlayerOk = ValidatePoints("FirePlayer", fireSpawns.FfaSpawnPoints, FirePlayerSpawns, sb, checkGround: true);
            Check("Fire Player Spawns (4/4)", fPlayerOk == 4 && fireSpawns.TeamASpawnPoints.Length == 2 && fireSpawns.TeamBSpawnPoints.Length == 2,
                $"Matched={fPlayerOk}/4, TeamA={fireSpawns.TeamASpawnPoints.Length}, TeamB={fireSpawns.TeamBSpawnPoints.Length}");

            int fCommonOk = ValidatePoints("FireCommon", fireGifts.VillageGiftAnchors, FireCommonAnchors, sb, checkGround: true);
            int fValOk = ValidatePoints("FireValuable", fireGifts.LakeGiftAnchors, FireValuableAnchors, sb, checkGround: true);
            float fSpecErr = Vector3.Distance(fireGifts.CaveSpecialGiftAnchor.position, FireSpecialAnchor.Pos);
            bool fSpecGround = HasGroundBelow(fireGifts.CaveSpecialGiftAnchor.position);
            Check("Fire Gift Anchors (13/13)", fCommonOk == 8 && fValOk == 4 && fSpecErr < 0.002f && fSpecGround,
                $"Common={fCommonOk}/8, Valuable={fValOk}/4, Special={fireGifts.CaveSpecialGiftAnchor.name}@{fireGifts.CaveSpecialGiftAnchor.position:F3} (err={fSpecErr:F4}m, ground={fSpecGround})");

            // Fire Hazards
            var fLava = FindChildByName(fireMap.transform, "Lava_Hazard_Trigger");
            var fOob = FindChildByName(fireMap.transform, "World_OutOfBounds_Trigger");
            bool fHazOk = ValidateHazard(fLava, new Vector3(125.000f, 8.200f, 5.000f), FirePlayerSpawns[0].Pos) &&
                          ValidateHazard(fOob, new Vector3(125.000f, -15.000f, 5.000f), FirePlayerSpawns[0].Pos);
            Check("Fire Hazards & SafeRespawn", fHazOk,
                $"LavaFound={fLava != null}, OOBFound={fOob != null}");

            // SantaBase isolation
            var sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            bool fireDep = sbs != null && sbs.TryFindBase(new Vector3(126.0f, 17.6f, 6.0f), out _);
            mapCtrl.ActivateMap(MapId.Winter);
            bool winterDep = sbs != null && sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out _);
            Check("SantaBase Winter & Fire", winterDep && fireDep,
                $"WinterDeposit={winterDep}, FireDeposit={fireDep}");

            sb.Insert(0, $"=== TROLL ARENA SERVER 2MAP SYNC VALIDATION ===\nSummary: {passed}/{passed + failed} PASSED (Failed={failed})\n\n");
            Directory.CreateDirectory(Path.GetDirectoryName(ReportRelativePath));
            File.WriteAllText(ReportRelativePath, sb.ToString());
            Debug.Log(sb.ToString());
            return failed == 0;
        }

        private static int ValidatePoints(string group, Transform[] actual, (string Name, Vector3 Pos)[] expected, StringBuilder sb, bool checkGround)
        {
            if (actual == null || actual.Length != expected.Length)
            {
                sb.AppendLine($"  [DETAIL] {group} length mismatch: actual={actual?.Length ?? 0}, expected={expected.Length}");
                return 0;
            }
            int okCount = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                if (actual[i] == null) continue;
                float err = Vector3.Distance(actual[i].position, expected[i].Pos);
                bool ground = !checkGround || HasGroundBelow(actual[i].position);
                if (err < 0.002f && ground)
                {
                    okCount++;
                }
                else
                {
                    sb.AppendLine($"  [MISMATCH] {group}[{i}] {expected[i].Name}: actual={actual[i].position:F3}, expected={expected[i].Pos:F3}, err={err:F4}m, ground={ground}");
                }
            }
            return okCount;
        }

        private static bool HasGroundBelow(Vector3 pos)
        {
            return Physics.Raycast(pos + Vector3.up * 2.0f, Vector3.down, out _, 10.0f, ~0, QueryTriggerInteraction.Ignore);
        }

        private static bool ValidateHazard(Transform tr, Vector3 expectedPos, Vector3 expectedSafeRespawn)
        {
            if (tr == null) return false;
            if (Vector3.Distance(tr.position, expectedPos) > 0.01f) return false;
            var box = tr.GetComponent<BoxCollider>();
            if (box == null || !box.isTrigger) return false;
            var zone = tr.GetComponent<FallRespawnZone>();
            if (zone == null || zone.RespawnPoint == null) return false;
            return Vector3.Distance(zone.RespawnPoint.position, expectedSafeRespawn) < 0.01f;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == name) return tr;
            }
            return null;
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
